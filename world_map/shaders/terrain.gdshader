shader_type spatial;
render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

// ===================== Veri dokulari =====================
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D height_tex : filter_linear, repeat_enable;             // metre (half float)
uniform sampler2D borders_tex : filter_linear_mipmap, repeat_enable;     // R ince sinir, G kalin sinir, B kara maskesi
uniform sampler2D ids_tex : filter_nearest, repeat_enable;               // RG8 eyalet id
uniform sampler2D owner_tex : filter_nearest, repeat_disable;            // (N+1)x1 RGBA8 sahip rengi (1D, no wrap)

// ===================== Harita olcegi =====================
uniform vec2 world_size = vec2(216.0, 85.2);
uniform vec2 height_px = vec2(4096.0, 1616.0);
uniform vec2 ids_px = vec2(8192.0, 3232.0);
uniform float units_per_meter = 0.000075;
uniform float lat_top = 84.0;
uniform float lat_span = 142.0;

// ===================== Gorunum =====================
uniform float relief_boost : hint_range(0.5, 4.0) = 1.4;
uniform float saturation : hint_range(0.5, 2.0) = 1.12;
uniform float wave_strength : hint_range(0.0, 3.0) = 1.0;
uniform bool animate = false; // (animate ? TIME : 0.0) tabanlı animasyonları kapat

// ===================== Siyasi katman =====================
uniform float political_strength : hint_range(0.0, 1.0) = 0.0;
uniform float prov_border_strength : hint_range(0.0, 1.0) = 0.0;
uniform float country_border_strength : hint_range(0.0, 1.0) = 0.6;
uniform int hovered_id = -1;
uniform int selected_id = -1;

// ===================== Gokyuzu / bulut =====================
uniform vec3 sun_toward = vec3(-0.5, 0.7, -0.5);
uniform float cloud_coverage : hint_range(0.0, 1.0) = 0.38;
uniform float cloud_height = 3.5;
uniform float cloud_shadow_strength : hint_range(0.0, 1.0) = 0.3;

varying vec2 v_uv;           // Raw UV (0..1 on X, extends beyond on Y for 3x mesh)
varying vec2 v_uv_clamped;   // Clamped UV for procedural noise (Y clamped to [0,1], X wrapped)
varying vec3 v_world;

// ===================== Noise =====================
float hash21(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * 0.1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.x + p3.y) * p3.z);
}

