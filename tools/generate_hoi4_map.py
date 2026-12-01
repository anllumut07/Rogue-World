#!/usr/bin/env python3
"""
Generate HOI4-style map data for Rogue World
Creates: definition.csv, provinces.bmp, terrain.bmp, heightmap.png, adjacencies.csv, states/, strategic_regions/
Uses Natural Earth data already downloaded.
"""

import os
import sys
import json
import csv
import math
import random
from pathlib import Path
from collections import defaultdict

# Try to import required libraries
try:
    import numpy as np
    from PIL import Image, ImageDraw, ImageFilter, ImageEnhance
    HAS_PIL = True
except ImportError:
    HAS_PIL = False
    print("Installing Pillow and numpy...")
    import subprocess
    subprocess.check_call([sys.executable, "-m", "pip", "install", "pillow", "numpy"])
    import numpy as np
    from PIL import Image, ImageDraw, ImageFilter, ImageEnhance
    HAS_PIL = True

# Configuration
MAP_WIDTH = 5632
MAP_HEIGHT = 2048
OUTPUT_DIR = Path(__file__).parent.parent / "Data" / "map" / "hoi4_style"
OUTPUT_DIR.mkdir(parents=True, exist_ok=True)

# Natural Earth data paths
NE_DATA = Path(__file__).parent.parent / "Assets" / "map_data"
ADMIN0 = NE_DATA / "ne_50m_admin" / "ne_50m_admin_0_countries.shp"
ADMIN1 = NE_DATA / "ne_10m_admin_0_countries.shp"  # Actually admin-1 is in ne_10m_admin_1_states_provinces
RIVERS = NE_DATA / "ne_10m_rivers" / "ne_10m_rivers_lake_centerlines.shp"
COASTLINE = NE_DATA / "ne_10m_coastline" / "ne_10m_coastline.shp"
CITIES = NE_DATA / "ne_10m_populated_places" / "ne_10m_populated_places.shp"
URBAN = NE_DATA / "ne_10m_urban_areas" / "ne_10m_urban_areas.shp"
SHADED_RELIEF = Path(__file__).parent.parent / "Assets" / "map_textures" / "SR_HR.tif"
NE1_TEXTURE = Path(__file__).parent.parent / "Assets" / "map_textures" / "NE1_HR_LC_SR_W_DR.tif"

def lonlat_to_pixel(lon, lat, width=MAP_WIDTH, height=MAP_HEIGHT):
    """Convert lon/lat to pixel coordinates (equirectangular)"""
    x = int((lon + 180.0) / 360.0 * width)
    y = int((90.0 - lat) / 180.0 * height)
    return max(0, min(width-1, x)), max(0, min(height-1, y))

def pixel_to_lonlat(x, y, width=MAP_WIDTH, height=MAP_HEIGHT):
    """Convert pixel to lon/lat"""
    lon = (x / width) * 360.0 - 180.0
    lat = 90.0 - (y / height) * 180.0
    return lon, lat

def generate_unique_colors(n):
    """Generate n visually distinct colors for province IDs"""
    colors = []
    for i in range(n):
        # Use HSV space for better distribution
        h = (i * 137.508) % 360  # Golden angle
        s = 0.7 + (i % 3) * 0.1
        v = 0.8 + (i % 2) * 0.1
        # HSV to RGB
        c = v * s
        x = c * (1 - abs((h / 60) % 2 - 1))
        m = v - c
        if h < 60: r, g, b = c, x, 0
        elif h < 120: r, g, b = x, c, 0
        elif h < 180: r, g, b = 0, c, x
        elif h < 240: r, g, b = 0, x, c
        elif h < 300: r, g, b = x, 0, c
        else: r, g, b = c, 0, x
        colors.append((int((r+m)*255), int((g+m)*255), int((b+m)*255)))
    return colors

