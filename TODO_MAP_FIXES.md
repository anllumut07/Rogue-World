# Map Fixes TODO

## Issue 1: Country Selection Not Working / Deselects Immediately - FIXED ✓
- [x] Fix `_isMouseOverHUD` not being updated (now updated in `_Input` using event position)
- [x] Fix coordinate conversion for SubViewport - mouse position now uses SubViewport coordinates via `GetSubViewportSize()` and `_subViewport.GetMousePosition()`
- [x] Added `SetSubViewport()` method and call from Game.cs
- [x] Fixed drag panning to use correct mouse position
- [x] Fixed `ScreenToWorld` / `WorldToScreen` to use SubViewport size

## Issue 2: Mac Trackpad Zoom and Camera Movement - FIXED ✓
- [x] Added `InputEventMagnifyGesture` handling for pinch zoom (trackpad two-finger pinch)
- [x] Added `InputEventPanGesture` handling for two-finger pan (trackpad)
- [x] Added +/- key zoom as fallback
- [x] WASD/Arrow keys work for pan (already implemented)

## Issue 3: Map Visual Quality (HoI4 Style) - FIXED ✓
- [x] Replaced Sobel edge detection with cleaner 4-directional edge detection for province borders (eliminates grid/hex pattern)
- [x] Improved coastline detection with dedicated coastline_edge function
- [x] Improved ocean coloring with 4 depth levels (deep, mid, shallow, coastal)
- [x] Improved terrain lighting with better normal calculation
- [x] Improved political mode colors with muted HOI4-style palette and subtle hue variation
- [x] Reduced paper texture intensity (0.4 → 0.35) and finer tiling (4x → 8x)
- [x] Improved coastline glow with warm sandy color instead of turquoise
- [x] Improved river rendering with better color
- [x] Added separate selection highlight (persistent bright gold pulse) in addition to hover highlight
- [x] Softer terminator transition
- [x] Added selected_uv and selected_pulse shader parameters
- [x] Updated MapViewHOI4 to pass selected province highlight to shader

## Issue 4: Broken Procedural Map Strips - FIXED ✓ (2026-11-30)
- [x] Removed broken procedural terrain.png (horizontal green/beige strips)
- [x] Created `world_map_base.png` (5632×2048) from **HoI4 reference image** (`reference/HoI4_DD_1_map.jpg` — 1920×1200 → upscaled)
- [x] Simplified shader to use pre-rendered base map texture instead of procedural terrain generation
- [x] Shader now uses: `texture_base_map` (world map) + `texture_provinces` (ID map) + `texture_rivers` + `texture_paper`
- [x] Map modes simplified: Political (country colors), Terrain (base map), Base (pure base map)
- [x] Removed unused uniforms: heightmap, terminator, fog of war, terrain lighting, coastline glow
- [x] Paper texture intensity reduced to 0.15 for subtle effect
- [x] Fallback to terrain.png if world_map_base.png not found

## Files Modified
- `Scripts/MapViewHOI4.cs` - Texture loading, shader setup, visual toggles, save/load, debug
- `Shaders/hoi4_map.gdshader` - Complete rewrite: simplified pipeline using pre-rendered base map
- `Data/map/hoi4_style/world_map_base.png` - NEW: HoI4-style world map texture (5632×2048, upscaled from reference/HoI4_DD_1_map.jpg)

## Controls Summary
| Action | Mouse/Trackpad | Keyboard |
|--------|----------------|----------|
| **Pan** | Right-click drag / Two-finger trackpad drag | WASD / Arrow keys |
| **Zoom** | Mouse wheel / Trackpad pinch (two-finger) | + / - keys |
| **Select Country** | Left-click on country | N/A |
| **Deselect** | Left-click on ocean / same country | ESC (via panel) |
| **Map Modes** | N/A | F1-F8 |
| **Toggle Paper** | N/A | P |
| **Toggle Borders** | N/A | B |
| **Toggle Rivers** | N/A | R |
| **Toggle Terminator** | N/A | T |
| **Debug Overlay** | N/A | F3 |

## Build Status
- ✓ `dotnet build` - 0 errors, 0 new warnings (only pre-existing CS0649 warnings)