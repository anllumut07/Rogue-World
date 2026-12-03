shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;

uniform vec2 world_size = vec2(216.0, 85.2);
uniform float cloud_coverage : hint_range(0.0, 1.0) = 0.38;
uniform vec3 sun_toward = vec3(-0.5, 0.7, -0.5);
uniform float opacity : hint_range(0.0, 1.0) = 0.85;
uniform float fade_near = 8.0;
uniform float fade_far = 34.0;
uniform bool animate = false; // (animate ? TIME : 0.0) tabanlı animasyonları kapat

varying vec2 v_uv;
varying vec3 v_world;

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

// terrain.gdshader icindeki cloud_density ile ayni sekil (golgeler hizali olsun)
float cloud_shape(vec2 uv, float t) {
	vec2 p = uv * world_size * 0.045;
	p += vec2(t * 0.004, t * 0.0015);
	vec2 q = vec2(fbm(p), fbm(p + vec2(5.2, 1.3)));
	return fbm(p * 1.2 + q * 1.6);
}

void vertex() {
	// UV wraps on X (world wraps east-west)
	// Mesh is 1x wide: VERTEX.x ranges from -world_size.x/2 to world_size.x/2
	v_uv = vec2(VERTEX.x / world_size.x + 0.5, VERTEX.z / world_size.y + 0.5);
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float thr = mix(0.78, 0.38, cloud_coverage);
	float d_raw = cloud_shape(v_uv, (animate ? TIME : 0.0));
	float dens = smoothstep(thr, thr + 0.22, d_raw);

	// ince detay (sadece bulut kenarlarini yirtiklastirir)
	vec2 wp = v_uv * world_size;
	float fine = vnoise(wp * 2.2 + vec2((animate ? TIME : 0.0) * 0.02, 0.0));
	dens *= 0.85 + 0.3 * fine;

	// gunes yonune dogru yogunluk farki -> aydinlik / golgeli taraf
	vec2 toward = normalize(sun_toward.xz + vec2(0.0001)) * 0.35;
	float d_sun = smoothstep(thr, thr + 0.22, cloud_shape(v_uv + toward / world_size, (animate ? TIME : 0.0)));
	float lit = clamp(1.0 - (d_sun - dens) * 1.2, 0.0, 1.0);
	vec3 col = mix(vec3(0.58, 0.64, 0.76), vec3(1.05, 1.03, 1.0), lit);

	vec3 cam = INV_VIEW_MATRIX[3].xyz;
	float cam_dist = distance(cam, v_world);
	float fade = smoothstep(fade_near, fade_far, cam_dist);

	ALBEDO = col;
	ALPHA = clamp(dens * opacity * fade, 0.0, 1.0);
}
