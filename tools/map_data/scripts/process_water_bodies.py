#!/usr/bin/env python3
"""
Natural Earth Water Bodies Data Processor for Rogue World

Converts Natural Earth marine geography polygons (ne_10m_geography_marine_polys.shp)
into game-ready format. This file contains all oceans, seas, gulfs, bays with polygons.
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
    print(f"[process_water_bodies] {msg}", flush=True)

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
    """Process marine geography (oceans, seas, gulfs, bays) from Natural Earth."""
    log("Processing Natural Earth Marine Geography...")

    # Natural Earth marine geography polys - contains oceans, seas, gulfs, bays
    marine_url = "https://naciscdn.org/naturalearth/10m/physical/ne_10m_geography_marine_polys.zip"
    marine_zip = os.path.join(RAW_DIR, 'ne_10m_geography_marine_polys.zip')
    marine_shp = os.path.join(RAW_DIR, 'ne_10m_geography_marine_polys.shp')

    download_file(marine_url, marine_zip)
    extract_zip(marine_zip, RAW_DIR)

    import shapefile
    sf = shapefile.Reader(marine_shp)
    fields = [f[0] for f in sf.fields[1:]]

    # We'll categorize by featurecla
    oceans = []
    seas = []
    gulfs = []
    bays = []
    straits = []

    for i, sr in enumerate(sf.shapeRecords()):
        rec = dict(zip(fields, sr.record))
        geom = shape(sr.shape.__geo_interface__)

        featurecla = rec.get('featurecla', '').lower()
        name = rec.get('name', '').strip() or rec.get('NAME', '').strip()
        label = rec.get('label', '').strip()

        if not name:
            continue

        # Compute area
        geom_eq = transform(TRANSFORMER_TO_EQ.transform, geom)
        area_km2 = geom_eq.area / 1e6

        # LOD geometries
        lod_geoms = geom_to_lod_dict(geom, LOD_TOLERANCES)

        # Label point
        label_point = compute_label_point(geom)

        water_data = {
            'id': f'WATER_{len(oceans) + len(seas) + len(gulfs) + len(bays) + len(straits):04d}',
            'name': name,
            'label': label,
            'featurecla': featurecla,
            'area_km2': round(area_km2, 1),
            'bbox': compute_bbox(geom),
            'label_point': label_point,
            'lod': lod_geoms,
        }

        if featurecla == 'ocean':
            oceans.append(water_data)
            log(f"  Ocean: {name} ({area_km2:.0f} km²)")
        elif featurecla == 'sea':
            seas.append(water_data)
            log(f"  Sea: {name} ({area_km2:.0f} km²)")
        elif featurecla == 'gulf':
            gulfs.append(water_data)
            log(f"  Gulf: {name} ({area_km2:.0f} km²)")
        elif featurecla == 'bay':
            bays.append(water_data)
            log(f"  Bay: {name} ({area_km2:.0f} km²)")
        elif featurecla == 'strait':
            straits.append(water_data)
            log(f"  Strait: {name} ({area_km2:.0f} km²)")
        else:
            log(f"  Unknown ({featurecla}): {name} ({area_km2:.0f} km²)")

    all_water = oceans + seas + gulfs + bays + straits
    log(f"Total water bodies: {len(all_water)} (oceans: {len(oceans)}, seas: {len(seas)}, gulfs: {len(gulfs)}, bays: {len(bays)}, straits: {len(straits)})")

    return all_water

def main():
    log("=" * 60)
    log("Natural Earth Water Bodies Data Processor - Rogue World")
    log("=" * 60)

    all_water = process_marine_geography()

    # Save combined
    out_path = os.path.join(OUT_DIR, 'water_bodies_lonlat.json')
    with open(out_path, 'w', encoding='utf-8') as f:
        json.dump({'water_bodies': all_water}, f, ensure_ascii=False, separators=(',', ':'))

    log(f"Saved combined to: {out_path}")

    # Also save categorized
    # (we'd need to return categorized data for this)
    # For now just save combined

    log("=" * 60)
    log("WATER BODIES PROCESSING COMPLETE")
    log("=" * 60)

if __name__ == '__main__':
    main()