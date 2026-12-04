#!/usr/bin/env python3
"""
Natural Earth Marine Geography (Seas) Data Processor for Rogue World

Converts Natural Earth marine geography polygons into game-ready format.
Uses ne_10m_geography_marine_polys.shp which contains seas and gulfs.
"""

import os
import sys
import json
import zipfile
import urllib.request
from shapely.geometry import shape, mapping, Polygon, MultiPolygon
from shapely.ops import transform, unary_union
from shapely import simplify
import pyproj

RAW_DIR = os.path.join(os.path.dirname(__file__), '..', 'raw')
OUT_DIR = os.path.join(os.path.dirname(__file__), '..', '..', '..', 'Data', 'map', 'v5')

# LOD simplification tolerances (in degrees, WGS84)
LOD_TOLERANCES = {
    'lod0': 0.05,    # ~5.5 km - world view
    'lod1': 0.02,    # ~2.2 km - regional view
    'lod2': 0.005,   # ~0.55 km - detailed view
}

# Projection for area calculations (equal-area)
PROJ_WGS84 = pyproj.CRS('EPSG:4326')
PROJ_EQUAL_AREA = pyproj.CRS('ESRI:54030')  # World Robinson
TRANSFORMER_TO_EQ = pyproj.Transformer.from_crs(PROJ_WGS84, PROJ_EQUAL_AREA, always_xy=True)
TRANSFORMER_TO_WGS = pyproj.Transformer.from_crs(PROJ_EQUAL_AREA, PROJ_WGS84, always_xy=True)

os.makedirs(RAW_DIR, exist_ok=True)
os.makedirs(OUT_DIR, exist_ok=True)

def log(msg):
    print(f"[process_seas] {msg}", flush=True)

def download_file(url, dest):
    """Download file if not exists."""
    if os.path.exists(dest):
        log(f"Already exists: {dest}")
        return
    log(f"Downloading: {url}")
    urllib.request.urlretrieve(url, dest)
    log(f"Downloaded: {dest}")

def extract_zip(zip_path, dest_dir):
    """Extract zip file."""
    log(f"Extracting: {zip_path}")
    with zipfile.ZipFile(zip_path, 'r') as z:
        z.extractall(dest_dir)

def simplify_geom(geom, tolerance):
    """Simplify geometry preserving topology."""
    if geom is None or geom.is_empty:
        return None
    try:
        simplified = simplify(geom, tolerance, preserve_topology=True)
        if simplified.is_empty:
            return geom
        return simplified
    except Exception as e:
        log(f"Warning: simplify failed: {e}")
        return geom

def geom_to_lod_dict(geom, tolerances):
    """Convert a geometry to dict of LOD geometries (as coordinate arrays)."""
    if geom is None or geom.is_empty:
        return {}
    result = {}
    for lod_name, tol in tolerances.items():
        simplified = simplify_geom(geom, tol)
        if simplified:
            result[lod_name] = mapping(simplified)['coordinates']
    return result

def compute_bbox(geom):
    """Compute bounding box [minx, miny, maxx, maxy]."""
    if geom is None or geom.is_empty:
        return None
    return list(geom.bounds)

def compute_label_point(geom):
    """Compute a good label point (representative point)."""
    if geom is None or geom.is_empty:
        return [0, 0]
    rep = geom.representative_point()
    return [float(rep.x), float(rep.y)]

