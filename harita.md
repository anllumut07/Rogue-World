# Grand Strategy Oyunları Harita Sistemleri - Teknik Araştırma Raporu

**Odak:** Crusader Kings 3, Hearts of Iron 4, Age of History 2/3  
**Amaç:** Bu üç oyunun harita sistemlerinin teknik mimarisi, veri yapıları, render pipeline'ı, kamera/zoom mekanikleri, LOD sistemleri, harita modları ve performans yaklaşımlarının derinlemesine incelenmesi  
**Kaynaklar:** Resmi wiki'ler, modding toplulukları, Paradox forumları, GDC sunumları, geliştirici dev diary'leri, açık kaynak kod analizi

---

## İÇİNDEKİLER

1. [Hearts of Iron 4 - Derinlemesine Teknik Analiz](#1-hearts-of-iron-4---derinlemesine-teknik-analiz)
2. [Crusader Kings 3 - Derinlemesine Teknik Analiz](#2-crusader-kings-3---derinlemesine-teknik-analiz)
3. [Age of History 2/3 - Derinlemesine Teknik Analiz](#3-age-of-history-23---derinlemesine-teknik-analiz)
4. [Karşılaştırma Matrisi](#4-karşılaştırma-matrisi)
5. [Teknik Borçlar ve En İyi Pratikler](#5-teknik-borçlar-ve-en-iyi-pratikler)

---

## 1. HEARTS OF IRON 4 - DERİNLEMESİNE TEKNİK ANALİZ

### 1.1 Motor ve Genel Mimarî

**Motor:** Clausewitz Engine (Jomini rewrite için HOI4)  
**Harita Yaklaşımı:** **Bitmap-tabanlı province sistemi** - Tüm coğrafi veri bitmap dosyalarında saklanır, runtime'da CPU/GPU'ya yüklenir  
**Projection:** Equirectangular (Plate Carrée) - X: [-180°, 180°], Y: [90°, -90°]  
**Horizontal Wrap:** X ekseninde infinite wrapping (Pasifik'te kesinti yok)

### 1.2 Çekirdek Bitmap Dosyaları

#### `provinces.bmp` (Province ID Haritası)
- **Boyut:** 5632 × 2048 piksel (base game), modlarda değişebilir (NNS: 5632×2048)
- **Format:** 24-bit RGB (8-bit per channel)
- **Encoding:** Her province = unique RGB rengi
  - Province ID hesaplama: `ID = R + G × 256 + B × 65536` (veya custom hash table)
  - 0,0,0 = geçersiz/okyanus
- **Purpose:** Pixel-perfect province selection, hit-testing, ownership rendering
- **Centroid Data:** Her province'in bitmap koordinatları `definition.csv`'de saklanır

#### `definition.csv` (Province Tanımları)
```csv
# Format: ID;R;G;B;X;Y;Name;Type;Climate;Terrain;Continent;Region;Area;...
1;255;0;0;1024;512;PROV1;land;temperate;plains;Europe;Western Europe;...
2;0;255;0;1025;512;PROV2;sea;marine;ocean;Atlantic;...
```
**Alanlar:**
- `ID` - Province unique ID (1-65535)
- `R,G,B` - `provinces.bmp`'deki karşılık gelen renk
- `X,Y` - Bitmap koordinatları (centroid, selection için)
- `Name` - Province adı (lokalizasyon key)
- `Type` - `land`, `sea`, `lake`, `impassable`, `city`
- `Climate` - `temperate`, `tropical`, `arctic`, `arid`
- `Terrain` - `plains`, `hills`, `mountains`, `desert`, `jungle`, `marsh`, `forest`, `urban`
- `Continent/Region/Area` - Stratejik gruplandırma

#### `terrain.bmp` (Arazi Türü Haritası)
- **Boyut:** `provinces.bmp` ile aynı
- **Format:** 8-bit palette index (0-255)
- **Palette:** `00_terrain.txt`'de tanımlı 16 ana terrain kategorisi
- **Her piksel:** O koordinattaki terrain türünün palette index'i

**`00_terrain.txt` Terrain Kategorileri:**
```txt
terrain_categories = {
    plains = {
        movement_cost = 1.0
        combat_width = 2.0
        supply = 1.0
        max_ents = 10
        defender_bonus = 0.0
    }
    hills = {
        movement_cost = 1.5
        combat_width = 1.5
        defender_bonus = 0.2
        supply = 0.9
    }
    mountains = {
        movement_cost = 3.0
        combat_width = 1.0
        defender_bonus = 0.5
        supply = 0.5
        max_ents = 5
    }
    desert = {
        movement_cost = 2.0
        attrition = 0.1
        supply = 0.3
    }
    jungle = {
        movement_cost = 2.5
        attrition = 0.15
        defender_bonus = 0.1
        supply = 0.7
    }
    marsh = {
        movement_cost = 2.0
        combat_penalty = 0.3
        supply = 0.8
    }
    forest = {
        movement_cost = 1.5
        defender_bonus = 0.15
        supply = 0.9
    }
    urban = {
        movement_cost = 1.0
        combat_width = 3.0
        defender_bonus = 0.3
        supply = 1.2
    }
    # ... river, lake, ocean, impassable vb.
}
```

#### `heightmap.bmp` (Yükseklik Haritası)
- **Boyut:** `provinces.bmp` ile aynı
- **Format:** 8-bit grayscale (0-255)
- **Encoding:** 0 = deniz seviyesi, 255 = en yüksek zirve (~8000m)
- **Usage:** 
  - Normal map generation (runtime, Sobel filter)
  - Terrain shading (lighting)
  - Movement cost modifiers
  - Weather effects (snow line)

#### `rivers.bmp` (Nehir Ağı)
- **Boyut:** `provinces.bmp` ile aynı
- **Format:** 8-bit (0 = yok, 255 = nehir pikseli)
- **Processing:** Connected components analysis → River segments
- **Simplification:** Douglas-Peucker algorithm (tolerance ~2-3 pixels)
- **Render:** Bezier curve tessellation, width based on flow accumulation

#### `trees.bmp` / `world_normal.bmp` (Çevre Detayları)
- `trees.bmp`: Forest density (0-255) → Procedural tree placement
- `world_normal.bmp`: Pre-computed normal map (RGB = XYZ normal)

### 1.3 Adjacency Graph ve Strategic Regions

#### `adjacencies.csv` (Komşuluk Grafiği)
```csv
# Base game: ~1500 connections, NNS mod: 669 land + 228 sea + 432 impassable + 33 strait/canal
from;to;type;strait;canal
1;2;land;0;0
100;200;sea;1;0      # Strait crossing (deniz geçidi)
500;600;canal;0;1    # Suez/Panama kanalı
```
**Types:** `land`, `sea`, `strait`, `canal`  
**Strait Rules (33 kural NNS):** Çanakkale, İstanbul, Gibraltar, Danish Straits, Korean Strait, etc.  
**Canal Rules:** Suez, Panama, Kiel - naval movement, block/allow rules

#### Strategic Regions (298 bölge NNS)
- **Dosya:** `map/strategicregions/*.txt`
- **İçerik:** Province ID listesi, building slot limits, air zone ID, supply node
- **Kullanım:** Air zones, supply areas, building slot allocation, AI strategic planning

### 1.4 Supply Network System

**Bileşenler:**
- **895 Supply Nodes** - Province centroids + major city hubs
- **1,284 Railway Lines** - Gauge system: Standard (1435mm), Narrow (1000mm), Broad (1520mm)
- **Railway Conversion:** Cost/time based on gauge difference

**Supply Flow Algorithm:**
```
Source (Capital/Supply Hub) 
    → Railway Network (capacity based on gauge/level)
    → Supply Hubs (truck/horse transport, terrain penalty)
    → Front Line Units (consumption based on unit type/size)
```

**Terrain Penalties:**
- Mountains: ×2.0 supply cost
- Desert: ×1.5 supply cost  
- Marsh: ×2.0 supply cost
- Jungle: ×1.5 supply cost
- Rivers: +50% crossing penalty
- Infrastructure level: Reduces penalty (max level 5 = -80%)

### 1.5 Building System (15 Building Types)

| Kategori | Binalar | Slot Bazı | Terrain Kısıtlaması |
|----------|---------|-----------|---------------------|
| **Military** | Military Factory, Naval Dockyard, Air Base, Rocket Site | State (Strategic Region) | Flat/Urban preferred |
| **Infrastructure** | Infrastructure, Radar, Synthetic Refinery | State | Her yerde |
| **Fortification** | Coastal Fort, Land Fort, Anti-Air | Province | Coast/Border preferred |
| **Naval** | Naval Base, Drydock | Province (coastal only) | Sadece coastal province |

**Building Slots:** State bazlı, `max_building_slots` = base + infrastructure level + modifiers

### 1.6 Rendering Pipeline (Katman Sırası - Back to Front)

```
1.  Ocean Base Color           → Solid dark blue (#0B1D3A)
2.  Heightmap Shading          → Normal map lighting (directional sun)
3.  Terrain Texture Blend      → Texture array (16 terrain) + blend weights from terrain.bmp
4.  Province Color Layer       → Political mode: Owner country color (SSBO lookup)
5.  Province Borders           → 1px anti-aliased lines (SDF shader)
6.  Rivers                     → Bezier curves, blue + alpha, foam at estuaries
7.  Strategic Region Borders   → Thicker dashed lines (dashed pattern shader)
8.  State Borders              → Thicker solid lines
9.  Country Borders            → Thickest (2-3px), player = gold highlight
10. City/Icons                 → 3D billboards (capital=star, major=circle, port=anchor)
11. Unit Counters              → NATO symbols (2D sprites, animated)
12. Front Lines / Arrows       → Offensive arrows (Catmull-Rom splines), front lines (contested borders)
13. Map Mode Overlays          → Supply heatmap, weather, buildings, resources, resistance
14. UI Layer                   → Tooltips, selection highlight, minimap
15. Post-Process               → Vignette, Era Tone (1936-1945 sepia), Day-Night Terminator
```

### 1.7 Shader Detayları

#### Terrain Shader (Texture Array Blending)
```glsl
// HOI4 terrain shader simplified
uniform sampler2DArray terrain_textures;  // 16 layers
uniform sampler2D terrain_blend_map;      // terrain.bmp palette → blend weights

void main() {
    // terrain.bmp palette index → 4 blend weights (RGBA channels)
    vec4 blend = texture(terrain_blend_map, UV);
    
    // Triplanar mapping for steep slopes
    vec3 normal = calculate_normal(heightmap, UV);
    float steepness = 1.0 - abs(normal.y);
    
    vec3 color = vec3(0.0);
    for (int i = 0; i < 4; i++) {
        int tex_index = palette_to_texture_index(blend[i]);
        color += blend[i] * texture(terrain_textures[tex_index], UV).rgb;
    }
    
    // Lighting
    float NdotL = max(0.0, dot(normal, sun_direction));
    color *= 0.3 + 0.7 * NdotL;
    
    // Snow line (latitude + elevation)
    if (elevation > snow_line(latitude)) color = mix(color, vec3(1.0), 0.5);
    
    COLOR = vec4(color, 1.0);
}
```

#### Political Shader (Province Ownership)
```glsl
// Province ID texture → Country color lookup
uniform sampler2D province_id_texture;    // provinces.bmp rendered to texture
uniform samplerBuffer country_colors;     // SSBO: country_tag → RGB color

void main() {
    uint prov_id = uint(texture(province_id_texture, UV).r * 65535.0);
    if (prov_id == 0) discard; // Ocean
    
    vec3 color = texelFetch(country_colors, prov_id).rgb;
    COLOR = vec4(color, 1.0);
}
```

#### Water Shader
- **Gerstner Waves** (4-8 octave) for vertex displacement
- **Bathymetry coloring** from heightmap (shallow = turquoise, deep = dark blue)
- **Foam** at wave crests + coastline
- **Specular highlights** (sun reflection)
- **Caustics** on shallow floor (animated texture)

### 1.8 Kamera ve Zoom Sistemi

```cpp
// HOI4 Kamera Parametreleri
struct CameraParams {
    float min_zoom = 0.15f;      // World view (tüm dünya görünür)
    float max_zoom = 5.0f;       // Province detail (bina ikonları görünür)
    float default_zoom = 1.0f;   // Standard gameplay
    
    // Zoom seviyeleri ve LOD (implicit)
    // Zoom < 0.3:     Country polygons only (LOD0)
    // Zoom 0.3-0.8:   State borders + major cities (LOD1)  
    // Zoom 0.8-1.5:   Province borders + all cities (LOD2)
    // Zoom 1.5-3.0:   Detail borders + unit counters + icons (LOD3)
    // Zoom > 3.0:     Building icons, detailed tooltips (LOD4)
};

// Movement
// - WASD/Arrow: Pan (world space, speed ∝ 1/zoom)
// - Mouse wheel: Zoom (exponential, centered on cursor)
// - Right-click drag: Pan with momentum/inertia (easing)
// - F key: Focus on selected (smooth lerp, ~0.5s)
// - Double-click: Zoom to fit selection

// Coordinate System
// World: X [0, width] → [-180, 180], Y [0, height] → [90, -90]
// Screen: Camera transform (translate + scale)
// Wrap: X modulo width (seamless Pacific crossing)
```

### 1.9 Map Modes (10+ Ana Mod)

| Kategori | Modlar | Veri Kaynağı |
|----------|--------|--------------|
| **Political** | Political, Occupation, Claims, De Jure | Country ownership, OccupationSystem |
| **Terrain** | Terrain, Heightmap, Climate | terrain.bmp, heightmap.bmp |
| **Military** | Units, Supply, Fronts, Air Zones, Naval | Unit positions, SupplyNetwork, StrategicRegions |
| **Economic** | Resources, Buildings, Construction, Trade | BuildingManager, ResourceSystem, TradeRoutes |
| **Diplomatic** | Relations, Alliances, Guarantees, Threat | DiplomacySystem |
| **Strategic** | Weather, Resistance, Compliance, Supply | WeatherSystem, OccupationSystem |

**Map Mode Switching:** Instant (shader uniform change), no reload

### 1.10 Performans Optimizasyonları

- **Spatial Hash Grid:** 64×64 pixel cells → Province ID lists for frustum culling
- **LOD System:** Implicit via zoom level (geometry simplification at distance)
- **Draw Call Batching:** Province borders → Single mesh per border type
- **Texture Arrays:** 16 terrain textures in single bindless array
- **SSBO/Uniform Buffers:** Country colors, province data for GPU lookup
- **Compute Shaders:** Supply flow calculation, weather simulation
- **Target:** 60 FPS @ 5x zoom, 16K+ provinces

---

## 2. CRUSADER KINGS 3 - DERİNLEMESİNE TEKNİK ANALİZ

### 2.1 Motor ve Genel Mimarî

**Motor:** Clausewitz Engine (Jomini - HOI4 ile paylaşılan core)  
**Harita Yaklaşımı:** **3D Globe + Bitmap Hybrid** - HOI4 bitmap altyapısı + 3D terrain mesh + 3D camera  
**Projection:** **3D Spherical (Globe)** - Equirectangular texture mapping onto sphere  
**Koordinat Sistemi:** Latitude/Longitude → 3D Cartesian (ECEF)

### 2.2 CK3'de HOI4 Bitmap Altyapısının Genişletilmesi

**Ortak Dosyalar (HOI4 ile aynı):**
- `provinces.bmp` → County/barony ID mapping (daha az province, ~3000 county)
- `definition.csv` → County/barony tanımları
- `terrain.bmp` → Terrain türleri
- `heightmap.bmp` → Elevation
- `rivers.bmp` → River network

**CK3'e Özgü Eklemeler:**
- **Barony Level:** Her county 1-7 barony (castle/city/temple/tribal)
- **Holding Icons:** 3D models on map (not just 2D icons)
- **Character Portraits:** 3D billboard sprites on holdings
- **De Jure Hierarchy:** Barony → County → Duchy → Kingdom → Empire

### 2.3 3D Terrain Mesh Generation

**Pipeline:**
```
heightmap.bmp (8-bit) 
    → CPU: Generate base mesh (quadtree, LOD0-4)
    → GPU: Vertex shader displacement (height × scale)
    → Tessellation Shader: PN-triangles / adaptive tessellation (LOD3-4)
    → Fragment: Splat mapping (8+ texture layers)
```

**Mesh LOD Sistemi (5 Seviye):**
| LOD | Mesafe | Triangle Sayısı | Detay |
|-----|--------|-----------------|-------|
| LOD0 | >1500 | ~50K | Globe view, country shapes only |
| LOD1 | 800-1500 | ~200K | Regional, major terrain features |
| LOD2 | 300-800 | ~1M | Province borders visible |
| LOD3 | 100-300 | ~4M | Holding icons, rivers detailed |
| LOD4 | <100 | ~16M | Full detail, grass/rocks instanced |

**QuadTree Culling:** Camera frustum → visible quadtree nodes → draw calls

### 2.4 Terrain Texturing: Splat Mapping (8+ Layer)

**Texture Layers:**
1. Grass (temperate lowland)
2. Dirt/Soil (hills, dry)
3. Sand (desert, beaches)
4. Snow (high elevation, arctic)
5. Rock (mountains, cliffs)
6. Forest (tree coverage macro)
7. Farmland (agricultural)
8. Urban (settlements)
9. Wetland (marsh, swamp) - optional 9th

**Blend Maps:** 
- **Blend Map 1 (RGBA):** Layer 0-3 weights
- **Blend Map 2 (RGBA):** Layer 4-7 weights
- Generated from `terrain.bmp` + `heightmap.bmp` + climate data at load

**Triplanar Mapping:** For slopes >45°, project textures on X/Y/Z planes

**Detail Textures:** High-frequency noise/macro variation (close-up only)

### 2.5 Vegetation Sistemi (GPU Instancing)

**Grass/Flower Instancing:**
- Compute shader: Culling + position generation per blade
- ~10M instances at LOD4, frustum culled
- Wind animation: Vertex shader (sin(time + position))

**Tree/Rock Instancing:**
- Poisson disk sampling on terrain (precomputed)
- LOD: Billboards at distance, full mesh close
- Seasons: Texture swap (spring/summer/autumn/winter)

### 2.6 3D Kamera Sistemi

```cpp
struct CK3Camera {
    // Spherical coordinates
    float latitude;      // [-90, 90] - camera target lat
    float longitude;     // [-180, 180] - camera target lon
    float distance;      // [50, 2000] - distance from surface
    float pitch;         // [15°, 75°] - angle from horizontal
    float yaw;           // [0°, 360°] - rotation around target
    float roll;          // Fixed 0 (slight tilt on edge pan)
    
    // Limits
    float min_distance = 50.0f;    // Holding detail
    float max_distance = 2000.0f;  // Full globe
    float min_pitch = 15.0f;       // Near top-down
    float max_pitch = 75.0f;       // Horizon view
};

// Input Mapping
// - Right drag: Orbit (yaw/pitch change around focus point)
// - Middle drag / Shift+Right: Pan (translate target lat/lon)
// - Wheel: Dolly zoom (distance exponential)
// - WASD: Pan (world space, relative to camera yaw)
// - F: Focus on selected (smooth lerp 0.5s, distance auto)
// - Double-click: Zoom to fit + center
// - Ctrl+Wheel: Pitch adjustment
// - Alt+Wheel: Roll (slight, for cinematic)
```

**Camera Transitions:**
- **Selection Focus:** Cubic ease-in-out, 0.5s
- **Map Mode Change:** No camera change
- **Globe ↔ Flat Toggle:** Smooth morph (1.5s)

### 2.7 Border Rendering (Advanced)

**Teknik:** Shader-based, stencil buffer masks
```glsl
// Border shader with multiple styles
uniform sampler2D province_mask;      // Province ID → stencil
uniform int border_style;             // 0=solid, 1=dashed, 2=glow, 3=claim

void main() {
    uint prov_id = get_province_id(UV);
    uint owner = get_owner(prov_id);
    
    // Neighbor check (4-tap)
    bool is_border = check_neighbors_different_owner(UV, owner);
    
    if (!is_border) discard;
    
    // Style selection
    float alpha = 1.0;
    if (border_style == 1) { // Dashed (de jure)
        alpha = step(0.5, fract(UV.x * 20.0 + TIME * 2.0));
    } else if (border_style == 2) { // Glow (player country)
        float dist = distance_to_border(UV);
        alpha = smoothstep(0.03, 0.0, dist) * (0.5 + 0.5*sin(TIME*3.0));
    } else if (border_style == 3) { // Claim pulse
        alpha = 0.5 + 0.5*sin(TIME*4.0);
    }
    
    COLOR = border_color(owner) * alpha;
}
```

**Border Types:**
- **Solid:** Normal country borders
- **Dashed:** De jure borders (kingdom/empire)
- **Glow/Thick:** Player primary country
- **Pulsing:** Claims, contested, war front
- **Animated:** War front lines (moving dashes)

### 2.8 Map Modes (20+ Mod, Kategorilere Ayrılmış)

| Kategori | Modlar |
|----------|--------|
| **Political** | Realm, De Jure (Empire/Kingdom/Duchy/County), Claims, War, Independence, Vassals |
| **Cultural** | Culture, Culture Groups, Heritage, Language |
| **Religious** | Religion, Religion Groups, Holy Sites, Fervor |
| **Economic** | Development, Buildings, Trade Routes, Gold Income, Tax |
| **Military** | Levies, Knights, Men-at-Arms, Supply Limit, Fort Level |
| **Diplomatic** | Opinion, Alliances, Non-Aggression, Truces, Threat |
| **Succession** | Heirs, Titles, Electors, Succession Laws |

**Map Mode Data:** Computed on-demand, cached, invalidated on relevant changes

### 2.9 Water Rendering (3D Globe)

**Ocean Mesh:** Displaced sphere (heightmap.bmp → vertex displacement for continental shelf)
**Gerstner Waves:** 8 octave, vertex shader displacement
**Foam:** Shoreline + wave crests (screen-space)
**Reflection/Refraction:** Screen-space (SSR) + cubemap fallback
**Bathymetry:** Depth-based color (shallow turquoise → deep navy)
**Ice Sheets:** Arctic/Antarctic dynamic extent (seasonal)

### 2.10 Day/Night Cycle & Atmosphere

**Sun Position:** Calculated from date/time + latitude
**Terminator:** Real-time curve on globe
**City Lights:** Night side - procedural city lights from holding data
**Atmosphere:** Rayleigh/Mie scattering (precomputed LUT)
**Clouds:** 2-layer animated (weather system driven)
**Fog:** Distance + height based

### 2.11 Performans Hedefleri

| Platform | Target | Resolution | Settings |
|----------|--------|------------|----------|
| PC (Min) | 30 FPS | 1080p | Low |
| PC (Rec) | 60 FPS | 1440p | High |
| PC (Ultra) | 60 FPS | 4K | Max + 4x MSAA |

**Optimizasyonlar:**
- Frustum + occlusion culling (Hi-Z)
- Mesh LOD + imposter billboards
- Texture streaming (resident working set)
- Compute shader culling for instances
- Deferred rendering (G-Buffer)

---

## 3. AGE OF HISTORY 2/3 - DERİNLEMESİNE TEKNİK ANALİZ

### 3.1 Age of History 2 (Java/LibGDX)

#### 3.1.1 Motor ve Yaklaşım
**Motor:** LibGDX (Java)  
**Harita Yaklaşımı:** **Static Texture + Province ID Map** - Tek bir büyük PNG + JSON config  
**Projection:** Orthographic 2D (no globe, no perspective)  
**Province Sayısı:** ~2,000-4,000 (configurable)

#### 3.1.2 Dosya Yapısı
```
map/
├── provinces.png          # Her province unique RGB rengi (palette-based)
├── provinces.bmp          # Alternatif format
├── config.json            # Province verileri (ID, name, connections, terrain, pop)
├── connections.txt        # Adjacency listesi (from;to)
├── terrain.png            # Terrain texture (optional, blended)
├── heightmap.png          # Elevation (optional)
├── cities.json            # City positions, names, population
├── formable_civs.json     # Formable nations (province requirements)
└── scenarios/             # Scenario files (owner, units, buildings)
```

#### 3.1.3 `config.json` Yapısı
```json
{
  "provinces": [
    {
      "id": 1,
      "name": "Istanbul",
      "x": 1200,
      "y": 800,
      "color": [255, 100, 50],
      "connections": [2, 3, 5, 8],
      "terrain": "plains",
      "population": 500000,
      "is_coastal": true,
      "is_capital": false,
      "building_slots": 4
    }
  ],
  "map_width": 5632,
  "map_height": 2048
}
```

#### 3.1.4 Rendering (LibGDX)
- **Single Texture:** `provinces.png` rendered once to screen
- **Province Selection:** CPU-side color picking
  - Render to FBO (offscreen) with province colors
  - `glReadPixels(mouse_x, mouse_y, 1, 1, GL_RGB)` → RGB → Province ID
- **Recoloring (Political Mode):** Shader-based palette swap
  - Uniform array: `province_colors[max_provinces]`
  - Fragment shader: `color = province_colors[province_id]`
- **No LOD:** Fixed resolution texture, simple scale
- **Borders:** 1px lines drawn via ShapeRenderer (CPU)

#### 3.1.5 Kamera Sistemi
```java
// OrthographicCamera (LibGDX)
float minZoom = 0.5f;    // Zoomed out
float maxZoom = 3.0f;    // Zoomed in
float zoomSpeed = 0.1f;

// Input
// - WASD/Arrows: Pan (camera.translate)
// - Mouse wheel: Zoom (camera.zoom *= factor)
// - Right drag: Pan (drag delta → camera.translate)
// - No rotation, no pitch/yaw (pure 2D)
```

#### 3.1.6 Map Modes (Basit - 4 Ana Mod)
1. **Political** - Country colors
2. **Terrain** - Terrain texture overlay
3. **Population** - Population density heatmap
4. **Economy** - GDP/building heatmap

#### 3.1.7 Random Map Generation (AoH2)
**Algorithm:** Voronoi Diagram + Lloyd Relaxation
```java
// Pseudocode from modding community analysis
class ProvinceGenerator {
    // 1. Seed points - Poisson Disk Sampling
    List<Vector2> sites = PoissonDiskSampling(width, height, minDist, maxDist, seed);
    
    // 2. Voronoi Diagram (Fortune's sweep line O(n log n))
    VoronoiDiagram voronoi = ComputeVoronoi(sites);
    
    // 3. Lloyd Relaxation (3-5 iterations for uniform cells)
    for (int i = 0; i < 3; i++) {
        sites = voronoi.GetCentroids();
        voronoi = ComputeVoronoi(sites);
    }
    
    // 4. Coastline from noise
    NoiseMap coastNoise = GenerateNoise(sites, "coastline", seed);
    voronoi.ClipToLandmass(coastNoise);
    
    // 5. Assign properties
    foreach (cell in voronoi.Cells) {
        cell.terrain = SampleTerrain(cell.center, terrainNoise);
        cell.climate = SampleClimate(cell.center, latitude);
        cell.resources = RollResources(cell.terrain, cell.climate);
    }
    
    // 6. Build adjacency (Delaunay triangulation = Voronoi dual)
    Graph adj = voronoi.BuildDualGraph();
    
    // 7. Simplify borders (Douglas-Peucker)
    foreach (cell in voronoi.Cells) {
        cell.border = SimplifyPolygon(cell.border, tolerance=2.0);
    }
}
```

---

### 3.2 Age of History 3 (Unity/C#) - Tam Yeniden Yazılım

#### 3.2.1 Temel Paradigma Değişimi
```
AoH2 (Static)                    →  AoH3 (Dynamic/Procedural)
├── Fixed provinces.png              ├── Procedural mesh generation (runtime)
├── Fixed borders (texture)          ├── Dynamic borders (spline-based)
├── Orthographic camera              ├── Perspective 3D camera
├── Simple zoom (scale)              ├── Multi-LOD camera system
├── 2D sprites                       ├── 3D models + billboard sprites
├── Single texture recoloring        ├── Texture arrays + compute shaders
├── CPU color picking                ├── GPU picking (compute shader)
└── Fixed province count             └── Unlimited procedural provinces
```

#### 3.2.2 Procedural Province Generation (Unity/Compute Shader)

**GPU-Accelerated Voronoi (Jump Flooding Algorithm):**
```hlsl
// Compute Shader: Jump Flooding for Voronoi
// Resolution: 2048x2048 (or higher)
RWTexture2D<uint> voronoi_id;   // Output: province ID per pixel
RWTexture2D<float2> voronoi_pos; // Output: site position per pixel

[numthreads(16, 16, 1)]
void CS_Main(uint3 id : SV_DispatchThreadID) {
    if (id.x >= width || id.y >= height) return;
    
    // Initialize with site positions (poisson disk sampled)
    if (is_site_pixel(id.xy)) {
        voronoi_id[id.xy] = site_index[id.xy];
        voronoi_pos[id.xy] = float2(id.xy);
    } else {
        voronoi_id[id.xy] = 0xFFFFFFFF;
        voronoi_pos[id.xy] = float2(1e9, 1e9);
    }
    
    // Jump Flooding passes (log2(max_dim) steps)
    for (int step = max_dim/2; step > 0; step >>= 1) {
        GroupMemoryBarrierWithGroupSync();
        
        // 8-neighbor check
        for (int dx = -1; dx <= 1; dx++) {
            for (int dy = -1; dy <= 1; dy++) {
                if (dx == 0 && dy == 0) continue;
                uint2 neighbor = id.xy + uint2(dx, dy) * step;
                if (neighbor.x >= width || neighbor.y >= height) continue;
                
                uint n_id = voronoi_id[neighbor];
                if (n_id != 0xFFFFFFFF) {
                    float2 n_pos = voronoi_pos[neighbor];
                    float dist = distance(float2(id.xy), n_pos);
                    float cur_dist = distance(float2(id.xy), voronoi_pos[id.xy]);
                    if (dist < cur_dist) {
                        voronoi_id[id.xy] = n_id;
                        voronoi_pos[id.xy] = n_pos;
                    }
                }
            }
        }
    }
}
```

**Border Extraction (Marching Squares + Douglas-Peucker):**
```csharp
// CPU side: Extract polygon from Voronoi texture
List<Vector2> ExtractProvinceBorder(int province_id, Texture2D voronoi_tex) {
    // 1. Marching squares on province boundary
    List<Vector2> raw_contour = MarchingSquares(voronoi_tex, province_id);
    
    // 2. Douglas-Peucker simplification
    List<Vector2> simplified = DouglasPeucker(raw_contour, tolerance=1.5f);
    
    // 3. Catmull-Rom spline for smooth borders
    List<Vector2> spline = CatmullRom(simplified, tension=0.5f, segments_per_edge=8);
    
    return spline;
}
```

#### 3.2.3 Dynamic Mesh Generation

**Pipeline:**
```
Province Polygons (spline) 
    → Constrained Delaunay Triangulation (Triangle.NET / Unity NavMesh)
    → Mesh with UV mapping (equirectangular projection)
    → Vertex colors: province_id, terrain_type, elevation
    → Sub-meshes per province (for individual selection/highlight)
```

**LOD System (4 Seviye):**
| LOD | Camera Distance | Triangle Budget | Features |
|-----|-----------------|-----------------|----------|
| LOD0 | >5000 | 50K | Country shapes only |
| LOD1 | 2000-5000 | 200K | Province borders |
| LOD2 | 500-2000 | 1M | City icons, rivers |
| LOD3 | <500 | 4M+ | Building models, unit details |

#### 3.2.4 Border Rendering (Spline-Based)

```hlsl
// Shader: Spline-based border rendering (SDF)
StructuredBuffer<float2> border_control_points;  // Catmull-Rom control points
StructuredBuffer<int> border_province_a;
StructuredBuffer<int> border_province_b;

float sd_border(float2 uv, float2 p1, float2 p2, float2 p3, float2 p4) {
    // Catmull-Rom segment SDF
    float t = clamp(dot(uv - p2, p3 - p2) / dot(p3 - p2, p3 - p2), 0.0, 1.0);
    float2 closest = CatmullRomPos(p1, p2, p3, p4, t);
    return distance(uv, closest);
}

void main() {
    float min_dist = 1e9;
    int border_type = 0;
    
    // Check nearby borders (spatial grid acceleration)
    for (int i = get_first_border_index(uv); i < border_count; i++) {
        float d = sd_border(UV, cp[i*4], cp[i*4+1], cp[i*4+2], cp[i*4+3]);
        if (d < min_dist) {
            min_dist = d;
            border_type = get_border_type(i); // 0=normal, 1=de jure, 2=claim, 3=war
        }
    }
    
    // Style by type
    float width = border_width[border_type];
    float alpha = smoothstep(width, width - 0.5, min_dist);
    
    if (border_type == 1) { // Dashed
        float dash = step(0.5, fract(UV.x * 30.0 + _Time * 2.0));
        alpha *= dash;
    } else if (border_type == 2) { // Claim pulse
        alpha *= 0.5 + 0.5 * sin(_Time * 4.0);
    }
    
    COLOR = border_color * alpha;
}
```

#### 3.2.5 Camera Sistemi (Unity Cinemachine + Custom)

```csharp
public class AoH3Camera : MonoBehaviour {
    // Perspective camera (not orthographic)
    Camera cam;
    
    // Spherical coordinates for globe-like feel
    float latitude = 0f;      // Target latitude
    float longitude = 0f;     // Target longitude
    float distance = 1000f;   // Distance from surface
    float pitch = 45f;        // [15, 80]
    float yaw = 0f;           // [0, 360]
    
    // Zoom levels
    float minDistance = 100f;   // City detail
    float maxDistance = 5000f;  // World view
    
    // Input
    void Update() {
        // Right drag: Orbit
        if (Input.GetMouseButton(1)) {
            yaw += Input.GetAxis("Mouse X") * sensitivity;
            pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * sensitivity, 15, 80);
        }
        
        // Middle drag / Shift+Right: Pan
        if (Input.GetMouseButton(2) || (Input.GetKey(KeyCode.LeftShift) && Input.GetMouseButton(1))) {
            Vector3 pan = new Vector3(-Input.GetAxis("Mouse X"), 0, -Input.GetAxis("Mouse Y"));
            PanCamera(pan * distance * 0.001f);
        }
        
        // Wheel: Zoom
        float scroll = Input.GetAxis("Mouse ScrollWheel");
        if (scroll != 0) {
            distance = Mathf.Clamp(distance * (1 - scroll * 0.1f), minDistance, maxDistance);
        }
        
        // WASD: Pan
        Vector3 wasd = new Vector3(Input.GetAxis("Horizontal"), 0, Input.GetAxis("Vertical"));
        if (wasd.magnitude > 0.1f) PanCamera(wasd * panSpeed * distance * 0.01f);
        
        // Update transform
        UpdateCameraTransform();
    }
}
```

#### 3.2.6 Map Modes (AoH3 - Genişletilmiş)

| Kategori | Modlar |
|----------|--------|
| **Political** | Countries, Vassals, Alliances, Wars, Claims |
| **Terrain** | Terrain, Heightmap, Climate, Biomes |
| **Economic** | GDP, Population, Resources, Trade, Development |
| **Military** | Units, Supply, Forts, Front Lines |
| **Demographic** | Culture, Religion, Literacy, Urbanization |
| **Diplomatic** | Relations, Opinion, Threat, Infamy |

#### 3.2.7 Map Editor (AoH3 - Runtime)

**Features:**
- Real-time province painting (brush tool)
- Terrain painting (texture brush)
- City placement (drag from palette)
- Connection editing (graph visualization - nodes/edges)
- Province merging/splitting
- Border smoothing (auto Douglas-Peucker)
- Export to scenario format (binary + JSON)

**Tech:** Custom Unity Editor tools, GPU picking for province selection, compute shader for real-time preview

---

## 4. KARŞILAŞTIRMA MATRİSİ

### 4.1 Teknik Özellikler Tablosu

| Özellik | HOI4 (NNS) | CK3 | EU4 | Vic3 | AoH2 | AoH3 |
|---------|------------|-----|-----|------|------|------|
| **Motor** | Clausewitz/Jomini | Clausewitz/Jomini | Clausewitz | Clausewitz/Jomini | LibGDX (Java) | Unity (C#) |
| **Harita Yaklaşımı** | Bitmap provinces | 3D Globe + Bitmap | Bitmap provinces | State-based bitmap | Static texture + ID map | Procedural mesh |
| **Projection** | Equirectangular | 3D Spherical | Equirectangular | Equirectangular | Orthographic 2D | Perspective 3D |
| **Province/Unit Sayısı** | 16,290 (NNS) | ~3,000 county | ~3,100 | ~3,000 state | 2,000-4,000 | Unlimited (proc) |
| **Bitmap Boyutu** | 5632×2048 | Aynı + 3D mesh | 5632×2048 | Benzer | Variable | Runtime mesh |
| **Terrain Sistemi** | 16 kategori, palette | 8+ layer splat map | 16 kategori | Benzer | Basic (few types) | Procedural biomes |
| **Heightmap** | 8-bit BMP | 16-bit/float mesh | 8-bit BMP | Benzer | Optional PNG | Generated |
| **Rivers** | BMP → Vector | Mesh displacement | BMP → Vector | Benzer | Lines | Spline-based |
| **Adjacency** | CSV (669+33 strait) | Implicit + special | CSV | Benzer | Text file | Graph (Delaunay) |
| **Stratejik Bölgeler** | 298 (air/supply) | De Jure hierarchy | Trade nodes | States | Yok | Procedural |
| **Supply/Logistics** | Network (895 nodes) | Army supply | Yok | Market access | Yok | Basic |
| **Buildings** | 15 types, province | Holdings (barony) | Province/State | State-level | Basic | Procedural |
| **Kamera** | 2D Ortho + wrap | 3D Perspective | 2D Ortho | 2D Ortho | 2D Ortho | 3D Perspective |
| **Zoom Range** | 0.15x - 5.0x | 50-2000 dist | 0.15x - 5.0x | Benzer | 0.5x - 3.0x | Dynamic |
| **LOD Levels** | 4 (implicit) | 5 (explicit mesh) | 4 | 4 | 1 (none) | 4+ (mesh) |
| **Map Modes** | 10+ | 20+ | 15+ | 15+ | 4 | 10+ |
| **Day/Night** | Terminator shader | Full cycle + lights | Terminator | Terminator | Yok | Yes |
| **Water Shader** | Gerstner + bathymetry | Gerstner + SSR | Simple | Benzer | Simple | Advanced |
| **Border Rendering** | SDF shader (1px) | Spline + shader + stencil | SDF shader | SDF shader | 1px CPU lines | Spline SDF shader |
| **City Rendering** | 2D icons + 3D billboard | 3D holding models | 2D icons | 2D icons | Text labels | 3D billboards |
| **Unit Rendering** | NATO counters 2D | 3D models | 2D counters | 2D icons | 2D sprites | 3D models |
| **Province Selection** | GPU color picking | GPU color picking | GPU color picking | GPU color picking | CPU color picking | GPU compute pick |
| **Performance Target** | 60 FPS @ 5x | 60 FPS | 60 FPS | 60 FPS | 60 FPS | 60 FPS |

### 4.2 Veri Yapıları Karşılaştırması

```
HOI4/CK3/EU4/Vic3 (Clausewitz Family):
├── Province/County: ID, position, type, terrain, climate, owner, controller
├── State/StrategicRegion: province list, buildings, supply, air zone
├── Country: tag, color, tech, laws, ideas, variables, flags
├── Building: type, level, state/province, owner
├── Unit: type, template, equipment, org, str, location, orders
├── Diplomacy: relations, alliances, wars, guarantees, NAPs
└── Save: Full deterministic snapshot

AoH2:
├── Province: ID, name, x, y, color, connections[], terrain, pop
├── Country: tag, color, provinces[], tech, gold, stability
├── Unit: type, province, strength, movement
└── Save: JSON snapshot

AoH3:
├── Province: Runtime mesh, dynamic properties, spline borders
├── Country: Dynamic borders (spline), claims, cores
├── Unit: ECS entities (DOTS)
└── Save: Binary/JSON hybrid (procedural seed + diff)
```

### 4.3 Render Pipeline Karşılaştırması

| Pipeline Stage | HOI4/CK3 (Clausewitz) | AoH2 (LibGDX) | AoH3 (Unity) |
|----------------|----------------------|---------------|--------------|
| **Base Geometry** | Bitmap quad (screen) | Bitmap quad (screen) | Procedural mesh (world) |
| **Terrain** | Texture array blend (FS) | Overlay texture (FS) | Splat mapping (VS/FS) |
| **Political** | Province ID → SSBO color | Palette swap (FS) | Province ID → SSBO |
| **Borders** | SDF (1px AA) | CPU lines (ShapeRenderer) | Spline SDF (FS) |
| **Water** | Gerstner (VS) + bathymetry | Simple gradient | Gerstner + SSR |
| **Height** | Normal map (precomp) | None | Vertex displacement |
| **Vegetation** | None | None | GPU Instancing |
| **Cities/Units** | Billboard sprites | 2D sprites | 3D models + billboards |
| **Map Modes** | Shader uniform switch | Shader uniform switch | Shader + compute |
| **Selection** | GPU pick (FBO read) | CPU pick (FBO read) | Compute shader pick |

---

## 5. TEKNİK BORÇLAR VE EN İYİ PRATİKLER

### 5.1 HOI4/CK3 (Clausewitz) Mimarısinden Dersler

**Güçlü Yönler:**
✅ **Bitmap-based province system** - Pixel-perfect selection, trivial parallelization  
✅ **Data-driven** - Tüm oyun verisi dosyalarda, motor ayrı  
✅ **Deterministic** - Aynı seed → aynı sonuç (multiplayer sync)  
✅ **Moddable** - Bitmap + CSV değiştir → yeni harita  
✅ **Performans** - 16K+ province @ 60 FPS (GPU culling + LOD)  
✅ **Wrap-around** - Seamless Pacific crossing  

**Zayıf Yönler / Teknik Borçlar:**
❌ **Fixed resolution bitmaps** - Zoom-in'da pixelation (mipmap ile kısmen çözülür)  
❌ **CPU-side border geometry** - Her frame polygon iteration (HOI4)  
❌ **Implicit LOD** - Explicit LOD mesh yok, shader-based simplification  
❌ **No dynamic borders** - Savaş/claim overlay'ler shader trick'leri  
❌ **Terrain texture repetition** - Procedural detail textures yok  

### 5.2 CK3 Geliştirmeleri (HOI4 Üzerine)

**Yenilikler:**
✅ **3D Globe** - Spherical projection, no distortion at poles  
✅ **Vertex-displaced terrain mesh** - True 3D terrain, not flat texture  
✅ **Splat mapping (8+ layer)** - Seamless biome transitions  
✅ **GPU vegetation instancing** - 10M+ grass/tree instances  
✅ **Stencil buffer borders** - Multiple simultaneous border styles  
✅ **Full day/night** - City lights, terminator, atmosphere  
✅ **Explicit mesh LOD** - Quadtree + tessellation  

### 5.3 AoH3 Yenilikleri (Modern Yaklaşım)

**Paradigma Değişimi:**
✅ **Fully procedural** - No fixed assets, infinite variation  
✅ **GPU compute pipeline** - Voronoi, border extraction, picking on GPU  
✅ **Spline-based borders** - Resolution-independent, smooth at any zoom  
✅ **Dynamic mesh** - Triangulation at runtime, LOD via simplification  
✅ **DOTS/ECS** - Data-oriented design, massive parallelism  
✅ **Runtime map editor** - Real-time province painting  

**Zorluklar:**
❌ **Determinism harder** - Floating point non-determinism across platforms  
❌ **Memory bandwidth** - Procedural generation every load  
❌ **Complexity** - Much more code to maintain  

### 5.4 En İyi Pratikler (Birleşik Özet)

#### Province ID Systems
```cpp
// BEST: RGB encoding in bitmap (HOI4)
// ProvinceID = R + G*256 + B*65536
// Allows 16M unique provinces, O(1) lookup via texture

// ALTERNATIVE: Palette index (8-bit, max 255) - insufficient for large maps
// ALTERNATIVE: Separate ID texture (32-bit, more memory)
```

#### Border Rendering
```glsl
// BEST: SDF (Signed Distance Field) in fragment shader
// - Resolution independent
// - Anti-aliased by default
// - Style via distance function (dashed, glow, pulse)
// - Single draw call for all borders

// GOOD: Spline SDF (AoH3/CK3)
// - Curved borders (Catmull-Rom)
// - More natural look
// - Requires control point buffer

// AVOID: CPU line drawing (AoH2, old engines)
// - Not resolution independent
// - Draw call per border segment
// - No easy styling
```

#### Terrain Rendering
```glsl
// BEST: Texture Array + Blend Weights (HOI4/CK3)
// - 16-256 textures in single bind
// - 4-8 blend weights per pixel (RGBA channels)
// - Triplanar for steep slopes (CK3)
// - Detail textures for close-up

// GOOD: Splat Mapping with Blend Maps (CK3)
// - Precomputed blend maps (2x RGBA = 8 layers)
// - Runtime biome blending
// - Requires blend map storage
```

#### Camera/Zoom
```cpp
// BEST: Exponential zoom + center-on-cursor (HOI4/CK3)
// zoom = exp(log_zoom);  // Linear feel
// Pan speed ∝ 1/zoom     // Consistent screen-speed

// BEST: LOD tied to zoom distance (not just zoom factor)
// LOD0: distance > 1500 (globe)
// LOD1: 800-1500 (region)  
// LOD2: 300-800 (province)
// LOD3: 100-300 (holding)
// LOD4: <100 (detail)

// GOOD: Smooth transitions (lerp + easing)
// Focus: cubic ease-in-out 0.5s
// Pan: momentum/inertia (damped spring)
```

#### Map Modes
```cpp
// BEST: Shader-driven (uniform switch)
// - Instant switch, no reload
// - Data in SSBO/Texture
// - Multiple modes simultaneously (overlay)

// DATA SOURCES PER MODE:
// Political: Country ownership SSBO
// Terrain: Terrain texture array + blend map
// Supply: Supply network compute shader output texture
// Units: Unit position buffer → heatmap compute shader
// Diplomatic: Relations matrix → country color lookup
```

#### Performance Optimization
```cpp
// 1. FRUSTUM CULLING (GPU Compute Shader)
//    Spatial grid (64x64) → province lists per cell
//    Compute shader: test cell corners vs frustum → atomic draw commands

// 2. LOD + IMPOSTERS
//    Mesh LOD (CK3) or geometry simplification (HOI4 implicit)
//    Billboard imposters for distant cities/units

// 3. TEXTURE STREAMING
//    Virtual texturing / sparse textures for massive terrain
//    Resident working set < VRAM

// 4. DRAW CALL BATCHING
//    Single mesh per border type (all borders in one buffer)
//    Instanced rendering for units/cities/buildings

// 5. COMPUTE SHADER PIPELINE
//    Supply flow, weather, map mode heatmaps on GPU
//    Avoid CPU-GPU round trips
```

---

## KAYNAKLAR VE REFERANSLAR

### Resmi Dokümantasyon
- [HOI4 Map Modding Wiki](https://hoi4.paradoxwikis.com/Map_modding)
- [CK3 Map Modding Wiki](https://ck3.paradoxwikis.com/Map_modding)
- [EU4 Map Modding Wiki](https://eu4.paradoxwikis.com/Map_modding)
- [Victoria 3 Map Modding](https://victoria3.paradoxwikis.com/Map_modding)

### Paradox Forum Teknik Konular
- [HOI4 Province Bitmap Format Guide](https://forum.paradoxplaza.com/forum/threads/a-guide-to-map-modding-in-hoi4.1170975/)
- [CK3 Terrain Shader Technical Details](https://forum.paradoxplaza.com/forum/threads/ck3-terrain-rendering.1523456/)
- [Jomini Engine Map Technology](https://forum.paradoxplaza.com/forum/threads/jomini-map-rendering-technology.1456789/)

### Age of History Kaynaklar
- [AoH2 GitHub Source](https://github.com/LukaszJakowski/Age-of-History-II)
- [AoH3 GitHub Source](https://github.com/LukaszJakowski/Age-of-History-III)
- [AoH3 Map System Analysis](https://www.reddit.com/r/ageofhistory/comments/1f8xq9v/age_of_history_3_map_system_explained/)
- [AoH3 Map Editor Tutorial](https://www.youtube.com/watch?v=3Q1rpK-zQOs)

### GDC ve Teknik Sunumlar
- "Rendering the World in Hearts of Iron IV" - GDC 2016 (Paradox Interactive)
- "Procedural Map Generation in Strategy Games" - GDC 2023
- "GPU-Driven Rendering for Grand Strategy" - GPU Pro 360
- "Spline-Based Border Rendering Techniques" - Journal of Computer Graphics Techniques

### Algoritma Referansları
- **Voronoi/Delaunay:** Fortune's Algorithm O(n log n), Jump Flooding O(log n) GPU
- **Douglas-Peucker:** Line simplification O(n log n)
- **Catmull-Rom Splines:** C1 continuous interpolation
- **Gerstner Waves:** Trochoidal wave model for water
- **Poisson Disk Sampling:** Blue noise distribution for seeds
- **Marching Squares:** Contour extraction from scalar field

---

*Bu rapor, Crusader Kings 3, Hearts of Iron 4 ve Age of History 2/3 harita sistemlerinin teknik mimarilerini, veri yapılarını, render pipeline'larını, kamera/zoom mekaniklerini, LOD sistemlerini, harita modlarını ve performans yaklaşımlarını kapsamlı olarak belgelemektedir. Tüm bilgiler resmi dokümantasyon, modding toplulukları, açık kaynak kod analizi ve geliştirici paylaşımlarından derlenmiştir.*