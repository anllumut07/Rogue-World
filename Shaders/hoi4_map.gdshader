shader_type canvas_item;
render_mode unshaded;

// ============================================================
// HOI4-Style Map Shader - Simplified Clean Version
// Pipeline: Base Map -> Borders -> Rivers -> Paper -> Highlights
// ============================================================

// Uniforms
uniform sampler2D texture_base_map : hint_default_white;      // Pre-rendered world map (Natural Earth, etc.)
uniform sampler2D texture_provinces : hint_default_white;     // Province ID map (RGB = province color)
uniform sampler2D texture_rivers : hint_default_white;        // River overlay
uniform sampler2D texture_paper : hint_default_white;         // Paper texture overlay (optional)

uniform float map_width : hint_range(100, 20000) = 5632.0;
uniform float map_height : hint_range(100, 10000) = 2048.0;

// Map mode
uniform int map_mode : hint_enum("Political,Terrain,Base") = 0;

// Visual toggles
uniform bool show_borders = true;
uniform bool show_rivers = true;
uniform bool show_paper = true;
uniform float paper_intensity : hint_range(0.0, 1.0) = 0.15;
uniform float border_width : hint_range(0.5, 3.0) = 1.0;

// Camera/zoom for LOD
uniform float zoom_level : hint_range(0.1, 10.0) = 1.0;

// Selection/hover highlighting
uniform vec4 highlight_color = vec4(1.0, 0.9, 0.2, 1.0);  // Gold
uniform vec2 highlight_uv = vec2(-1.0, -1.0);  // UV of highlighted province (-1 = none)
uniform float highlight_pulse : hint_range(0.0, 1.0) = 0.0;

// Selected country highlight
uniform vec2 selected_uv = vec2(-1.0, -1.0);
uniform float selected_pulse : hint_range(0.0, 1.0) = 0.0;

// ============================================================
// Helper Functions
// ============================================================

// Quantize color for province ID lookup
vec3 quantize_color(vec3 c) {
    return floor(c * 255.0) / 255.0;
}

// Improved edge detection - 4-directional sampling for cleaner borders
float province_border_edge(sampler2D tex, vec2 uv, vec2 texel_size) {
    vec3 center = texture(tex, uv).rgb;
    vec3 left = texture(tex, uv + vec2(-texel_size.x, 0.0)).rgb;
    vec3 right = texture(tex, uv + vec2(texel_size.x, 0.0)).rgb;
    vec3 up = texture(tex, uv + vec2(0.0, -texel_size.y)).rgb;
    vec3 down = texture(tex, uv + vec2(0.0, texel_size.y)).rgb;

    // Check if neighbors have different province IDs
    float h_diff = length(left - right);
    float v_diff = length(up - down);

    return max(h_diff, v_diff);
}

// Coastline detection
float coastline_edge(sampler2D tex, vec2 uv, vec2 texel_size) {
    vec3 center = texture(tex, uv).rgb;
    bool center_is_ocean = (center.r < 0.02 && center.g < 0.02 && center.b < 0.02);

    float ocean_count = 0.0;
    float land_count = 0.0;

    for (int dx = -1; dx <= 1; dx++) {
        for (int dy = -1; dy <= 1; dy++) {
            if (dx == 0 && dy == 0) continue;
            vec2 nuv = uv + vec2(float(dx), float(dy)) * texel_size;
            vec3 nc = texture(tex, nuv).rgb;
            bool neighbor_is_ocean = (nc.r < 0.02 && nc.g < 0.02 && nc.b < 0.02);
            if (neighbor_is_ocean) ocean_count += 1.0;
            else land_count += 1.0;
        }
    }

    if (center_is_ocean && land_count > 0.0) return 1.0;
    if (!center_is_ocean && ocean_count > 0.0) return 1.0;
    return 0.0;
}

// Generate country color from province ID hash (deterministic, HOI4-style muted palette)
vec3 country_color_from_id(vec3 province_id) {
    vec3 qc = quantize_color(province_id);
    uint hash = uint(qc.r * 255.0) * 1000000u + uint(qc.g * 255.0) * 1000u + uint(qc.b * 255.0);
    hash = hash * 1664525u + 1013904223u;
    hash = hash * 1664525u + 1013904223u;
    float r = float((hash >> uint(16)) & 0xFFu) / 255.0;
    float g = float((hash >> uint(8)) & 0xFFu) / 255.0;
    float b = float(hash & 0xFFu) / 255.0;

    // HOI4-style muted palette
    float hue_shift = sin(float(hash) * 0.001) * 0.1;
    r = 0.35 + r * 0.45 + hue_shift * 0.1;
    g = 0.35 + g * 0.45 - hue_shift * 0.05;
    b = 0.35 + b * 0.45 + hue_shift * 0.05;

    // Desaturate slightly
    float gray = dot(vec3(r, g, b), vec3(0.299, 0.587, 0.114));
    vec3 color = mix(vec3(r, g, b), vec3(gray), 0.25);

    return color;
}

