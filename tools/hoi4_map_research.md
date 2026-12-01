# HOI4 Map System - Technical Research & Implementation Plan

## HOI4 Map Architecture (Based on Modding Docs & Community Research)

### Core Data Files (in map/ directory)
1. **definition.csv** - Province ID → RGB color mapping (16,000+ provinces)
2. **provinces.bmp** - Bitmap where each pixel = province, colored by definition.csv
3. **terrain.bmp** - Terrain type per province (color-coded)
4. **heightmap.bmp** / **heightmap.png** - Elevation data for 3D terrain
5. **normals.bmp** - Normal map for lighting
6. **trees.bmp** - Forest density
7. **rivers.bmp** / **lakes.bmp** - Water features
8. **continent.bmp** - Continent assignment
9. **climate.bmp** - Climate zones
10. **weather.bmp** - Weather zones
11. **strategic_regions/** - Strategic region definitions
12. **states/** - State definitions (groups of provinces)
13. **adjacencies.csv** - Province neighbors (land/sea)
14. **default.map** - Map configuration
15. **map_data/** - Additional data

### Visual Pipeline (HOI4)
```
Base Terrain (heightmap + colormap)
    ↓
Paper Texture Overlay (multiply blend)
    ↓
Province Borders (from provinces.bmp edge detection)
    ↓
Country Borders (thicker, from state/owner data)
    ↓
State Borders
    ↓
Rivers/Lakes
    ↓
City/Icons/Unit Markers
    ↓
Map Modes (political, terrain, supply, etc. - color overlays)
    ↓
Weather/Seasonal Effects
    ↓
UI Overlay (tooltips, selection highlights)
```

### Key Technical Details

**Projection**: Equirectangular (Plate Carrée) - 5632x2048 or 8192x4096
**Province Count**: ~16,290 (vanilla) / ~50,000+ (NCNS mod)
**Color ID System**: Each province = unique RGB color in definition.csv
**Terrain Types**: 0=ocean, 1=plains, 2=hills, 3=mountains, 4=desert, 5=forest, 6=jungle, 7=marsh, 8=urban, etc.
**Map Modes**: Political, Terrain, Supply, Resources, Construction, Diplomacy, etc.

### HoI4 Shader Pipeline (Simplified)
- Vertex: Pass UV coordinates
- Fragment: 
  1. Sample heightmap → compute normal → lighting
  2. Sample terrain colormap → base color
  3. Apply paper texture (multiply)
  4. Detect province edges (Sobel on ID map) → borders
  5. Apply map mode overlay
  6. Fog of war / seasonal effects

## Implementation Plan for Rogue World

### Phase 1: Core Data Structure
- ProvinceDefinition: id, color, name, terrain, continent, climate, state, neighbors
- ProvinceBitmap: 5632x2048 Image with province colors
- TerrainBitmap: Same size, terrain type per pixel
- Heightmap: Same size, elevation 0-255 or 0-65535
- Adjacency Graph: Dictionary<provinceId, List<neighborId>>

### Phase 2: Rendering System (MapViewHOI4)
- Single large Sprite2D with provinces texture
- Shader for: terrain lighting, paper overlay, borders, map modes
- Camera2D with smooth pan/zoom, horizontal wrap
- CanvasLayer for UI overlays

### Phase 3: Interaction
- Pixel-perfect province selection via ID map (GPU or CPU)
- Hover highlighting (shader or overlay)
- Country/State/Strategic region selection
- Unit/Army rendering on map

### Phase 4: Map Modes
- Political (country colors)
- Terrain (terrain types)
- Supply (supply flow)
- Resources (resource icons)
- Diplomatic (relations)
- Weather/Climate

### Phase 5: Visual Polish (HoI4 Style)
- Aged paper texture (procedural or asset)
- Shaded relief (hillshade + hypsometric tint)
- Coastline glow
- River rendering
- City markers (capital, major, minor, port)
- Sea zone labels
- Grid/graticule
- Fog of war
- Day/night terminator

## Data Sources Available
- Natural Earth: Admin-0 (countries), Admin-1 (states/provinces), Populated Places, Rivers, Coastline, Bathymetry
- Already downloaded: NE1_HR_LC_SR_W_DR.tif, NE2_HR_LC_SR_W_DR.tif, SR_HR.tif (shaded relief), coastline, rivers, cities
- Need to generate: Province bitmap (from admin-1 + subdivisions), definition.csv, terrain map

## Technical Approach for Rogue World
Since we don't have HoI4's exact province data, we'll:
1. Use Natural Earth Admin-1 (4,596 regions) as base "provinces"
2. Subdivide large regions to get ~10,000-15,000 provinces
3. Generate definition.csv with unique colors
4. Generate terrain.bmp from elevation/landcover data
5. Generate heightmap from SR_HR.tif
6. Build adjacency from polygon neighbors
7. Create states from country+region groupings
8. Build strategic regions from geographic groupings

This gives us a fully functional HoI4-style map system with our own data.
