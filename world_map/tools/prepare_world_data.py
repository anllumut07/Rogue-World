#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
RogueWorld - GERCEK DUNYA veri hazirlayici
==========================================
Gercek verilerden Godot'un okuyacagi dosyalari uretir (../data/ klasorune):

  albedo.bin        NASA Blue Marble (topografya+batimetri) uydu goruntusu, JPEG baytlari
  height.bin        Gercek yukseklik/derinlik (metre), float16 (Terrarium/AWS tiles: SRTM+ETOPO+GEBCO)
  ids.bin           Eyalet kimlik haritasi (RG8: id = R + G*256)  - Natural Earth admin-1
  borders.bin       Antialiasli sinir/kiyi maskesi PNG (R=ince eyalet siniri, G=kalin sinir, B=kara)
  provinces.json    ~4600 eyalet: ad, ulke, alan(km2), yukseklik, komsular, merkez
  countries.json    ~250 ulke: ad, renk, baskent eyalet, etiket konumu
  world_meta.json   boyutlar / kirpma bilgisi

Gereksinim:  pip install numpy pillow
Calistir:    python prepare_world_data.py            (ilk seferde ~150 MB indirir, 5-15 dk surer)

Kaynaklar (hepsi ucretsiz):
  - NASA Visible Earth / Blue Marble Next Generation (Reto Stockli, NASA Earth Observatory)
  - Natural Earth (public domain) admin-0 ve admin-1
  - AWS Terrain Tiles (Mapzen/Tilezen, Terrarium kodlamasi)
