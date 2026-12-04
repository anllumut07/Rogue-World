#!/usr/bin/env python3
"""
Natural Earth Ocean Data Processor for Rogue World

Converts Natural Earth ocean shapefile into game-ready format:
- Ocean polygons with LOD
- Sea polygons (major seas)
- Outputs to: ../../Data/map/v5/oceans_lonlat.json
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
    print(f"[process_oceans] {msg}", flush=True)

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

def process_oceans():
    log("Processing Natural Earth Oceans...")

    # Natural Earth ocean data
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

        name = rec.get('NAME', f'Ocean_{i}')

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

    log(f"Total oceans: {len(oceans)}")

    # Save
    out_path = os.path.join(OUT_DIR, 'oceans_lonlat.json')
    with open(out_path, 'w', encoding='utf-8') as f:
        json.dump({'oceans': oceans}, f, ensure_ascii=False, separators=(',', ':'))

    log(f"Saved to: {out_path}")
    return oceans

def process_seas():
    """Process major seas from Natural Earth lakes + manual additions for major seas."""
    log("Processing Major Seas...")

    # Natural Earth lakes includes some seas
    lakes_url = "https://naciscdn.org/naturalearth/10m/physical/ne_10m_lakes.zip"
    lakes_zip = os.path.join(RAW_DIR, 'ne_10m_lakes.zip')
    lakes_shp = os.path.join(RAW_DIR, 'ne_10m_lakes.shp')

    download_file(lakes_url, lakes_zip)
    extract_zip(lakes_zip, RAW_DIR)

    import shapefile
    sf = shapefile.Reader(lakes_shp)
    fields = [f[0] for f in sf.fields[1:]]

    seas = []

    # Major seas we want to include (from sea_labels.json)
    target_seas = {
        'Mediterranean Sea', 'Black Sea', 'Red Sea', 'Baltic Sea', 'North Sea',
        'Persian Gulf', 'Gulf of Mexico', 'Caribbean Sea', 'South China Sea',
        'Philippine Sea', 'Coral Sea', 'Tasman Sea', 'Bering Sea', 'Sea of Okhotsk',
        'Sea of Japan', 'Yellow Sea', 'East China Sea', 'Gulf of Aden', 'Arabian Sea',
        'Bay of Bengal', 'Andaman Sea', 'Gulf of California', 'Hudson Bay',
        'Baffin Bay', 'Labrador Sea', 'Norwegian Sea', 'Barents Sea', 'Kara Sea',
        'Laptev Sea', 'East Siberian Sea', 'Chukchi Sea', 'Beaufort Sea',
        'Ross Sea', 'Weddell Sea'
    }

    for i, sr in enumerate(sf.shapeRecords()):
        rec = dict(zip(fields, sr.record))
        geom = shape(sr.shape.__geo_interface__)

        name = rec.get('NAME', '')
        if name not in target_seas:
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
        log(f"  Sea: {name} ({area_km2:.0f} km²)")

    log(f"Total seas from NE lakes: {len(seas)}")

    # Some seas might be missing from NE lakes - we could add them manually or from another source
    # For now, save what we have
    out_path = os.path.join(OUT_DIR, 'seas_lonlat.json')
    with open(out_path, 'w', encoding='utf-8') as f:
        json.dump({'seas': seas}, f, ensure_ascii=False, separators=(',', ':'))

    log(f"Saved to: {out_path}")
    return seas

def main():
    log("=" * 60)
    log("Natural Earth Ocean/Sea Data Processor - Rogue World")
    log("=" * 60)

    oceans = process_oceans()
    seas = process_seas()

    # Combine for convenience
    all_water = oceans + seas
    out_path = os.path.join(OUT_DIR, 'water_bodies_lonlat.json')
    with open(out_path, 'w', encoding='utf-8') as f:
        json.dump({'water_bodies': all_water}, f, ensure_ascii=False, separators=(',', ':'))

    log(f"Combined water bodies: {len(all_water)}")
    log(f"Saved to: {out_path}")

    log("=" * 60)
    log("OCEAN/SEA PROCESSING COMPLETE")
    log("=" * 60)

if __name__ == '__main__':
    main()