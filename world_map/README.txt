ULTIMATE WORLD MAP — GODOT 4.7.2
=================================

CONTENTS
- world_map.svg              Detailed vector map, 8192 x 4096 viewBox
- world_map_4096.png         4096 x 2048 raster fallback / preview
- countries.geojson          Detailed Natural Earth 1:10m country/territory geometries
- world_map_hit_test.gd      Godot 4 hit-testing helper
- map_metadata.json          Projection, bounds, data and integration rules

SOURCE / LICENSE
Natural Earth 1:10m Admin 0 Countries. Public domain.
https://www.naturalearthdata.com/downloads/10m-cultural-vectors/10m-admin-0-countries/
The source archive supplied for this build contained 258 Admin-0 features.

IMPORTANT GEOGRAPHIC SEMANTICS
The 258 features are not 258 universally recognized sovereign states. The dataset includes countries,
dependencies, disputed entities, leases and other Admin-0 features. Standard ISO_A3 is missing for
some features; Natural Earth ADM0_A3 is retained as a stable fallback identifier.
The base map deliberately has no baked country labels. Render localized game labels dynamically.

PROJECTION
WGS84 longitude/latitude, equirectangular (Plate Carrée).
Bounds: longitude -180..180, latitude -90..90.
SVG viewBox: 8192 x 4096 (2:1).
PNG: 4096 x 2048 (2:1).

GODOT INTEGRATION
1. Copy the contents of this folder into res://world_map/.
2. Import world_map.svg as a Godot texture, or use world_map_4096.png as fallback.
3. Add world_map_hit_test.gd to your project (or preload it).
4. Draw the map in a known Rect2 called map_rect.
5. Pass that exact same map_rect to country_at_screen_position(mouse_position, map_rect).
6. Use the returned feature.properties.id / natural_earth_a3 to map to your game's internal country database.
7. For highlighting, use the same GeoJSON geometry and same lon/lat-to-map_rect transform.

FULL-BLEED VIEWPORT VS GEOGRAPHIC SHAPE
A 2:1 world map cannot fill every monitor aspect ratio edge-to-edge while also preserving exact proportions
and showing the entire world. These requirements are mathematically incompatible on non-2:1 screens.
For a true edge-to-edge result with no grey margins and no clipping, stretch the map to the viewport Rect2.
This slightly changes geographic proportions on 16:9 screens. The hit-test helper uses the same normalized
viewport mapping, so click alignment remains correct.
For undistorted geography, keep the map viewport at 2:1 and accept letterboxing or use the remaining area
for UI. Do not independently scale the image and hit geometry.

HIT TESTING LIMITATIONS
The included GDScript uses point-in-polygon testing on detailed GeoJSON rings, including polygon holes.
It is intended for country selection at ordinary map zoom. For very high zoom or performance-sensitive
selection, preprocess the GeoJSON into spatially indexed/tiled polygons or use a native geometry library.
Border pixels can be ambiguous; consider a small selection tolerance / nearest-country fallback.

INTEGRATION WARNING
Do not replace game country IDs blindly. Build an explicit mapping between Natural Earth ADM0_A3 / ISO_A3
and the project's existing country IDs. Preserve the game's own country definitions, political status,
and mechanics. Test Turkey (TUR), USA (USA), Russia (RUS), China (CHN), Brazil (BRA), Australia (AUS),
and several islands / small countries after integration.