"""
import argparse
import colorsys
import io
import json
import math
import os
import sys
import time
import urllib.request
from concurrent.futures import ThreadPoolExecutor

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

Image.MAX_IMAGE_PIXELS = None

HERE = os.path.dirname(os.path.abspath(__file__))
CACHE = os.path.join(HERE, "cache")
UA = {"User-Agent": "RogueWorld-data-prep/1.0"}

URL_ADMIN0 = "https://raw.githubusercontent.com/nvkelso/natural-earth-vector/master/geojson/ne_10m_admin_0_countries.geojson"
URL_ADMIN1 = "https://raw.githubusercontent.com/nvkelso/natural-earth-vector/master/geojson/ne_10m_admin_1_states_provinces.geojson"
URL_TERRARIUM = "https://s3.amazonaws.com/elevation-tiles-prod/terrarium/{z}/{x}/{y}.png"
BM_CANDIDATES = [
    "https://eoimages.gsfc.nasa.gov/images/imagerecords/73000/73801/world.topo.bathy.200409.3x21600x10800.jpg",
    "https://eoimages.gsfc.nasa.gov/images/imagerecords/73000/73909/world.topo.bathy.200412.3x21600x10800.jpg",
    "https://eoimages.gsfc.nasa.gov/images/imagerecords/73000/73776/world.topo.bathy.200408.3x21600x10800.jpg",
]
BM_PAGE = "https://visibleearth.nasa.gov/collection/1484/blue-marble  (\"Blue Marble Next Generation w/ Topography and Bathymetry\", 21600x10800 JPEG)"

COUNTRY_COLOR_OVERRIDES = {
    "USA": (58, 106, 191), "RUS": (92, 134, 78), "CHN": (206, 164, 58), "GBR": (214, 126, 151),
    "FRA": (74, 104, 172), "DEU": (118, 118, 122), "ITA": (110, 160, 98), "JPN": (226, 226, 232),
    "TUR": (201, 48, 52), "CAN": (190, 90, 84), "AUS": (70, 150, 150), "BRA": (80, 160, 96),
    "IND": (224, 150, 74), "ESP": (222, 186, 74), "SAU": (60, 120, 70), "IRN": (150, 96, 150),
}


def log(msg):
    print(time.strftime("[%H:%M:%S] ") + msg, flush=True)


# ----------------------------------------------------------------------------- indirme
def download(url, dest, tries=4, quiet=False):
    if os.path.exists(dest) and os.path.getsize(dest) > 0:
        return True
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    for t in range(tries):
        try:
            req = urllib.request.Request(url, headers=UA)
            with urllib.request.urlopen(req, timeout=60) as r, open(dest + ".part", "wb") as f:
                while True:
                    chunk = r.read(1 << 20)
                    if not chunk:
                        break
                    f.write(chunk)
            os.replace(dest + ".part", dest)
            return True
        except Exception as e:  # noqa
            if not quiet:
                log("  indirme hatasi (%d/%d): %s" % (t + 1, tries, e))
            time.sleep(1.5 * (t + 1))
    return False


def find_blue_marble(args):
    if args.bm_file:
        if not os.path.exists(args.bm_file):
            sys.exit("--bm-file bulunamadi: " + args.bm_file)
        return args.bm_file
    os.makedirs(CACHE, exist_ok=True)
    for fn in sorted(os.listdir(CACHE)):
        if fn.lower().startswith("world.topo.bathy") and fn.lower().endswith(".jpg"):
            return os.path.join(CACHE, fn)
    for url in BM_CANDIDATES:
        dest = os.path.join(CACHE, os.path.basename(url))
        log("Blue Marble indiriliyor (~25 MB): " + url)
        if download(url, dest, tries=2):
            return dest
    sys.exit(
        "\nBlue Marble otomatik indirilemedi.\n"
        "Elle indir:  " + BM_PAGE + "\n"
        "Dosyayi su klasore koy:  " + CACHE + "\n"
        "(adi 'world.topo.bathy....jpg' olarak kalsin) ya da  --bm-file <yol>  ile goster, sonra tekrar calistir.\n"
    )


def load_geojson(url, name):
    dest = os.path.join(CACHE, name)
    log("Indiriliyor/okunuyor: " + name)
    if not download(url, dest):
        sys.exit("Indirilemedi: " + url + "\nElle indirip su konuma koy: " + dest)
    with open(dest, "r", encoding="utf-8") as f:
        return json.load(f)


# ----------------------------------------------------------------------------- yukseklik
def merc_y(lat):
    return (1.0 - math.asinh(math.tan(math.radians(lat))) / math.pi) / 2.0


def make_tile_fetcher(zoom):
    def fetch(args_):
        z, x, y = args_
        dest = os.path.join(CACHE, "terrarium", str(z), str(x), "%d.png" % y)
        if not download(URL_TERRARIUM.format(z=z, x=x, y=y), dest, quiet=True):
            return None
        try:
            return np.asarray(Image.open(dest).convert("RGB"))
        except Exception:
            try:
                os.remove(dest)
            except OSError:
                pass
            return None
    return fetch


def build_height(Wh, Hh, lat_top, lat_bottom, zoom, tile_fn, workers=12):
    """Terrarium (web-mercator) karolarindan equirectangular yukseklik (metre, float32) uretir."""
    n = 2 ** zoom
    y0 = int(math.floor(merc_y(lat_top) * n))
    y1 = int(math.floor(merc_y(lat_bottom) * n))
    y0 = max(0, y0)
    y1 = min(n - 1, y1)
    coords = [(zoom, x, y) for y in range(y0, y1 + 1) for x in range(n)]
    log("Yukseklik karolari: %d adet (zoom %d)" % (len(coords), zoom))
    rows = y1 - y0 + 1
    M = np.zeros((rows * 256, n * 256), dtype=np.float32)
    done = 0
    miss = 0
    with ThreadPoolExecutor(workers) as ex:
        for (z, x, y), arr in zip(coords, ex.map(tile_fn, coords)):
            if arr is None:
                miss += 1
                continue
            a = arr.astype(np.float32)
            e = a[..., 0] * 256.0 + a[..., 1] + a[..., 2] / 256.0 - 32768.0
            M[(y - y0) * 256:(y - y0 + 1) * 256, x * 256:(x + 1) * 256] = e
            done += 1
            if done % 100 == 0:
                log("  karo %d/%d" % (done, len(coords)))
    if miss:
        log("UYARI: %d karo indirilemedi (deniz seviyesi olarak dolduruldu)" % miss)
    Wm = M.shape[1]
    span = lat_top - lat_bottom
    out = np.empty((Hh, Wh), dtype=np.float32)
    xs = (np.arange(Wh) + 0.5) / Wh * Wm - 0.5
    xi = np.arange(Wm, dtype=np.float64)
    divisible = (Wm % Wh == 0)
    for j in range(Hh):
        lat = lat_top - (j + 0.5) / Hh * span
        my = merc_y(lat) * n * 256.0 - y0 * 256.0 - 0.5
        i0 = int(math.floor(my))
        f = my - i0
        i0c = min(max(i0, 0), M.shape[0] - 1)
        i1c = min(max(i0 + 1, 0), M.shape[0] - 1)
        row = M[i0c] * (1.0 - f) + M[i1c] * f
        if divisible:
            out[j] = row.reshape(Wh, Wm // Wh).mean(axis=1)
        else:
            out[j] = np.interp(xs, xi, row)
    return out


# ----------------------------------------------------------------------------- albedo
def build_albedo(bm_path, W, H, lat_top, lat_bottom):
    log("Uydu goruntusu hazirlaniyor (kirpma + yeniden boyutlama)...")
    im = Image.open(bm_path)
    try:
        im.draft("RGB", (W, W // 2))
    except Exception:
        pass
    im = im.convert("RGB")
    sw, sh = im.size
    top = (90.0 - lat_top) / 180.0 * sh
    bot = (90.0 - lat_bottom) / 180.0 * sh
    return im.resize((W, H), Image.LANCZOS, box=(0, top, sw, bot))


# ----------------------------------------------------------------------------- vektor
def prop(p, *keys, default=""):
    for k in keys:
        for kk in (k, k.lower(), k.upper()):
            if kk in p and p[kk] not in (None, ""):
                return p[kk]
    return default


def exterior_rings(geom):
    t = geom.get("type")
    if t == "Polygon":
        yield geom["coordinates"][0]
    elif t == "MultiPolygon":
        for poly in geom["coordinates"]:
            yield poly[0]
    elif t == "GeometryCollection":
        for g in geom.get("geometries", []):
            yield from exterior_rings(g)


def collect_parts(features, W, H, lat_top, span, value_of):
    parts = []
    for i, f in enumerate(features):
        v = value_of(i)
        if v is None or not f.get("geometry"):
            continue
        for ring in exterior_rings(f["geometry"]):
            a = np.asarray(ring, dtype=np.float64)
            if a.ndim != 2 or len(a) < 3:
                continue
            lon = a[:, 0]
            wrap = (lon.max() - lon.min()) > 270.0
            if wrap:
                lon = np.where(lon < 0, lon + 360.0, lon)
            x = (lon + 180.0) / 360.0 * W
            y = (lat_top - a[:, 1]) / span * H
            if y.max() < -1.0 or y.min() > H + 1.0:
                continue
            area = (x.max() - x.min()) * (y.max() - y.min())
            pts = np.empty(len(x) * 2)
            pts[0::2] = x
            pts[1::2] = y
            parts.append((area, int(v), pts, wrap))
    parts.sort(key=lambda t: -t[0])
    return parts


def paint(parts, W, H):
    im = Image.new("I", (W, H), 0)
    d = ImageDraw.Draw(im)
    for _area, v, pts, wrap in parts:
        d.polygon(pts.tolist(), fill=v, outline=v)
        if wrap:
            p2 = pts.copy()
            p2[0::2] -= W
            d.polygon(p2.tolist(), fill=v, outline=v)
    return np.asarray(im).astype(np.uint16)


def shifted(a, dy, dx):
    out = np.zeros_like(a)
    H, W = a.shape
    ys = slice(max(dy, 0), H + min(dy, 0))
    yd = slice(max(-dy, 0), H + min(-dy, 0))
    xs = slice(max(dx, 0), W + min(dx, 0))
    xd = slice(max(-dx, 0), W + min(-dx, 0))
    out[yd, xd] = a[ys, xs]
    return out


def build_vector_layers(admin0, admin1, W, H, lat_top, span):
    f0 = admin0["features"]
    f1 = admin1["features"]
    countries = []
    c_index = {}
    f0_country = []
    for f in f0:
        p = f["properties"]
        name = str(prop(p, "NAME_EN", "NAME", "ADMIN", default="?"))
        a3 = str(prop(p, "ADM0_A3", "ISO_A3", default=""))
        if a3 in ("", "-99"):
            a3 = "X_" + name
        idx = c_index.get(a3)
        if idx is None:
            idx = len(countries)
            c_index[a3] = idx
            lx = prop(p, "LABEL_X", default=None)
            ly = prop(p, "LABEL_Y", default=None)
            countries.append({"a3": a3, "name": name, "label": (lx, ly)})
        f0_country.append(idx)

    log("Ulke katmani cizilyor (%d ulke)..." % len(countries))
    C0 = paint(collect_parts(f0, W, H, lat_top, span, lambda i: f0_country[i] + 1), W, H)

    provinces = [None]  # index 0 kullanilmaz
    f1_prov = []
    for f in f1:
        p = f["properties"]
        a3 = str(prop(p, "adm0_a3", "ADM0_A3", default=""))
        idx = c_index.get(a3)
        if idx is None:
            idx = len(countries)
            c_index[a3] = idx
            countries.append({"a3": a3 or ("X%d" % idx), "name": str(prop(p, "admin", "ADMIN", default=a3)),
                              "label": (None, None)})
        name = str(prop(p, "name_en", "name", "NAME", default="")) or ("Province %d" % len(provinces))
        provinces.append({"name": name, "country": idx})
        f1_prov.append(len(provinces) - 1)

    log("Eyalet katmani cizilyor (%d eyalet)..." % (len(provinces) - 1))
    P = paint(collect_parts(f1, W, H, lat_top, span, lambda i: f1_prov[i]), W, H)

    # admin-1'i olmayan ulkeler: ulkenin kendisi tek eyalet
    has_a1 = set(pr["country"] for pr in provinces[1:])
    no_a1 = [i for i in range(len(countries)) if i not in has_a1]
    fallback = {}
    for ci in no_a1:
        provinces.append({"name": countries[ci]["name"], "country": ci})
        fallback[ci] = len(provinces) - 1
    if fallback:
        Pc = paint(collect_parts(f0, W, H, lat_top, span,
                                 lambda i: fallback.get(f0_country[i])), W, H)
        P = np.where(Pc > 0, Pc, P).astype(np.uint16)

    if len(provinces) > 65535:
        sys.exit("Eyalet sayisi 65535'i asti.")

    cof = np.zeros(len(provinces) + 1, dtype=np.uint16)
    for pid in range(1, len(provinces)):
        cof[pid] = provinces[pid]["country"] + 1

    # bosluk doldurma: ulke poligonunun icinde ama eyaletsiz pikseller
    log("Bosluklar dolduruluyor...")
    dirs = [(0, 1), (0, -1), (1, 0), (-1, 0)]
    for same_country in (True, False):
        for _ in range(24):
            gap = (C0 > 0) & (P == 0)
            if not gap.any():
                break
            changed = False
            for dy, dx in dirs:
                cand = shifted(P, dy, dx)
                ok = gap & (cand > 0)
                if same_country:
                    ok &= (cof[cand] == C0)
                if ok.any():
                    P[ok] = cand[ok]
                    gap &= ~ok
                    changed = True
            if not changed:
                break
    gap = (C0 > 0) & (P == 0)
    if gap.any():
        for ci in np.unique(C0[gap]):
            ci = int(ci) - 1
            if ci not in fallback:
                provinces.append({"name": countries[ci]["name"], "country": ci})
                fallback[ci] = len(provinces) - 1
                cof = np.append(cof, np.uint16(0))
                cof[fallback[ci]] = ci + 1
            m = gap & (C0 == ci + 1)
            P[m] = fallback[ci]
    return P, provinces, countries, cof


# ----------------------------------------------------------------------------- istatistik
def neighbor_pairs(P):
    keys = []
    zero_adj = set()
    for axis in (0, 1):
        if axis == 1:
            a, b = P[:, :-1], P[:, 1:]
        else:
            a, b = P[:-1, :], P[1:, :]
        diff = a != b
        m = diff & (a > 0) & (b > 0)
        aa = a[m].astype(np.uint32)
        bb = b[m].astype(np.uint32)
        keys.append(np.unique((np.minimum(aa, bb) << 16) | np.maximum(aa, bb)))
        mz = diff & ((a == 0) | (b == 0))
        zero_adj.update(np.unique(np.maximum(a[mz], b[mz])).tolist())
    keys = np.unique(np.concatenate(keys)) if keys else np.zeros(0, np.uint32)
    return keys, zero_adj


def assign_colors(countries, adj, area):
    palette = []
    for i in range(72):
        h = (i * 0.381966) % 1.0
        s = (0.40, 0.52, 0.62)[i % 3]
        v = (0.78, 0.66, 0.86)[(i // 3) % 3]
        r, g, b = colorsys.hsv_to_rgb(h, s, v)
        palette.append((int(r * 255), int(g * 255), int(b * 255)))
    used = [0] * len(palette)
    colors = [None] * len(countries)
    for i, c in enumerate(countries):
        if c["a3"] in COUNTRY_COLOR_OVERRIDES:
            colors[i] = COUNTRY_COLOR_OVERRIDES[c["a3"]]
    order = sorted(range(len(countries)), key=lambda i: -area[i])
    for i in order:
        if colors[i] is not None:
            continue
        nb = [colors[j] for j in adj[i] if colors[j] is not None]
        best, best_score = 0, -1e18
        for k, col in enumerate(palette):
            dmin = min([sum((col[t] - o[t]) ** 2 for t in range(3)) ** 0.5 for o in nb], default=400.0)
            score = dmin - used[k] * 6.0
            if score > best_score:
                best, best_score = k, score
        used[best] += 1
        colors[i] = palette[best]
    return colors


def make_borders_png(P, W, H):
    log("Sinir maskeleri uretiliyor...")
    thin = np.zeros((H, W), dtype=np.uint8)
    mx = (P[:, :-1] != P[:, 1:]) & (P[:, :-1] > 0) & (P[:, 1:] > 0)
    thin[:, :-1][mx] = 255
    my = (P[:-1, :] != P[1:, :]) & (P[:-1, :] > 0) & (P[1:, :] > 0)
    thin[:-1, :][my] = 255
    thin_img = Image.fromarray(thin)
    r = thin_img.filter(ImageFilter.GaussianBlur(0.7))
    r = np.clip(np.asarray(r).astype(np.float32) * 2.3, 0, 255).astype(np.uint8)
    g_img = thin_img.filter(ImageFilter.MaxFilter(3)).filter(ImageFilter.GaussianBlur(0.9))
    g = np.clip(np.asarray(g_img).astype(np.float32) * 1.5, 0, 255).astype(np.uint8)
    land = Image.fromarray(((P > 0).astype(np.uint8)) * 255).filter(ImageFilter.GaussianBlur(1.0))
    b = np.asarray(land)
    rgb = np.stack([r, g, b], axis=-1)
    buf = io.BytesIO()
    Image.fromarray(rgb, "RGB").save(buf, "PNG", compress_level=6)
    return buf.getvalue()


# ----------------------------------------------------------------------------- ana akis
def process(args, bm_path, admin0, admin1, tile_fn, out_dir):
    W = args.width
    lat_top, lat_bottom = args.lat_top, args.lat_bottom
    span = lat_top - lat_bottom
    H = int(round(W * span / 360.0))
    H += H % 2
    Wh = args.height_width
    Hh = H * Wh // W
    Hh -= Hh % 1
    os.makedirs(out_dir, exist_ok=True)
    log("Cikti boyutu: %dx%d (kimlik/albedo), %dx%d (yukseklik)" % (W, H, Wh, Hh))

    # 1) yukseklik
    hh = build_height(Wh, Hh, lat_top, lat_bottom, args.zoom, tile_fn)
    emin, emax = float(hh.min()), float(hh.max())
    with open(os.path.join(out_dir, "height.bin"), "wb") as f:
        f.write(hh.astype("<f2").tobytes())
    log("height.bin yazildi (min %.0f m, max %.0f m)" % (emin, emax))

    # 2) albedo
    alb = build_albedo(bm_path, W, H, lat_top, lat_bottom)
    apath = os.path.join(out_dir, "albedo.bin")
    with open(apath, "wb") as f:
        alb.save(f, "JPEG", quality=args.jpeg_quality, subsampling=0)
    del alb
    log("albedo.bin yazildi (%.1f MB)" % (os.path.getsize(apath) / 1048576.0))

    # 3) vektor katmanlari
    P, provinces, countries, cof = build_vector_layers(admin0, admin1, W, H, lat_top, span)
    N = len(provinces) - 1
    log("Toplam %d eyalet, %d ulke" % (N, len(countries)))

    ids = np.empty((H, W, 2), dtype=np.uint8)
    ids[..., 0] = (P & 255).astype(np.uint8)
    ids[..., 1] = (P >> 8).astype(np.uint8)
    with open(os.path.join(out_dir, "ids.bin"), "wb") as f:
        f.write(ids.tobytes())
    del ids

    with open(os.path.join(out_dir, "borders.bin"), "wb") as f:
        f.write(make_borders_png(P, W, H))

    # 4) istatistikler
    log("Eyalet istatistikleri hesaplaniyor...")
    keys, zero_adj = neighbor_pairs(P)
    nbrs = [[] for _ in range(N + 1)]
    for k in keys.tolist():
        a, b = k >> 16, k & 0xFFFF
        nbrs[a].append(b)
        nbrs[b].append(a)

    R = 6371.0088
    lat_rows = lat_top - (np.arange(H) + 0.5) / H * span
    dlon = 2.0 * math.pi / W
    dlat = math.radians(span) / H
    row_area = (R * dlon) * (R * dlat) * np.cos(np.radians(lat_rows))

    flat = P.ravel()
    order = np.argsort(flat, kind="stable")
    counts = np.bincount(flat, minlength=N + 1)
    starts = np.concatenate(([0], np.cumsum(counts)))
    for pid in range(1, N + 1):
        pr = provinces[pid]
        pr["id"] = pid
        c = int(counts[pid])
        if c == 0:
            pr.update({"cx": 0, "cy": 0, "area_km2": 0.0, "elev_mean": 0.0, "elev_max": 0.0,
                       "terrain": "lowland", "coastal": False, "neighbors": []})
            continue
        seg = order[starts[pid]:starts[pid + 1]]
        ys = seg // W
        xs = seg % W
        cx, cy = float(xs.mean()), float(ys.mean())
        if P[int(cy), int(cx)] != pid:
            k = int(np.argmin((xs - cx) ** 2 + (ys - cy) ** 2))
            cx, cy = float(xs[k]), float(ys[k])
        el = hh[(ys * Hh) // H, (xs * Wh) // W]
        em, ex = float(el.mean()), float(el.max())
        terrain = "mountain" if (em > 1800 or ex > 3600) else ("highland" if em > 700 else "lowland")
        pr.update({
            "cx": round(cx, 1), "cy": round(cy, 1),
            "area_km2": round(float(row_area[ys].sum()), 1),
            "elev_mean": round(em, 1), "elev_max": round(ex, 1),
            "terrain": terrain, "coastal": pid in zero_adj,
            "neighbors": sorted(nbrs[pid]),
        })
    del order, flat

    # ulke istatistikleri
    ncty = len(countries)
    c_area = [0.0] * ncty
    c_prov = [[] for _ in range(ncty)]
    for pid in range(1, N + 1):
        ci = provinces[pid]["country"]
        c_area[ci] += provinces[pid]["area_km2"]
        c_prov[ci].append(pid)
    adj = [set() for _ in range(ncty)]
    for pid in range(1, N + 1):
        for q in provinces[pid]["neighbors"]:
            a, b = provinces[pid]["country"], provinces[q]["country"]
            if a != b:
                adj[a].add(b)
    colors = assign_colors(countries, adj, c_area)

    out_c = []
    for ci, c in enumerate(countries):
        plist = [p for p in c_prov[ci] if provinces[p]["area_km2"] > 0]
        cap = max(plist, key=lambda p: provinces[p]["area_km2"]) if plist else 0
        lx, ly = c["label"]
        lab = None
        if lx is not None and ly is not None:
            try:
                px = (float(lx) + 180.0) / 360.0 * W
                py = (lat_top - float(ly)) / span * H
                if 0 <= px < W and 0 <= py < H:
                    pid_at = int(P[int(py), int(px)])
                    if pid_at > 0 and provinces[pid_at]["country"] == ci:
                        lab = [round(px, 1), round(py, 1)]
                        cap = pid_at
            except (TypeError, ValueError):
                lab = None
        if lab is None and cap:
            lab = [provinces[cap]["cx"], provinces[cap]["cy"]]
        out_c.append({
            "id": ci, "a3": c["a3"], "name": c["name"], "color": list(colors[ci]),
            "capital": cap, "label": lab or [0, 0], "area_km2": round(c_area[ci], 1),
            "provinces": len(plist),
        })

    out_p = [{k: v for k, v in provinces[pid].items()} for pid in range(1, N + 1)]
    with open(os.path.join(out_dir, "provinces.json"), "w", encoding="utf-8") as f:
        json.dump(out_p, f, ensure_ascii=False, separators=(",", ":"))
    with open(os.path.join(out_dir, "countries.json"), "w", encoding="utf-8") as f:
        json.dump(out_c, f, ensure_ascii=False, separators=(",", ":"))
    meta = {
        "width": W, "height": H, "height_width": Wh, "height_height": Hh,
        "lat_top": lat_top, "lat_bottom": lat_bottom, "lon_left": -180.0, "lon_right": 180.0,
        "elev_min": emin, "elev_max": emax,
        "province_count": N, "country_count": ncty, "version": 1,
    }
    with open(os.path.join(out_dir, "world_meta.json"), "w", encoding="utf-8") as f:
        json.dump(meta, f, indent=1)
    log("BITTI. Dosyalar: " + os.path.abspath(out_dir))
    return meta


def main():
    ap = argparse.ArgumentParser(description="RogueWorld gercek dunya veri hazirlayici")
    ap.add_argument("--out", default=os.path.join(HERE, "..", "data"))
    ap.add_argument("--width", type=int, default=8192, help="albedo/kimlik/sinir genisligi (6144 = daha hafif)")
    ap.add_argument("--height-width", type=int, default=4096, help="yukseklik haritasi genisligi")
    ap.add_argument("--zoom", type=int, default=5, help="yukseklik karo zoom (5 hizli, 6 daha detayli)")
    ap.add_argument("--lat-top", type=float, default=84.0)
    ap.add_argument("--lat-bottom", type=float, default=-58.0)
    ap.add_argument("--jpeg-quality", type=int, default=92)
    ap.add_argument("--bm-file", default="", help="elle indirdigin Blue Marble JPEG yolu")
    args = ap.parse_args()

    os.makedirs(CACHE, exist_ok=True)
    bm = find_blue_marble(args)
    admin0 = load_geojson(URL_ADMIN0, "ne_10m_admin_0_countries.geojson")
    admin1 = load_geojson(URL_ADMIN1, "ne_10m_admin_1_states_provinces.geojson")
    process(args, bm, admin0, admin1, make_tile_fetcher(args.zoom), args.out)


if __name__ == "__main__":
    main()