def process_marine_geography():
    """Process marine geography (seas, gulfs, bays) from Natural Earth."""
    log("Processing Natural Earth Marine Geography (Seas)...")

    # Natural Earth marine geography polys - contains seas, gulfs, bays
    marine_url = "https://naciscdn.org/naturalearth/10m/physical/ne_10m_geography_marine_polys.zip"
    marine_zip = os.path.join(RAW_DIR, 'ne_10m_geography_marine_polys.zip')
    marine_shp = os.path.join(RAW_DIR, 'ne_10m_geography_marine_polys.shp')

    download_file(marine_url, marine_zip)
    extract_zip(marine_zip, RAW_DIR)

    import shapefile
    sf = shapefile.Reader(marine_shp)
    fields = [f[0] for f in sf.fields[1:]]

    # Target seas from our sea_labels.json
    target_seas = {
        'Mediterranean Sea', 'Black Sea', 'Red Sea', 'Baltic Sea', 'North Sea',
        'Persian Gulf', 'Gulf of Mexico', 'Caribbean Sea', 'South China Sea',
        'Philippine Sea', 'Coral Sea', 'Tasman Sea', 'Bering Sea', 'Sea of Okhotsk',
        'Sea of Japan', 'Yellow Sea', 'East China Sea', 'Gulf of Aden', 'Arabian Sea',
        'Bay of Bengal', 'Andaman Sea', 'Gulf of California', 'Hudson Bay',
        'Baffin Bay', 'Labrador Sea', 'Norwegian Sea', 'Barents Sea', 'Kara Sea',
        'Laptev Sea', 'East Siberian Sea', 'Chukchi Sea', 'Beaufort Sea',
        'Ross Sea', 'Weddell Sea', 'Gulf of Alaska', 'Gulf of Guinea',
        'Gulf of Carpentaria', 'Bass Strait', 'Tasman Sea', 'Timor Sea',
        'Arafura Sea', 'Molucca Sea', 'Banda Sea', 'Flores Sea', 'Ceram Sea',
        'Halmahera Sea', 'Bismarck Sea', 'Solomon Sea', 'Coral Sea',
        'Davis Strait', 'Hudson Strait', 'Foxe Basin', 'Prince Regent Inlet',
        'Gulf of Boothia', 'Amundsen Gulf', 'Mackenzie Bay', 'James Bay',
        'Gulf of St. Lawrence', 'Bay of Fundy', 'Gulf of Maine',
        'Long Island Sound', 'Chesapeake Bay', 'Delaware Bay',
        'Gulf of Honduras', 'Bay of Campeche', 'Gulf of Panama',
        'Gulf of Guayaquil', 'Gulf of Paria', 'Gulf of Maracaibo',
        'Bay of Bengal', 'Arabian Sea', 'Laccadive Sea',
        'Mozambique Channel', 'Gulf of Oman', 'Strait of Hormuz',
        'Strait of Malacca', 'Sunda Strait', 'Lombok Strait',
        'Makassar Strait', 'Celebes Sea', 'Sulu Sea', 'Visayan Sea',
        'Sibuyan Sea', 'Mindoro Strait', 'Balabac Strait',
        'Palawan Passage', 'Mindanao Sea', 'Bohol Sea', 'Camotes Sea',
        'Tañon Strait', 'Guimaras Strait', 'Panay Gulf', 'Ilocos Strait',
        'Babuyan Channel', 'Balintang Channel', 'Bashi Channel',
        'Luzon Strait', 'Taiwan Strait', 'East China Sea',
        'Yellow Sea', 'Bohai Sea', 'Korea Bay', 'Sea of Japan',
        'Peter the Great Gulf', 'Gulf of Tartary', 'La Pérouse Strait',
        'Nemuro Strait', 'Kuril Islands', 'Sea of Okhotsk',
        'Bering Sea', 'Bristol Bay', 'Norton Sound', 'Kuskokwim Bay',
        'Kotzebue Sound', 'Chukchi Sea', 'Beaufort Sea',
        'Amundsen Gulf', 'Mackenzie Bay', 'Coronation Gulf',
        'Queen Maud Gulf', 'Rasmussen Basin', 'Simpson Strait',
        'Dease Strait', 'Dolphin and Union Strait', 'Amundsen Gulf',
        'Prince of Wales Strait', 'Viscount Melville Sound',
        'Barrow Strait', 'Lancaster Sound', 'Jones Sound',
        'Smith Sound', 'Kane Basin', 'Hall Basin', 'Robeson Channel',
        'Lincoln Sea', 'Wandel Sea', 'Greenland Sea', 'Norwegian Sea',
        'Barents Sea', 'Kara Sea', 'Laptev Sea', 'East Siberian Sea',
        'Chukchi Sea', 'Beaufort Sea', 'Arctic Ocean',
        'North Atlantic Ocean', 'South Atlantic Ocean', 'North Pacific Ocean',
        'South Pacific Ocean', 'Indian Ocean', 'Southern Ocean',
        'Mediterranean Sea', 'Black Sea', 'Sea of Marmara', 'Aegean Sea',
        'Ionian Sea', 'Adriatic Sea', 'Tyrrhenian Sea', 'Ligurian Sea',
        'Balearic Sea', 'Alboran Sea', 'Strait of Gibraltar',
        'Gulf of Lion', 'Gulf of Genoa', 'Gulf of Venice',
        'Gulf of Trieste', 'Gulf of Taranto', 'Gulf of Corinth',
        'Saronic Gulf', 'Argolic Gulf', 'Myrtoan Sea', 'Cretan Sea',
        'Libyan Sea', 'Levantine Sea', 'Cilician Sea',
        'Gulf of Antalya', 'Gulf of Iskenderun', 'Gulf of Aqaba',
        'Gulf of Suez', 'Red Sea', 'Bab el Mandeb', 'Gulf of Aden',
        'Arabian Sea', 'Gulf of Oman', 'Strait of Hormuz', 'Persian Gulf',
        'Gulf of Bahrain', 'Gulf of Salwah', 'Khor Abdullah',
        'Shatt al-Arab', 'Bay of Bengal', 'Andaman Sea', 'Strait of Malacca',
        'South China Sea', 'Gulf of Thailand', 'Gulf of Tonkin',
        'East China Sea', 'Yellow Sea', 'Bohai Sea', 'Korea Strait',
        'Tsushima Strait', 'Sea of Japan', 'Tatar Strait', 'La Pérouse Strait',
        'Nemuro Strait', 'Sea of Okhotsk', 'Bering Sea', 'Gulf of Anadyr',
        'Gulf of Kamchatka', 'Avacha Bay', 'Kronotsky Bay',
        'Kamchatka Strait', 'First Kuril Strait', 'Second Kuril Strait',
        'Third Kuril Strait', 'Fourth Kuril Strait', 'Kuril Strait',
        'Boussole Strait', 'Fries Strait', 'Kruzenshtern Strait',
        'Bering Strait', 'Chukchi Sea', 'East Siberian Sea',
        'Laptev Sea', 'Kara Sea', 'Barents Sea', 'Norwegian Sea',
        'Greenland Sea', 'Lincoln Sea', 'Wandel Sea', 'Arctic Ocean',
    }

    seas = []
    found_names = set()

    for i, sr in enumerate(sf.shapeRecords()):
        rec = dict(zip(fields, sr.record))
        geom = shape(sr.shape.__geo_interface__)

        name = rec.get('NAME', '').strip()
        if not name:
            continue

        # Check if this is a target sea
        if name not in target_seas:
            continue

        if name in found_names:
            # Merge with existing
            continue

        # Compute area
        geom_eq = transform(TRANSFORMER_TO_EQ.transform, geom)
        area_km2 = geom_eq.area / 1e6

        # LOD geometries
        lod_geoms = geom_to_lod_dict(geom, LOD_TOLERANCES)

        # Label point
        label_point = compute_label_point(geom)

        sea_data = {
            'id': f'SEA_{len(seas):03d}',
            'name': name,
            'type': 'sea',
            'area_km2': round(area_km2, 1),
            'bbox': compute_bbox(geom),
            'label_point': label_point,
            'lod': lod_geoms,
        }
        seas.append(sea_data)
        found_names.add(name)
        log(f"  Sea: {name} ({area_km2:.0f} km²)")

    log(f"Total seas from marine geography: {len(seas)}")
    missing = target_seas - found_names
    if missing:
        log(f"Missing seas (not in NE marine geography): {sorted(missing)}")

    return seas