float vnoise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = hash21(i);
	float b = hash21(i + vec2(1.0, 0.0));
	float c = hash21(i + vec2(0.0, 1.0));
	float d = hash21(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

float fbm(vec2 p) {
	float s = 0.0;
	float a = 0.5;
	for (int i = 0; i < 4; i++) {
		s += a * vnoise(p);
		p = p * 2.03 + vec2(11.7, 5.3);
		a *= 0.5;
	}
	return s;
}

float ridged(vec2 p) {
	float s = 0.0;
	float a = 0.5;
	for (int i = 0; i < 3; i++) {
		float n = 1.0 - abs(2.0 * vnoise(p) - 1.0);
		s += a * n * n;
		p = p * 2.1 + vec2(3.7, 9.1);
		a *= 0.5;
	}
	return s;
}

float wave_h(vec2 p, float t) {
	float a = fbm(p + vec2(t * 0.10, t * 0.06));
	float b = fbm(p * 2.3 - vec2(t * 0.08, -t * 0.12));
	float c = fbm(p * 0.35 + vec2(t * 0.03, 0.0));
	return a + 0.5 * b + 1.2 * c;
}

// World-wrapped noise coordinate: wraps X, clamps Y
vec2 noise_uv(vec2 uv) {
	return vec2(fract(uv.x), clamp(uv.y, 0.0, 1.0));
}

float cloud_density(vec2 uv, float t) {
	// Use wrapped/clamped UV for noise to avoid pole artifacts and seam discontinuities
	vec2 p = noise_uv(uv) * world_size * 0.045;
	p += vec2(t * 0.004, t * 0.0015);
	vec2 q = vec2(fbm(p), fbm(p + vec2(5.2, 1.3)));
	float d = fbm(p * 1.2 + q * 1.6);
	float thr = mix(0.78, 0.38, cloud_coverage);
	return smoothstep(thr, thr + 0.22, d);
}

// ===================== Harita okuma =====================
vec4 owner_of(int id) {
	return texelFetch(owner_tex, ivec2(id, 0), 0);
}

void vertex() {
	// UV wraps on X (world wraps east-west), clamps on Z (poles)
	// Mesh is 1x wide: VERTEX.x ranges from -world_size.x/2 to world_size.x/2
	// Map to UV X: 0..1 (with fract for wrapping in fragment)
	vec2 uv = vec2(VERTEX.x / world_size.x + 0.5, VERTEX.z / world_size.y + 0.5);
	v_uv = uv;
	// Clamped/wrapped UV for procedural noise - avoids pole stretching and seam discontinuities
	v_uv_clamped = noise_uv(uv);

	// Clamp UV Y for texture sampling to valid data range [0, 1]
	// Texture data only covers lat_top to lat_bottom (UV Y 0 to 1)
	vec2 uv_tex = vec2(uv.x, clamp(uv.y, 0.0, 1.0));
	float h = max(textureLod(height_tex, uv_tex, 0.0).r, 0.0);
	VERTEX.y = h * units_per_meter;
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

// Texture sampling helper - clamps Y to valid texture range [0,1], wraps X
vec2 uv_tex(vec2 uv) {
	return vec2(fract(uv.x), clamp(uv.y, 0.0, 1.0));
}

float height_m(vec2 uv) {
	return textureLod(height_tex, uv_tex(uv), 0.0).r;
}

int pid_at(vec2 uv) {
	vec3 c = textureLod(ids_tex, uv_tex(uv), 0.0).rgb;
	float r_val = c.r * 255.0 + 0.5;
	float g_val = c.g * 255.0 + 0.5;
	return int(r_val) + int(g_val) * 256;
}

vec4 bd_tex(vec2 uv) {
	return texture(borders_tex, uv_tex(uv));
}

vec3 alb_tex(vec2 uv) {
	return texture(albedo_tex, uv_tex(uv)).rgb;
}

void fragment() {
	vec2 uv = v_uv;
	vec2 uv_clamped = v_uv_clamped;  // Use clamped/wrapped UV for procedural calculations
	vec3 cam = INV_VIEW_MATRIX[3].xyz;
	float cam_dist = distance(cam, v_world);

	// Use clamped UV for all texture sampling to avoid pole artifacts
	vec4 bd = bd_tex(uv);
	float land_w = smoothstep(0.35, 0.65, bd.b);

	// ---------- bulut golgesi (calculate early for both land/ocean) ----------
	float shadow_c = 0.0;
	if (cloud_shadow_strength > 0.001 && cam_dist < 150.0) {
		float h = height_m(uv);
		float ground_y = max(h, 0.0) * units_per_meter;
		vec2 off = sun_toward.xz / max(sun_toward.y, 0.2) * (cloud_height - ground_y);
		// Use clamped UV for cloud density to avoid pole artifacts
		shadow_c = cloud_density(uv_clamped + off / world_size, (animate ? TIME : 0.0));
	}

	// Variables for BIRLESTIR (must be declared before if/else)
	vec3 wcol = vec3(0.01, 0.08, 0.15);
	vec3 lcol = vec3(0.0);
	vec3 nl = vec3(0.0, 1.0, 0.0);
	vec3 nw = vec3(0.0, 1.0, 0.0);
	float lrough = 0.9;
	vec3 emis = vec3(0.0);

	bool is_ocean = (land_w < 0.001);

	// Ocean rendering
	if (is_ocean) {
		vec3 alb = alb_tex(uv);
		float h = height_m(uv);
		float depth = max(-h, 0.0);
		vec3 deep_c = vec3(0.004, 0.025, 0.07);
		vec3 mid_c = vec3(0.01, 0.12, 0.20);
		vec3 shallow_c = vec3(0.05, 0.38, 0.42);
		float t_deep = smoothstep(0.0, 3500.0, depth);
		wcol = mix(shallow_c, mid_c, smoothstep(0.0, 400.0, depth));
		wcol = mix(wcol, deep_c, t_deep);
		// Reduced albedo influence (was 0.35) to avoid greenish coastal waters from satellite imagery
		wcol = mix(wcol, alb * 0.9, 0.10 * (1.0 - t_deep));

		// Simple waves at distance - use clamped UV for noise continuity
		float amp = wave_strength * (1.0 - smoothstep(30.0, 90.0, cam_dist));
		vec2 wp2 = uv_clamped * world_size * 1.6;
		float w0 = wave_h(wp2, (animate ? TIME : 0.0));
		float w1 = wave_h(wp2 + vec2(0.04, 0.0), (animate ? TIME : 0.0));
		float w2 = wave_h(wp2 + vec2(0.0, 0.04), (animate ? TIME : 0.0));
		nw = normalize(vec3(-(w1 - w0) / 0.04 * 0.03 * amp, 1.0, -(w2 - w0) / 0.04 * 0.03 * amp));

		// Shore foam (only near camera) - use clamped UV for texture sampling
		float foam = 0.0;
		if (cam_dist < 100.0) {
			float rs = clamp(cam_dist / 30.0, 0.6, 3.0);
			vec2 px1 = 1.0 / ids_px;
			float shore = 0.0;
			for (int i = 0; i < 8; i++) {
				float a = float(i) * 0.785398;
				vec2 dir = vec2(cos(a), sin(a));
				shore += bd_tex(uv + dir * px1 * 4.0 * rs).b;
				shore += bd_tex(uv + dir * px1 * 10.0 * rs).b;
			}
			shore /= 16.0;
			// Use clamped UV for foam noise
			vec2 foam_uv = uv_clamped * world_size * 6.0 + vec2((animate ? TIME : 0.0) * 0.08, 0.0);
			float foam_n = fbm(noise_uv(foam_uv));
			foam = smoothstep(0.10, 0.5, shore) * smoothstep(0.35, 0.75, foam_n + 0.2 * sin((animate ? TIME : 0.0) * 1.1 + uv_clamped.x * world_size.x * 4.0));
			wcol += vec3(0.02, 0.10, 0.09) * smoothstep(0.0, 0.5, shore);
			wcol = mix(wcol, vec3(0.80, 0.90, 0.92), foam * 0.5 * (1.0 - smoothstep(40.0, 100.0, cam_dist)));
		}

		vec3 col = wcol;
		ALBEDO = max(col, vec3(0.0));
		ROUGHNESS = 0.15;
		SPECULAR = 0.15;
		METALLIC = 0.0;
		NORMAL = normalize((VIEW_MATRIX * vec4(nw, 0.0)).xyz);
	} else {
		// ======================= KARA (optimized) =======================
		vec3 alb = alb_tex(uv);
		float h = height_m(uv);
		float lum0 = dot(alb, vec3(0.2126, 0.7152, 0.0722));
		// Use clamped UV for procedural detail to avoid pole stretching
		vec2 wp = uv_clamped * world_size;
		float detail_fade = 1.0 - smoothstep(12.0, 55.0, cam_dist);

		// ---------- relief normali (optimized - fewer samples at distance) ----------
		float st = clamp(cam_dist * 0.05, 1.0, 5.0);
		vec2 hpx = 1.0 / height_px;
		vec2 e = hpx * st;
		float hc = max(h, 0.0);

		// Use fewer height samples at distance (LOD)
		int samples = cam_dist < 50.0 ? 4 : 2;
		float hl = max(height_m(uv - vec2(e.x, 0.0)), 0.0);
		float hr = max(height_m(uv + vec2(e.x, 0.0)), 0.0);
		float hu = max(height_m(uv - vec2(0.0, e.y)), 0.0);
		float hd = max(height_m(uv + vec2(0.0, e.y)), 0.0);

		// At distance, skip diagonal samples
		if (samples == 2) {
			hu = (hl + hr) * 0.5;
			hd = hu;
		}

		vec2 dxz = 2.0 * e * world_size;
		vec3 n_geo = normalize(vec3(
			-(hr - hl) * units_per_meter * relief_boost / dxz.x,
			1.0,
			-(hd - hu) * units_per_meter * relief_boost / dxz.y));
		float slope = 1.0 - n_geo.y;

		// ---------- varsayilanlar ----------
		lcol = alb;
		nl = n_geo;
		lrough = 0.9;
		emis = vec3(0.0);
		wcol = vec3(0.01, 0.08, 0.15);
		nw = vec3(0.0, 1.0, 0.0);

		// ======================= KARA =======================
		lcol = mix(vec3(lum0), alb, saturation);

		float nA = fbm(noise_uv(wp * 0.35));
		float nB = fbm(noise_uv(wp * 3.0 + 7.0));
		lcol *= 0.9 + 0.2 * nA;
		lcol *= 1.0 + (nB - 0.47) * 0.5 * detail_fade;

		float lat = abs(lat_top - uv_clamped.y * lat_span);
		float snow_line = mix(5000.0, 400.0, pow(clamp(lat / 80.0, 0.0, 1.0), 1.3));
		float snowf = smoothstep(snow_line, snow_line + 900.0, h) * (1.0 - smoothstep(0.2, 0.6, slope) * 0.6) * 0.5;
		float rockf = smoothstep(0.12, 0.45, slope) * smoothstep(300.0, 1800.0, h) * 0.45;
		lcol = mix(lcol, vec3(0.30, 0.27, 0.24) * (0.6 + 0.8 * lum0), rockf);
		lcol = mix(lcol, vec3(0.80, 0.83, 0.88), snowf);
		lrough = mix(0.88, 0.5, snowf);
		lrough = mix(lrough, 0.72, rockf);

		// vadi/sirt (curvature) karartmasi
		float lap = (hl + hr + hu + hd) * 0.25 - hc;
		float cav = clamp(lap / 500.0, -0.5, 0.5);
		lcol *= 1.0 - cav * 0.35;

		// yakin plan prosedurel kaya detayi - use clamped UV
		if (detail_fade > 0.01 && h > 5.0) {
			float rug = clamp(smoothstep(100.0, 1500.0, h) * 0.9 + 0.1 + slope, 0.0, 1.5);
			vec2 dp = wp * 9.0;
			float d0 = ridged(noise_uv(dp));
			float d1 = ridged(noise_uv(dp + vec2(0.05, 0.0)));
			float d2 = ridged(noise_uv(dp + vec2(0.0, 0.05)));
			vec2 g = vec2(d1 - d0, d2 - d0) / 0.05;
			float k = 0.08 * rug * detail_fade;
			nl = normalize(vec3(n_geo.x - g.x * k, n_geo.y, n_geo.z - g.y * k));
		}

		// ---------- siyasi katman / sinirlar / secim ----------
		int pid = pid_at(uv);
		vec4 own = owner_of(pid);
		if (pid > 0) {
			vec3 own_lin = pow(own.rgb, vec3(2.2));
			vec3 pol = own_lin * (0.5 + 1.6 * lum0);
			lcol = mix(lcol, pol, political_strength * own.a);
		}

		// sahip siniri (dinamik): komsu eyaletin sahibi farkliysa kalin cizgi
		float owner_edge = 0.0;
		if (pid > 0) {
			vec2 ip3 = 3.0 / ids_px;
			for (int k = 0; k < 4; k++) {
				vec2 dir = vec2(1.0, 0.0);
				if (k == 1) dir = vec2(-1.0, 0.0);
				if (k == 2) dir = vec2(0.0, 1.0);
				if (k == 3) dir = vec2(0.0, -1.0);
				int q = pid_at(uv + dir * ip3);
				if (q > 0 && q != pid) {
					if (distance(owner_of(q).rgb, own.rgb) > 0.02) owner_edge = 1.0;
				}
			}
		}
		float pb = clamp(bd.r * prov_border_strength, 0.0, 1.0);
		float cb = clamp(bd.g * owner_edge * country_border_strength, 0.0, 1.0);
		lcol = mix(lcol, vec3(0.020, 0.018, 0.016), pb * 0.85);
		lcol = mix(lcol, vec3(0.006, 0.005, 0.005), cb);

		if (selected_id > 0 || hovered_id > 0) {
			vec2 ip = 1.0 / ids_px;
			float ow = clamp(cam_dist * 0.10, 1.2, 7.0);
			float cov_s = 0.0;
			float cov_h = 0.0;
			for (int i = -1; i <= 1; i++) {
				for (int j = -1; j <= 1; j++) {
					int q = pid_at(uv + vec2(float(i), float(j)) * ip * ow);
					cov_s += (q == selected_id) ? 1.0 : 0.0;
					cov_h += (q == hovered_id) ? 1.0 : 0.0;
				}
			}
			cov_s /= 9.0;
			cov_h /= 9.0;
			float edge_s = smoothstep(0.0, 0.3, cov_s) * (1.0 - smoothstep(0.7, 1.0, cov_s));
			float edge_h = smoothstep(0.0, 0.3, cov_h) * (1.0 - smoothstep(0.7, 1.0, cov_h));
			if (pid == selected_id) lcol = mix(lcol, vec3(1.0, 0.9, 0.6), 0.10);
			if (pid == hovered_id) lcol = mix(lcol, vec3(1.0), 0.07);
			emis += vec3(1.0, 0.78, 0.30) * edge_s * 2.2 + vec3(1.0, 0.92, 0.75) * edge_h * 0.9;
		}
	}

	// ======================= BIRLESTIR =======================
	// No fade at mesh boundaries - camera is now clamped to valid texture area
	float cshade = 1.0 - shadow_c * cloud_shadow_strength;

	vec3 col = mix(wcol, lcol, land_w);
	vec3 n_world = normalize(mix(nw, nl, land_w));

	// Ocean: reduce specular glare, increase roughness for natural water
	float ocean_specular = 0.15;
	float ocean_roughness = 0.25;
	ALBEDO = max(col, vec3(0.0)) * cshade;
	EMISSION = emis * land_w;
	ROUGHNESS = mix(ocean_roughness, lrough, land_w);
	SPECULAR = mix(ocean_specular, 0.35, land_w);
	METALLIC = 0.0;
	NORMAL = normalize((VIEW_MATRIX * vec4(n_world, 0.0)).xyz);
}