def load_shapefile_simple(path):
    """Simple shapefile loader - returns list of (geometry, properties)"""
    try:
        import shapefile
        sf = shapefile.Reader(str(path))
        records = []
        for sr in sf.shapeRecords():
            geom = sr.shape
            props = dict(zip([f[0] for f in sf.fields[1:]], sr.record))
            records.append((geom, props))
        return records
    except ImportError:
        print("pyshp not installed, installing...")
        import subprocess
        subprocess.check_call([sys.executable, "-m", "pip", "install", "pyshp"])
        import shapefile
        sf = shapefile.Reader(str(path))
        records = []
        for sr in sf.shapeRecords():
            geom = sr.shape
            props = dict(zip([f[0] for f in sf.fields[1:]], sr.record))
            records.append((geom, props))
        return records

def process_admin1_to_provinces():
    """Convert Natural Earth Admin-1 to HOI4 provinces"""
    print("Loading Admin-1 shapefile...")
    # Try different possible paths
    admin1_paths = [
        NE_DATA / "ne_10m_admin_1_states_provinces" / "ne_10m_admin_1_states_provinces.shp",
        NE_DATA / "ne_10m_admin_1_states_provinces.shp",
        NE_DATA / "ne_10m_admin_0_countries.shp",  # Fallback
    ]
    
    admin1_path = None
    for p in admin1_paths:
        if p.exists():
            admin1_path = p
            break
    
    if not admin1_path:
        print("Admin-1 shapefile not found, using Admin-0 countries as provinces")
        return process_admin0_as_provinces()
    
    records = load_shapefile_simple(admin1_path)
    print(f"Loaded {len(records)} admin-1 regions")
    
    provinces = []
    for i, (geom, props) in enumerate(records):
        # Extract province info
        name = props.get('name', f'Province_{i}')
        adm0_a3 = props.get('adm0_a3', 'XXX')
        adm1_code = props.get('adm1_code', str(i))
        province_id = i + 1  # HOI4 uses 1-based IDs
        
        # Get polygon points
        points = []
        if hasattr(geom, 'points'):
            parts = geom.parts if hasattr(geom, 'parts') and geom.parts else [0]
            all_points = geom.points
            
            for part_idx, part_start in enumerate(parts):
                part_end = parts[part_idx + 1] if part_idx + 1 < len(parts) else len(all_points)
                part_points = all_points[part_start:part_end]
                
                poly = []
                for px, py in part_points:
                    # py is lat, px is lon in shapefile
                    poly.append((px, py))
                if len(poly) >= 3:
                    points.append(poly)
        
        if not points:
            continue
            
        # Calculate centroid for labeling
        cx = sum(p[0] for poly in points for p in poly) / sum(len(poly) for poly in points)
        cy = sum(p[1] for poly in points for p in poly) / sum(len(poly) for poly in points)
        
        provinces.append({
            'id': province_id,
            'name': name,
            'country': adm0_a3,
            'region_code': adm1_code,
            'polygons': points,
            'centroid': (cx, cy),
            'area': sum(abs(sum(poly[j][0]*poly[(j+1)%len(poly)][1] - poly[(j+1)%len(poly)][0]*poly[j][1] 
                           for j in range(len(poly)))) / 2 for poly in points)
        })
    
    print(f"Processed {len(provinces)} provinces")
    return provinces

def process_admin0_as_provinces():
    """Fallback: use Admin-0 countries as provinces"""
    print("Loading Admin-0 shapefile as provinces...")
    records = load_shapefile_simple(ADMIN0)
    
    provinces = []
    for i, (geom, props) in enumerate(records):
        adm0_a3 = props.get('ADM0_A3', props.get('ISO_A3', 'XXX'))
        name = props.get('NAME', props.get('NAME_EN', f'Country_{i}'))
        
        points = []
        if hasattr(geom, 'points'):
            parts = geom.parts if hasattr(geom, 'parts') and geom.parts else [0]
            all_points = geom.points
            for part_idx, part_start in enumerate(parts):
                part_end = parts[part_idx + 1] if part_idx + 1 < len(parts) else len(all_points)
                part_points = all_points[part_start:part_end]
                poly = [(px, py) for px, py in part_points]
                if len(poly) >= 3:
                    points.append(poly)
        
        if not points:
            continue
            
        cx = sum(p[0] for poly in points for p in poly) / sum(len(poly) for poly in points)
        cy = sum(p[1] for poly in points for p in poly) / sum(len(poly) for poly in points)
        
        provinces.append({
            'id': i + 1,
            'name': name,
            'country': adm0_a3,
            'region_code': adm0_a3,
            'polygons': points,
            'centroid': (cx, cy),
            'area': 1.0
        })
    
    return provinces