def process_ocean():
    """Process the global ocean polygon."""
    log("Processing Global Ocean...")

    ocean_url = "https://naciscdn.org/naturalearth/10m/physical/ne_10m_ocean.zip"
    ocean_zip = os.path.join(RAW_DIR, 'ne_10m_ocean.zip')
    ocean_shp = os.path.join(RAW_DIR, 'ne_10m_ocean.shp')

    download_file(ocean_url, ocean_zip)
    extract_zip(ocean_zip, RAW_DIR)

    import shapefile
    sf = shapefile.Reader(ocean_shp)
    fields = [f[0] for f in sf.fields[1:]]

    oceans = []

    for i, sr in enumerate(sf.shapeRecords()):
        rec = dict(zip(fields, sr.record))
        geom = shape(sr.shape.__geo_interface__)

        name = rec.get('NAME', 'World Ocean')

        # Compute area
        geom_eq = transform(TRANSFORMER_TO_EQ.transform, geom)
        area_km2 = geom_eq.area / 1e6

        # LOD geometries
        lod_geoms = geom_to_lod_dict(geom, LOD_TOLERANCES)

        # Label point
        label_point = compute_label_point(geom)

        ocean_data = {
            'id': f'OCEAN_{i:03d}',
            'name': name,
            'type': 'ocean',
            'area_km2': round(area_km2, 1),
            'bbox': compute_bbox(geom),
            'label_point': label_point,
            'lod': lod_geoms,
        }
        oceans.append(ocean_data)
        log(f"  Ocean: {name} ({area_km2:.0f} km²)")

    return oceans

def main():
    log("=" * 60)
    log("Natural Earth Marine/Sea Data Processor - Rogue World")
    log("=" * 60)

    seas = process_marine_geography()
    oceans = process_ocean()

    # Combine for convenience
    all_water = oceans + seas
    out_path = os.path.join(OUT_DIR, 'water_bodies_lonlat.json')
    with open(out_path, 'w', encoding='utf-8') as f:
        json.dump({'water_bodies': all_water}, f, ensure_ascii=False, separators=(',', ':'))

    log(f"Total water bodies: {len(all_water)} (oceans: {len(oceans)}, seas: {len(seas)})")
    log(f"Saved to: {out_path}")

    # Also save separately
    with open(os.path.join(OUT_DIR, 'seas_lonlat.json'), 'w', encoding='utf-8') as f:
        json.dump({'seas': seas}, f, ensure_ascii=False, separators=(',', ':'))

    with open(os.path.join(OUT_DIR, 'oceans_lonlat.json'), 'w', encoding='utf-8') as f:
        json.dump({'oceans': oceans}, f, ensure_ascii=False, separators=(',', ':'))

    log("=" * 60)
    log("SEA/OCEAN PROCESSING COMPLETE")
    log("=" * 60)

if __name__ == '__main__':
    main()