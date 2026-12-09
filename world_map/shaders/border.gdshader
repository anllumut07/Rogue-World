shader_type spatial;
render_mode cull_disabled, unshaded;

// ===================== Veri dokuları =====================
uniform sampler2D ids_tex : filter_nearest, repeat_enable;           // RG8 province ID
uniform sampler2D owner_tex : filter_nearest, repeat_disable;        // (N+1)x1 RGBA8 owner color (1D)
uniform sampler2D borders_tex : filter_linear_mipmap, repeat_enable; // R=thin, G=thick, B=land mask

// ===================== Harita ölçeği =====================
uniform vec2 world_size = vec2(216.0, 85.2);
uniform vec2 ids_px = vec2(8192.0, 3232.0);

// ===================== Görünüm parametreleri =====================
uniform float border_width : hint_range(0.5, 5.0) = 1.5;          // Base border width in world units
uniform float border_feather : hint_range(0.0, 1.0) = 0.3;        // Anti-aliasing feather
uniform int hovered_id = -1;
uniform int selected_id = -1;

// ===================== Sınır stilleri =====================
// border_style encoding:
// 0 = solid (normal province border)
// 1 = dashed (de jure / strategic region)
// 2 = glow (player country)
// 3 = pulse (claim / disputed)
// 4 = animated dash (war front)
// 5 = thick solid (country border)

// Style uniforms (packed into vec4 arrays for up to 6 styles)
// NOTE: Godot doesn't support default values for uniform arrays - set from GDScript
uniform vec4 style_color[6];
uniform float style_width[6];
uniform float style_dash_period[6];
uniform float style_pulse_speed[6];
uniform float style_glow_intensity[6];

// ===================== Zaman / Animasyon =====================
uniform bool animate = false;
uniform float time_scale = 1.0;

// ===================== UV helpers =====================
varying vec2 v_uv;

vec2 uv_tex(vec2 uv) {
    return vec2(fract(uv.x), clamp(uv.y, 0.0, 1.0));
}

int pid_at(vec2 uv) {
    vec3 c = textureLod(ids_tex, uv_tex(uv), 0.0).rgb;
    float r_val = c.r * 255.0 + 0.5;
    float g_val = c.g * 255.0 + 0.5;
    return int(r_val) + int(g_val) * 256;
}

vec4 owner_of(int id) {
    return texelFetch(owner_tex, ivec2(id, 0), 0);
}

// ===================== SDF Hesaplama =====================
// 4-tap neighbor check for border detection
float compute_border_sdf(vec2 uv, out int out_style, out vec4 out_color) {
    int pid = pid_at(uv);
    if (pid <= 0) {
        out_style = -1;
        out_color = vec4(0.0);
        return 1000.0; // Far away
    }

    vec4 own = owner_of(pid);
    float min_dist = 1000.0;
    int best_style = 0;
    vec4 best_color = style_color[0];

    // Check 8 neighbors for borders
    vec2 texel = 1.0 / ids_px;
    for (int dx = -1; dx <= 1; dx++) {
        for (int dy = -1; dy <= 1; dy++) {
            if (dx == 0 && dy == 0) continue;

            vec2 nuv = uv + vec2(float(dx), float(dy)) * texel;
            int nid = pid_at(nuv);

            if (nid > 0 && nid != pid) {
                vec4 nown = owner_of(nid);
                float owner_diff = distance(nown.rgb, own.rgb);

                // Determine border style based on ownership difference
                int style = 0; // Default: thin province border

                if (owner_diff > 0.02) {
                    // Different country owners - country border
                    style = 5; // Thick country border
                } else {
                    // Same country, different provinces - province border
                    style = 0;
                }

                // Calculate distance to this border
                // For SDF, we approximate by the distance to neighbor center
                float dist = length(nuv - uv) - 0.5 * texel.x;
                if (dist < min_dist) {
                    min_dist = dist;
                    best_style = style;
                    best_color = style_color[style];
                }
            }
        }
    }

    // Also check for special cases: selected/hovered province highlight
    if (pid == selected_id && selected_id > 0) {
        // Selected province gets gold glow outline
        float sel_dist = min_dist;
        if (sel_dist > 0.0) {
            min_dist = min(min_dist, 0.0);
            best_style = 2;
            best_color = style_color[2];
        }
    }
    if (pid == hovered_id && hovered_id > 0 && pid != selected_id) {
        // Hovered province gets white highlight
        min_dist = min(min_dist, 0.0);
        best_style = 0;
        best_color = vec4(1.0, 1.0, 1.0, 0.5);
    }

    out_style = best_style;
    out_color = best_color;
    return min_dist;
}

// ===================== Styling Functions =====================
float apply_style(float sdf, int style, vec4 color, float width, float feather) {
    if (style < 0) return 0.0;

    float half_width = width * border_width * 0.5;
    float edge = half_width + feather * border_width;

    float base_alpha = smoothstep(half_width, -edge, sdf);

    // Style-specific modifications
    if (style == 1) {
        // Dashed (de jure)
        float dash = step(0.5, fract(v_uv.x * style_dash_period[1] + (animate ? TIME * time_scale * 0.5 : 0.0)));
        base_alpha *= dash;
    } else if (style == 2) {
        // Glow (player country) - pulsing intensity
        float pulse = 0.5 + 0.5 * sin((animate ? TIME * time_scale : 0.0) * style_pulse_speed[2]);
        base_alpha *= (0.5 + 0.5 * pulse) * style_glow_intensity[2];
    } else if (style == 3) {
        // Pulse (claim/disputed)
        float pulse = 0.5 + 0.5 * sin((animate ? TIME * time_scale : 0.0) * style_pulse_speed[3]);
        base_alpha *= pulse;
    } else if (style == 4) {
        // Animated dash (war front)
        float dash = step(0.5, fract(v_uv.x * style_dash_period[4] - (animate ? TIME * time_scale : 0.0) * 2.0));
        base_alpha *= dash;
    } else if (style == 5) {
        // Thick country border - slightly softer edge
        base_alpha = smoothstep(half_width * 1.2, -edge * 1.2, sdf);
    }

    return base_alpha;
}

void vertex() {
    // UV wraps on X (world wraps east-west), clamps on Z (poles)
    vec2 uv = vec2(VERTEX.x / world_size.x + 0.5, VERTEX.z / world_size.y + 0.5);
    v_uv = uv;

    // Flat mesh at y=0 (slightly above terrain to avoid z-fighting)
    VERTEX.y = 0.01;
}

void fragment() {
    vec2 uv = v_uv;

    // Clamp UV Y to valid texture range
    vec2 uv_clamped = uv_tex(uv);

    // Skip ocean areas (check borders_tex B channel for land mask)
    vec4 bd = texture(borders_tex, uv_clamped);
    float land_w = smoothstep(0.35, 0.65, bd.b);

    // Compute border SDF
    int style;
    vec4 color;
    float sdf = compute_border_sdf(uv, style, color);

    // Apply styling
    float alpha = apply_style(sdf, style, color, style_width[style], border_feather);

    // Combine land mask and alpha
    alpha *= land_w;

    if (alpha < 0.01) {
        ALPHA = 0.0;
    } else {
        ALBEDO = color.rgb;
        ALPHA = alpha;
        EMISSION = color.rgb * color.a * (style == 2 ? 0.3 : 0.0); // Glow emission for player
    }
}