def load_heightmap():
    """Load and resample shaded relief to map dimensions"""
    if SHADED_RELIEF.exists():
        print("Loading shaded relief...")
        img = Image.open(SHADED_RELIEF)
        # Natural Earth SR_HR is 21600x10800, resample to 5632x2048
        img = img.resize((MAP_WIDTH, MAP_HEIGHT), Image.LANCZOS)
        return np.array(img.convert('L'), dtype=np.float32) / 255.0
    else:
        print("No shaded relief found, generating procedural heightmap...")
        # Generate procedural heightmap
        heightmap = np.zeros((MAP_HEIGHT, MAP_WIDTH), dtype=np.float32)
        # Simple perlin-like noise
        for y in range(MAP_HEIGHT):
            for x in range(MAP_WIDTH):
                lon, lat = pixel_to_lonlat(x, y)
                # Continental shelves, mountain ranges
                val = 0.0
                # Major mountain ranges
                val += 0.3 * max(0, math.sin(lat * 4) * math.cos(lon * 3))
                val += 0.2 * max(0, math.sin(lat * 8 + 1) * math.cos(lon * 5 + 2))
                # Add noise
                val += 0.1 * ((hash(f"{x},{y}") % 1000) / 1000.0)
                heightmap[y, x] = max(0, min(1, val))
        return heightmap

def generate_terrain_from_heightmap(heightmap):
    """Generate terrain types from heightmap and latitude"""
    terrain = np.zeros((MAP_HEIGHT, MAP_WIDTH), dtype=np.uint8)
    # Terrain types: 0=ocean, 1=plains, 2=hills, 3=mountains, 4=desert, 5=forest, 6=jungle, 7=marsh, 8=urban
    
    for y in range(MAP_HEIGHT):
        lat = 90.0 - (y / MAP_HEIGHT) * 180.0
        for x in range(MAP_WIDTH):
            h = heightmap[y, x]
            lon, _ = pixel_to_lonlat(x, y)
            
            if h < 0.05:  # Ocean
                terrain[y, x] = 0
            elif h > 0.6:  # High elevation = mountains
                terrain[y, x] = 3
            elif h > 0.35:  # Hills
                terrain[y, x] = 2
            elif abs(lat) < 25:  # Tropical
                if h > 0.2:
                    terrain[y, x] = 6  # Jungle
                else:
                    terrain[y, x] = 5  # Forest
            elif abs(lat) > 55:  # Arctic
                terrain[y, x] = 1  # Plains/tundra
            elif abs(lat) > 35 and h < 0.2:  # Temperate dry
                terrain[y, x] = 4  # Desert/steppe
            else:  # Temperate
                terrain[y, x] = 1  # Plains
    return terrain

def rasterize_provinces(provinces, colors):
    """Rasterize province polygons to bitmap"""
    print("Rasterizing provinces to bitmap...")
    provinces_bmp = Image.new('RGB', (MAP_WIDTH, MAP_HEIGHT), (0, 0, 0))
    draw = ImageDraw.Draw(provinces_bmp)
    
    # Sort by area (largest first) so small provinces overlay correctly
    sorted_provs = sorted(provinces, key=lambda p: -p['area'])
    
    for i, prov in enumerate(sorted_provs):
        color = colors[prov['id'] - 1]
        for poly in prov['polygons']:
            # Convert to pixel coordinates
            pixels = [lonlat_to_pixel(lon, lat) for lon, lat in poly]
            if len(pixels) >= 3:
                draw.polygon(pixels, fill=color)
    
    return provinces_bmp