// ============================================================
// Fragment Shader
// ============================================================

void fragment() {
    vec2 uv = UV;
    vec2 texel_size = vec2(1.0 / float(map_width), 1.0 / float(map_height));

    // 1. Sample base textures
    vec3 base_map = texture(texture_base_map, uv).rgb;
    vec3 province_id_color = texture(texture_provinces, uv).rgb;
    vec3 rivers = texture(texture_rivers, uv).rgb;
    vec3 paper_tex = texture(texture_paper, uv * 8.0).rgb;  // Finer paper tiling

    // 2. Determine if ocean (province ID is black/near-black)
    bool is_ocean = (province_id_color.r < 0.02 && province_id_color.g < 0.02 && province_id_color.b < 0.02);

    // 3. Base color from pre-rendered map
    vec3 color = base_map;

    // 4. Map mode overlays
    if (map_mode == 0) {  // Political mode - color by country
        if (!is_ocean) {
            vec3 country_color = country_color_from_id(province_id_color);
            // Blend with base map - more base map shows through for natural look
            color = mix(color, country_color, 0.55);
        }
    } else if (map_mode == 1) {  // Terrain mode - show base map as-is (Natural Earth shaded relief)
        // Already showing base map
    } else if (map_mode == 2) {  // Base mode - pure base map, no overlays
        // Pure base map
    }

    // 5. Province borders (improved edge detection)
    if (show_borders && zoom_level > 0.25) {
        float edge = province_border_edge(texture_provinces, uv, texel_size);
        float border_alpha = smoothstep(0.03, 0.12, edge) * border_width;

        if (!is_ocean) {
            // Land borders: dark muted brown
            vec3 border_color = vec3(0.08, 0.06, 0.04);
            color = mix(color, border_color, border_alpha);
        } else {
            // Coastline: subtle dark line
            color = mix(color, vec3(0.05, 0.05, 0.08), border_alpha * 0.4);
        }
    }

    // 6. Coastline glow (inner glow on land near ocean)
    if (show_borders && !is_ocean && zoom_level > 0.15) {
        float coast_edge = coastline_edge(texture_provinces, uv, texel_size);
        if (coast_edge > 0.0) {
            // Subtle warm glow on coast
            float glow = 0.15;
            vec3 glow_color = vec3(1.0, 0.85, 0.6);  // Warm sandy glow
            color = mix(color, glow_color, glow);
        }
    }

    // 7. Rivers overlay
    if (show_rivers && zoom_level > 0.35) {
        float river_alpha = rivers.r * 0.6;
        vec3 river_color = vec3(0.25, 0.45, 0.75);
        color = mix(color, river_color, river_alpha);
    }

    // 8. Apply paper texture overlay (multiply blend) - subtle
    if (show_paper) {
        color = color * mix(vec3(1.0), paper_tex, paper_intensity);
    }

    // 9. Subtle vignette
    float vignette = 1.0 - 0.08 * length(uv - 0.5) * 2.0;
    color *= vignette;

    // 10. Highlight (hover) - province-level pulse
    if (highlight_uv.x >= 0.0) {
        vec2 diff = abs(uv - highlight_uv);
        if (diff.x < texel_size.x * 3.0 && diff.y < texel_size.y * 3.0) {
            float pulse = 0.5 + 0.5 * sin(highlight_pulse * 15.0);
            color = mix(color, highlight_color.rgb, 0.4 * pulse);
        }
    }

    // 11. Selection highlight - stronger, persistent
    if (selected_uv.x >= 0.0) {
        vec2 diff = abs(uv - selected_uv);
        if (diff.x < texel_size.x * 3.0 && diff.y < texel_size.y * 3.0) {
            float pulse = 0.6 + 0.4 * sin(selected_pulse * 8.0);
            vec3 sel_color = vec3(1.0, 0.95, 0.3);  // Bright gold
            color = mix(color, sel_color, 0.6 * pulse);
        }
    }

    COLOR = vec4(color, 1.0);
}

void vertex() {
    // Explicit UV calculation for Sprite2D with full map texture (5632x2048).
    // Each sprite shows the full map texture; VERTEX goes 0..map_width, 0..map_height.
    // UV = VERTEX / texture_size gives 0..1 per sprite.
    UV = VERTEX.xy / vec2(float(map_width), float(map_height));
}