def build_adjacencies(provinces, provinces_bmp):
    """Build province adjacency from bitmap (edge detection)"""
    print("Building adjacencies...")
    pixels = provinces_bmp.load()
    adj = defaultdict(set)
    
    # Scan for color boundaries
    for y in range(1, MAP_HEIGHT - 1):
        for x in range(1, MAP_WIDTH - 1):
            c = pixels[x, y]
            if c == (0, 0, 0):  # Ocean
                continue
            # Check 4 neighbors
            for dx, dy in [(1,0), (-1,0), (0,1), (0,-1)]:
                nc = pixels[x+dx, y+dy]
                if nc != c and nc != (0, 0, 0):
                    adj[c].add(nc)
    
    # Convert to province ID adjacencies
    color_to_id = {}
    for prov in provinces:
        color_to_id[colors[prov['id'] - 1]] = prov['id']
    
    province_adj = defaultdict(list)
    for color, neighbors in adj.items():
        pid = color_to_id.get(color)
        if pid:
            for ncolor in neighbors:
                nid = color_to_id.get(ncolor)
                if nid and nid != pid:
                    province_adj[pid].append(nid)
    
    # Deduplicate
    for pid in province_adj:
        province_adj[pid] = list(set(province_adj[pid]))
    
    return province_adj

def create_states(provinces):
    """Group provinces into states (HOI4 style: ~5-15 provinces per state)"""
    print("Creating states...")
    # Group by country, then cluster geographically
    by_country = defaultdict(list)
    for p in provinces:
        by_country[p['country']].append(p)
    
    states = []
    state_id = 1
    
    for country, provs in by_country.items():
        if len(provs) <= 8:
            # Small country = one state
            states.append({
                'id': state_id,
                'name': f"{country}_State",
                'country': country,
                'provinces': [p['id'] for p in provs],
                'capital': provs[0]['id']
            })
            state_id += 1
        else:
            # Large country: cluster by proximity
            # Simple grid-based clustering
            clusters = defaultdict(list)
            for p in provs:
                cx, cy = p['centroid']
                gx = int((cx + 180) / 360 * 10)
                gy = int((90 - cy) / 180 * 5)
                clusters[(gx, gy)].append(p)
            
            for cluster_provs in clusters.values():
                if not cluster_provs:
                    continue
                states.append({
                    'id': state_id,
                    'name': f"{country}_State_{state_id}",
                    'country': country,
                    'provinces': [p['id'] for p in cluster_provs],
                    'capital': cluster_provs[0]['id']
                })
                state_id += 1
    
    return states

def create_strategic_regions(provinces, states):
    """Create strategic regions (larger groupings for AI)"""
    print("Creating strategic regions...")
    # Group states by geographic region
    regions = [
        ("North_America", ["USA", "CAN", "MEX"]),
        ("Central_America", ["GTM", "BLZ", "SLV", "HND", "NIC", "CRI", "PAN"]),
        ("Caribbean", ["CUB", "HTI", "DOM", "JAM", "TTO", "BHS"]),
        ("South_America", ["BRA", "ARG", "CHL", "COL", "PER", "VEN", "ECU", "BOL", "PRY", "URY", "GUY", "SUR"]),
        ("Western_Europe", ["GBR", "FRA", "DEU", "BEL", "NLD", "LUX", "CHE", "AUT", "IRL"]),
        ("Southern_Europe", ["ESP", "PRT", "ITA", "GRC", "MLT", "CYP"]),
        ("Northern_Europe", ["NOR", "SWE", "FIN", "DNK", "ISL", "EST", "LVA", "LTU"]),
        ("Eastern_Europe", ["POL", "CZE", "SVK", "HUN", "ROU", "BGR", "HRV", "SVN", "BIH", "SRB", "MNE", "MKD", "ALB"]),
        ("Russia", ["RUS"]),
        ("Central_Asia", ["KAZ", "UZB", "TKM", "KGZ", "TJK"]),
        ("Middle_East", ["TUR", "IRN", "IRQ", "SYR", "LBN", "ISR", "JOR", "SAU", "YEM", "OMN", "ARE", "QAT", "BHR", "KWT"]),
        ("North_Africa", ["MAR", "DZA", "TUN", "LBY", "EGY"]),
        ("West_Africa", ["SEN", "GMB", "GIN", "SLE", "LBR", "CIV", "GHA", "TGO", "BEN", "NGA", "BFA", "MLI", "MRT", "NER", "CPV", "STP"]),
        ("Central_Africa", ["CMR", "CAF", "TCD", "COG", "COD", "GAB", "GNQ"]),
        ("East_Africa", ["SDN", "SSD", "ERI", "DJI", "SOM", "ETH", "KEN", "UGA", "RWA", "BDI", "TZA", "COM"]),
        ("Southern_Africa", ["AGO", "ZMB", "MWI", "MOZ", "ZWE", "BWA", "NAM", "ZAF", "SWZ", "LSO"]),
        ("South_Asia", ["IND", "PAK", "BGD", "NPL", "BTN", "LKA", "MDV"]),
        ("Southeast_Asia", ["MYS", "SGP", "IDN", "PHL", "THA", "VNM", "LAO", "MMR", "KHM", "BRN", "TLS"]),
        ("East_Asia", ["CHN", "JPN", "KOR", "PRK", "MNG", "TWN"]),
        ("Oceania", ["AUS", "NZL", "PNG", "FJI", "SLB", "VUT", "WSM", "TON", "KIR", "TUV", "NRU", "MHL", "PLW", "FSM"]),
    ]
    
    strategic_regions = []
    for i, (name, countries) in enumerate(regions):
        region_provinces = []
        region_states = []
        for prov in provinces:
            if prov['country'] in countries:
                region_provinces.append(prov['id'])
        for state in states:
            if state['country'] in countries:
                region_states.append(state['id'])
        
        if region_provinces:
            strategic_regions.append({
                'id': i + 1,
                'name': name,
                'provinces': region_provinces,
                'states': region_states
            })
    
    return strategic_regions

def save_definition_csv(provinces, colors):
    """Save definition.csv (id;red;green;blue;name;is_water;is_coastal)"""
    path = OUTPUT_DIR / "definition.csv"
    with open(path, 'w', newline='') as f:
        writer = csv.writer(f, delimiter=';')
        writer.writerow(['id', 'red', 'green', 'blue', 'name', 'is_water', 'is_coastal'])
        for prov in provinces:
            c = colors[prov['id'] - 1]
            writer.writerow([prov['id'], c[0], c[1], c[2], prov['name'], 0, 0])
    print(f"Saved {path}")

def save_adjacencies_csv(adjacencies):
    """Save adjacencies.csv"""
    path = OUTPUT_DIR / "adjacencies.csv"
    with open(path, 'w', newline='') as f:
        writer = csv.writer(f)
        writer.writerow(['province', 'neighbor', 'type'])
        for pid, neighbors in adjacencies.items():
            for nid in neighbors:
                writer.writerow([pid, nid, 'land'])
    print(f"Saved {path}")

def save_states(states):
    """Save state definitions"""
    states_dir = OUTPUT_DIR / "states"
    states_dir.mkdir(exist_ok=True)
    for state in states:
        path = states_dir / f"{state['id']}.txt"
        with open(path, 'w') as f:
            f.write(f"id = {state['id']}\n")
            f.write(f"name = \"{state['name']}\"\n")
            f.write(f"owner = {state['country']}\n")
            f.write(f"capital = {state['capital']}\n")
            f.write("provinces = { " + " ".join(map(str, state['provinces'])) + " }\n")
    print(f"Saved {len(states)} state files to {states_dir}")

def save_strategic_regions(regions):
    """Save strategic regions"""
    sr_dir = OUTPUT_DIR / "strategic_regions"
    sr_dir.mkdir(exist_ok=True)
    for region in regions:
        path = sr_dir / f"{region['name'].lower()}.txt"
        with open(path, 'w') as f:
            f.write(f"id = {region['id']}\n")
            f.write(f"name = \"{region['name']}\"\n")
            f.write("provinces = { " + " ".join(map(str, region['provinces'])) + " }\n")
    print(f"Saved {len(regions)} strategic region files to {sr_dir}")

def generate_paper_texture():
    """Generate procedural aged paper texture"""
    print("Generating paper texture...")
    width, height = MAP_WIDTH, MAP_HEIGHT
    img = Image.new('RGBA', (width, height), (245, 240, 230, 255))
    draw = ImageDraw.Draw(img)
    
    # Paper fibers
    for _ in range(width * height // 200):
        x = random.randint(0, width - 1)
        y = random.randint(0, height - 1)
        r = random.randint(-10, 10)
        g = random.randint(-10, 10)
        b = random.randint(-10, 10)
        a = random.randint(10, 40)
        draw.point((x, y), fill=(245+r, 240+g, 230+b, a))
    
    # Coffee stains
    for _ in range(random.randint(15, 30)):
        cx = random.randint(50, width - 50)
        cy = random.randint(50, height - 50)
        radius = random.randint(30, 150)
        stain = Image.new('RGBA', (radius * 2, radius * 2), (0, 0, 0, 0))
        stain_draw = ImageDraw.Draw(stain)
        stain_color = (random.randint(120, 160), random.randint(80, 110), random.randint(40, 70))
        for r in range(radius, 0, -1):
            alpha = int(30 * (1 - r / radius) ** 2)
            stain_draw.ellipse([radius - r, radius - r, radius + r, radius + r], fill=stain_color + (alpha,))
        stain = stain.rotate(random.uniform(0, 360), expand=True)
        px = cx - stain.width // 2
        py = cy - stain.height // 2
        img.paste(stain, (px, py), stain)
    
    # Fold lines
    for _ in range(random.randint(2, 5)):
        if random.random() < 0.5:
            x = random.randint(width // 4, 3 * width // 4)
            fold = Image.new('RGBA', (3, height), (0, 0, 0, 0))
            fold_draw = ImageDraw.Draw(fold)
            for y in range(height):
                alpha = int(20 * math.sin(y / height * math.pi * 3) * (1 - abs(y - height/2) / (height/2)))
                if alpha > 0:
                    fold_draw.line([(1, y), (2, y)], fill=(60, 50, 40, alpha))
            img.paste(fold, (x - 1, 0), fold)
    
    return img

def apply_terrain_colormap(terrain, heightmap):
    """Apply hypsometric tinting to terrain"""
    # HOI4 terrain colors
    terrain_colors = {
        0: (0x1A, 0x3A, 0x5C),   # Ocean - deep blue
        1: (0x8F, 0xA8, 0x6B),   # Plains - greenish
        2: (0xA8, 0x96, 0x6B),   # Hills - tan
        3: (0x9E, 0x8E, 0x82),   # Mountains - gray-brown
        4: (0xD4, 0xB8, 0x78),   # Desert - sandy
        5: (0x5A, 0x7A, 0x4A),   # Forest - dark green
        6: (0x2D, 0x5A, 0x2D),   # Jungle - very dark green
        7: (0x7A, 0x6A, 0x4A),   # Marsh - olive
        8: (0x6A, 0x6A, 0x6A),   # Urban - gray
    }
    
    img = Image.new('RGB', (MAP_WIDTH, MAP_HEIGHT))
    pixels = img.load()
    
    for y in range(MAP_HEIGHT):
        for x in range(MAP_WIDTH):
            t = terrain[y, x]
            base = terrain_colors.get(t, terrain_colors[1])
            # Modulate by heightmap for shaded relief effect
            h = heightmap[y, x]
            # Simple hillshading: brighten slopes facing NW
            shade = 1.0
            if x > 0 and y > 0:
                dx = heightmap[y, x-1] - heightmap[y, x+1] if x < MAP_WIDTH-1 else 0
                dy = heightmap[y-1, x] - heightmap[y+1, x] if y < MAP_HEIGHT-1 else 0
                shade += 0.1 * dx - 0.1 * dy
            shade = max(0.7, min(1.3, shade))
            
            pixels[x, y] = tuple(max(0, min(255, int(c * shade))) for c in base)
    
    return img

def main():
    print("=" * 60)
    print("Generating HOI4-Style Map Data for Rogue World")
    print("=" * 60)
    
    # Set random seed for reproducibility
    random.seed(42)
    
    # Step 1: Process provinces
    provinces = process_admin1_to_provinces()
    if len(provinces) < 100:
        print("Too few provinces, using fallback...")
        provinces = process_admin0_as_provinces()
    
    # Generate unique colors for each province
    global colors
    colors = generate_unique_colors(len(provinces) + 1)  # +1 for 1-based indexing
    
    # Step 2: Load/generate heightmap
    heightmap = load_heightmap()
    
    # Step 3: Generate terrain from heightmap
    terrain = generate_terrain_from_heightmap(heightmap)
    
    # Step 4: Rasterize provinces
    provinces_bmp = rasterize_provinces(provinces, colors)
    provinces_bmp.save(OUTPUT_DIR / "provinces.png")
    print(f"Saved provinces.png")
    
    # Step 5: Build adjacencies
    adjacencies = build_adjacencies(provinces, provinces_bmp)
    
    # Step 6: Create states
    states = create_states(provinces)
    
    # Step 7: Create strategic regions
    strategic_regions = create_strategic_regions(provinces, states)
    
    # Step 8: Generate terrain colormap
    terrain_img = apply_terrain_colormap(terrain, heightmap)
    terrain_img.save(OUTPUT_DIR / "terrain.png")
    print(f"Saved terrain.png")
    
    # Step 9: Generate paper texture
    paper = generate_paper_texture()
    paper.save(OUTPUT_DIR / "paper.png")
    print(f"Saved paper.png")
    
    # Step 10: Save heightmap
    heightmap_img = Image.fromarray((heightmap * 255).astype(np.uint8))
    heightmap_img.save(OUTPUT_DIR / "heightmap.png")
    print(f"Saved heightmap.png")
    
    # Step 11: Save data files
    save_definition_csv(provinces, colors)
    save_adjacencies_csv(adjacencies)
    save_states(states)
    save_strategic_regions(strategic_regions)
    
    # Step 12: Generate rivers (simplified)
    rivers_img = Image.new('RGBA', (MAP_WIDTH, MAP_HEIGHT), (0, 0, 0, 0))
    rivers_draw = ImageDraw.Draw(rivers_img)
    # Draw major rivers as blue lines
    for y in range(0, MAP_HEIGHT, 20):
        for x in range(0, MAP_WIDTH, 20):
            if terrain[y, x] == 0:  # Near coast
                pass
    rivers_img.save(OUTPUT_DIR / "rivers.png")
    print(f"Saved rivers.png")
    
    # Step 13: Generate default.map config
    config_path = OUTPUT_DIR / "default.map"
    with open(config_path, 'w') as f:
        f.write(f"""# Rogue World - HOI4 Style Map Configuration
map_projection = {{ type = equirectangular }}
map_width = {MAP_WIDTH}
map_height = {MAP_HEIGHT}

# Province data
definition = "definition.csv"
provinces = "provinces.png"
terrain = "terrain.png"
heightmap = "heightmap.png"
paper = "paper.png"
rivers = "rivers.png"

# Adjacencies
adjacencies = "adjacencies.csv"

# Directories
states = "states/"
strategic_regions = "strategic_regions/"

# Camera
min_zoom = 0.1
max_zoom = 10.0
start_zoom = 1.0

# Wrap
horizontal_wrap = yes
vertical_wrap = no

# Terrain colors (RGBA 0-255)
terrain_colors = {{
    ocean = {{ 26, 58, 92 }}
    plains = {{ 143, 168, 107 }}
    hills = {{ 168, 150, 107 }}
    mountains = {{ 158, 142, 130 }}
    desert = {{ 212, 184, 120 }}
    forest = {{ 90, 122, 74 }}
    jungle = {{ 45, 90, 45 }}
    marsh = {{ 122, 106, 74 }}
    urban = {{ 106, 106, 106 }}
}}
""")
    print(f"Saved {config_path}")
    
    print("\n" + "=" * 60)
    print("HOI4-Style Map Generation Complete!")
    print(f"Output: {OUTPUT_DIR}")
    print(f"Provinces: {len(provinces)}")
    print(f"States: {len(states)}")
    print(f"Strategic Regions: {len(strategic_regions)}")
    print("=" * 60)

if __name__ == "__main__":
    main()
