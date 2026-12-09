extends Node3D
## RogueWorld - GERCEK DUNYA haritasi (Godot 4.x)
## NASA uydu goruntusu + gercek yukseklik/batimetri + Natural Earth eyalet/ulke sinirlari.
## Once tools/prepare_world_data.py calistirilmali (README_TR.md).
##
## Sinyaller : map_ready, province_hovered(id), province_selected(id), province_owner_changed(id, country_id)
## API       : get_province(id), get_country(id), set_province_owner(id, country_id), province_at_world(pos),
##             province_world_position(id), lonlat_to_world(lon, lat), focus_province(id), select_province(id),
##             set_map_mode(1..4), set_sun(azimuth_deg, elevation_deg)

signal map_ready
signal province_hovered(province_id: int)
signal province_selected(province_id: int)
signal province_owner_changed(province_id: int, country_id: int)

@export_group("Veri")
@export var data_dir: String = ""                       # bos = <bu klasor>/data
@export_group("Dunya")
@export var units_per_degree: float = 0.6               # 360 derece = 216 birim
@export var elevation_exaggeration: float = 14.0        # dag yuksekligi abartisi
@export var mesh_columns: int = 768                     # zayif ekran karti: 512, orta: 768, guclu: 1024
@export_group("Gorunum")
@export_range(0.0, 360.0, 1.0) var sun_azimuth_deg: float = 315.0
@export_range(10.0, 80.0, 1.0) var sun_elevation_deg: float = 42.0
@export var clouds_enabled: bool = true
@export_range(0.0, 1.0, 0.01) var cloud_coverage: float = 0.38
@export_range(0.0, 1.0, 0.01) var cloud_shadow_strength: float = 0.3
@export_range(0.5, 4.0, 0.05) var relief_boost: float = 1.4
@export_range(0.5, 2.0, 0.01) var saturation: float = 1.12
@export_range(0.0, 3.0, 0.1) var wave_strength: float = 1.0
@export var cloud_height: float = 3.5
@export var show_ui: bool = true
@export var start_lon: float = 32.0
@export var start_lat: float = 40.0

var provinces: Array = []
var countries: Array = []
var world_size: Vector2 = Vector2(216.0, 85.2)
var units_per_meter: float = 0.000075
var hovered_id: int = 0
var selected_id: int = 0
var ready_ok: bool = false

var _base_dir: String = ""
var _data
var _cam
var _light: DirectionalLight3D
var _mat: ShaderMaterial
var _cloud_mat: ShaderMaterial
var _border_mat: ShaderMaterial
var _terrain: MeshInstance3D
var _clouds: MeshInstance3D
var _borders: MeshInstance3D
var _owner_img: Image
var _owner_tex: ImageTexture
var _prov_pos := PackedVector3Array()

var _ui: CanvasLayer
var _loading_rect: ColorRect
var _loading_label: Label
var _hud_root: Control
var _info_label: Label
var _hover_label: Label
var _labels_root: Node3D
var _clabels: Array = []        # [Label3D, vis_max_dist, low_dist]
var _plabels: Array = []        # Label3D havuzu
var _plabel_timer: float = 0.0

var _mode: int = 1
var _borders_on: bool = true
var _show_labels: bool = true


func _ready() -> void:
	print("[WorldMap] _ready() started")
	_base_dir = get_script().resource_path.get_base_dir()
	if data_dir == "":
		data_dir = _base_dir + "/data"
	print("[WorldMap] data_dir: ", data_dir)
	var vp := get_viewport()
	vp.msaa_3d = Viewport.MSAA_4X
	if "anisotropic_filtering_level" in vp:
		vp.set("anisotropic_filtering_level", 4)
	_setup_environment()
	_setup_light()
	_setup_camera()
	_setup_ui()
	print("[WorldMap] calling _load_and_build...")
	await _load_and_build()
	print("[WorldMap] _load_and_build completed, ready_ok: ", ready_ok)


# ================================================================== KURULUM
func _setup_environment() -> void:
	var we := WorldEnvironment.new()
	var env := Environment.new()
	var sky := Sky.new()
	var sm := ProceduralSkyMaterial.new()
	sm.sky_top_color = Color(0.10, 0.20, 0.42)
	sm.sky_horizon_color = Color(0.58, 0.68, 0.80)
	sm.ground_horizon_color = Color(0.58, 0.68, 0.80)
	sm.ground_bottom_color = Color(0.05, 0.07, 0.10)
	sky.sky_material = sm
	env.background_mode = Environment.BG_SKY
	env.sky = sky
	env.ambient_light_source = Environment.AMBIENT_SOURCE_SKY
	env.reflected_light_source = Environment.REFLECTION_SOURCE_SKY
	env.ambient_light_energy = 0.6
	env.tonemap_mode = Environment.TONE_MAPPER_ACES
	env.tonemap_exposure = 1.0
	env.glow_enabled = true
	env.set("glow_intensity", 0.5)
	env.set("glow_bloom", 0.03)
	env.set("ssao_enabled", true)
	env.set("ssao_radius", 1.2)
	env.set("ssao_intensity", 1.4)
	env.set("adjustment_enabled", true)
	env.set("adjustment_saturation", 1.08)
	env.set("adjustment_contrast", 1.05)
	env.fog_enabled = true
	env.fog_light_color = Color(0.58, 0.68, 0.80)
	env.fog_density = 0.0009
	env.set("fog_aerial_perspective", 0.25)
	we.environment = env
	add_child(we)


func _setup_light() -> void:
	_light = DirectionalLight3D.new()
	_light.light_energy = 2.4
	_light.light_color = Color(1.0, 0.96, 0.88)
	_light.shadow_enabled = true
	_light.directional_shadow_mode = DirectionalLight3D.SHADOW_PARALLEL_4_SPLITS
	_light.directional_shadow_max_distance = 220.0
	_light.directional_shadow_blend_splits = true
	_light.shadow_normal_bias = 1.2
	_light.shadow_bias = 0.05
	add_child(_light)
	_apply_sun()


func sun_toward_vector() -> Vector3:
	var az := deg_to_rad(sun_azimuth_deg)
	var el := deg_to_rad(sun_elevation_deg)
	return Vector3(sin(az) * cos(el), sin(el), -cos(az) * cos(el)).normalized()


func _apply_sun() -> void:
	var toward := sun_toward_vector()
	_light.transform = Transform3D(Basis.looking_at(-toward, Vector3.UP), Vector3.ZERO)
	if _mat != null:
		_mat.set_shader_parameter("sun_toward", toward)
	if _cloud_mat != null:
		_cloud_mat.set_shader_parameter("sun_toward", toward)


func set_sun(azimuth_deg: float, elevation_deg: float) -> void:
	sun_azimuth_deg = azimuth_deg
	sun_elevation_deg = elevation_deg
	_apply_sun()


func _setup_camera() -> void:
	var cam_script = load(_base_dir + "/strategy_camera.gd")
	_cam = cam_script.new()
	_cam.name = "StrategyCamera"
	add_child(_cam)


func _setup_ui() -> void:
	_ui = CanvasLayer.new()
	add_child(_ui)

	_hud_root = Control.new()
	_hud_root.set_anchors_preset(Control.PRESET_FULL_RECT)
	_hud_root.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_hud_root.visible = false
	_ui.add_child(_hud_root)

	var panel := PanelContainer.new()
	panel.position = Vector2(16.0, 16.0)
	panel.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var sb := StyleBoxFlat.new()
	sb.bg_color = Color(0.04, 0.06, 0.09, 0.82)
	sb.set_corner_radius_all(6)
	sb.set_content_margin_all(12.0)
	sb.border_color = Color(0.85, 0.7, 0.35, 0.5)
	sb.set_border_width_all(1)
	panel.add_theme_stylebox_override("panel", sb)
	_info_label = Label.new()
	_info_label.custom_minimum_size = Vector2(260.0, 0.0)
	_info_label.mouse_filter = Control.MOUSE_FILTER_IGNORE
	panel.add_child(_info_label)
	_hud_root.add_child(panel)

	_hover_label = Label.new()
	_hover_label.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_hover_label.add_theme_color_override("font_outline_color", Color(0, 0, 0, 0.9))
	_hover_label.add_theme_constant_override("outline_size", 6)
	_hud_root.add_child(_hover_label)

	var hint := Label.new()
	hint.text = "WASD/Oklar: kaydır  |  Q/E: yakınlaş/uzaklaş  |  Tekerlek: yakınlaş  |  Orta/Sağ tuş sürükle: kaydır  |  1 Gerçekçi  2 Siyasi  3 Eyalet  4 Temiz  |  B: sınırlar  C: bulut  L: yazılar  F: odaklan  Esc: seçimi kaldır"
	hint.anchor_top = 1.0
	hint.anchor_bottom = 1.0
	hint.offset_left = 16.0
	hint.offset_top = -34.0
	hint.offset_bottom = -10.0
	hint.mouse_filter = Control.MOUSE_FILTER_IGNORE
	hint.add_theme_color_override("font_outline_color", Color(0, 0, 0, 0.9))
	hint.add_theme_constant_override("outline_size", 5)
	_hud_root.add_child(hint)

	_loading_rect = ColorRect.new()
	_loading_rect.color = Color(0.02, 0.03, 0.05, 1.0)
	_loading_rect.set_anchors_preset(Control.PRESET_FULL_RECT)
	_loading_rect.mouse_filter = Control.MOUSE_FILTER_IGNORE  # Prevent blocking clicks even when visible
	_ui.add_child(_loading_rect)
	_loading_label = Label.new()
	_loading_label.set_anchors_preset(Control.PRESET_FULL_RECT)
	_loading_label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	_loading_label.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	_loading_label.text = "Dünya yükleniyor..."
	_loading_rect.add_child(_loading_label)


func _progress(text: String, frac: float) -> void:
	if _loading_label != null and is_instance_valid(_loading_label):
		_loading_label.text = "%s  %%%d" % [text, int(frac * 100.0)]


# ================================================================== YUKLEME / URETIM
func _load_and_build() -> void:
	var data_script = load(_base_dir + "/world_data.gd")
	_data = data_script.new()
	var ok: bool = await _data.load_all(data_dir, self, Callable(self, "_progress"))
	if not ok:
		_loading_label.text = _data.error_text
		push_error(_data.error_text)
		return

	provinces = _data.provinces
	countries = _data.countries
	var span: float = _data.lat_top - _data.lat_bottom
	world_size = Vector2(360.0, span) * units_per_degree
	units_per_meter = elevation_exaggeration * units_per_degree / 111320.0

	# Mesh is 1x wide, 3x taller (extends further toward poles for more visible area)
	# The extra mesh area beyond valid texture will clamp to edge pixels
	var mesh_w := world_size.x
	var mesh_h := world_size.y * 3.0
	# Camera bounds = mesh bounds
	_cam.bounds = Vector2(mesh_w * 0.5, mesh_h * 0.5)
	_cam.max_distance = mesh_w * 0.45  # Allow zooming out further to see more
	# Initial distance must be within [min_distance, max_distance] range
	var max_dist: float = _cam.max_distance
	var initial_distance: float = min(max_dist * 0.9, 90.0)
	var start := lonlat_to_world_flat(start_lon, start_lat)
	_cam.target_pos = start
	_cam.position = start
	_cam.distance = initial_distance
	_cam.target_distance = initial_distance

	_create_owner_texture()
	_build_terrain()
	_build_borders()
	_build_clouds()
	_apply_sun()
	_apply_mode()

	await _build_province_positions()
	_labels_root = Node3D.new()
	_labels_root.name = "Labels"
	add_child(_labels_root)
	_build_country_labels()
	_build_province_label_pool()

	ready_ok = true
	_hud_root.visible = show_ui
	_info_label.text = "Bir eyalete tıkla"
	var tw := create_tween()
	tw.tween_property(_loading_rect, "modulate:a", 0.0, 0.9)
	tw.tween_callback(_loading_rect.hide)
	map_ready.emit()


func _build_terrain() -> void:
	# Mesh 1x wide (world wrapping handled by camera), 3x taller in Z for extended pole visibility
	var mesh_w := world_size.x
	var mesh_h := world_size.y * 3.0
	var mesh := PlaneMesh.new()
	mesh.size = Vector2(mesh_w, mesh_h)
	mesh.subdivide_width = mesh_columns - 1
	var rows := int(round(float(mesh_columns) * mesh_h / mesh_w))
	mesh.subdivide_depth = maxi(rows - 1, 1)
	var max_h_units := maxf(float(_data.meta["elev_max"]), 100.0) * units_per_meter
	mesh.custom_aabb = AABB(Vector3(-mesh_w * 0.5, -1.0, -mesh_h * 0.5),
		Vector3(mesh_w, max_h_units + 3.0, mesh_h))

	_mat = ShaderMaterial.new()
	_mat.shader = load(_base_dir + "/shaders/terrain.gdshader")
	_mat.set_shader_parameter("albedo_tex", _data.albedo_tex)
	_mat.set_shader_parameter("height_tex", _data.height_tex)
	_mat.set_shader_parameter("borders_tex", _data.borders_tex)
	_mat.set_shader_parameter("ids_tex", _data.ids_tex)
	_mat.set_shader_parameter("owner_tex", _owner_tex)
	_mat.set_shader_parameter("world_size", world_size)
	_mat.set_shader_parameter("height_px", Vector2(_data.HW, _data.HH))
	_mat.set_shader_parameter("ids_px", Vector2(_data.W, _data.H))
	_mat.set_shader_parameter("units_per_meter", units_per_meter)
	_mat.set_shader_parameter("lat_top", _data.lat_top)
	_mat.set_shader_parameter("lat_span", _data.lat_top - _data.lat_bottom)
	_mat.set_shader_parameter("relief_boost", relief_boost)
	_mat.set_shader_parameter("saturation", saturation)
	_mat.set_shader_parameter("wave_strength", wave_strength)
	_mat.set_shader_parameter("cloud_coverage", cloud_coverage)
	_mat.set_shader_parameter("cloud_height", cloud_height)
	_mat.set_shader_parameter("cloud_shadow_strength", cloud_shadow_strength if clouds_enabled else 0.0)
	_mat.set_shader_parameter("animate", false)  # TIME animasyonları kapalı
	_mat.set_shader_parameter("hovered_id", -1)
	_mat.set_shader_parameter("selected_id", -1)

	_terrain = MeshInstance3D.new()
	_terrain.name = "Terrain"
	_terrain.mesh = mesh
	_terrain.material_override = _mat
	add_child(_terrain)


func _build_borders() -> void:
	var mesh := PlaneMesh.new()
	mesh.size = Vector2(world_size.x, world_size.y * 3.0)  # Match terrain 3x height
	mesh.subdivide_width = mesh_columns - 1
	var rows := int(round(float(mesh_columns) * mesh.size.y / mesh.size.x))
	mesh.subdivide_depth = maxi(rows - 1, 1)

	_border_mat = ShaderMaterial.new()
	_border_mat.shader = load(_base_dir + "/shaders/border.gdshader")
	_border_mat.set_shader_parameter("ids_tex", _data.ids_tex)
	_border_mat.set_shader_parameter("owner_tex", _owner_tex)
	_border_mat.set_shader_parameter("borders_tex", _data.borders_tex)
	_border_mat.set_shader_parameter("world_size", world_size)
	_border_mat.set_shader_parameter("ids_px", Vector2(_data.W, _data.H))
	_border_mat.set_shader_parameter("border_width", 1.5)
	_border_mat.set_shader_parameter("border_feather", 0.3)
	_border_mat.set_shader_parameter("animate", false)
	_border_mat.set_shader_parameter("hovered_id", -1)
	_border_mat.set_shader_parameter("selected_id", -1)

	# Set border style uniforms (Godot doesn't support default values for uniform arrays)
	_border_mat.set_shader_parameter("style_color", [
		Vector4(0.02, 0.018, 0.016, 1.0),   # 0: solid dark
		Vector4(0.03, 0.025, 0.02, 0.7),    # 1: dashed dark
		Vector4(1.0, 0.85, 0.2, 1.0),       # 2: gold glow
		Vector4(1.0, 0.3, 0.2, 1.0),        # 3: red pulse
		Vector4(1.0, 0.6, 0.1, 1.0),        # 4: orange animated
		Vector4(0.006, 0.005, 0.005, 1.0)   # 5: thick country border
	])
	_border_mat.set_shader_parameter("style_width", [1.0, 1.0, 1.5, 1.2, 1.2, 2.0])
	_border_mat.set_shader_parameter("style_dash_period", [0.0, 40.0, 0.0, 0.0, 30.0, 0.0])
	_border_mat.set_shader_parameter("style_pulse_speed", [0.0, 0.0, 2.0, 3.0, 0.0, 0.0])
	_border_mat.set_shader_parameter("style_glow_intensity", [0.0, 0.0, 1.5, 0.8, 0.5, 0.0])

	_borders = MeshInstance3D.new()
	_borders.name = "Borders"
	_borders.mesh = mesh
	_borders.material_override = _border_mat
	_borders.position = Vector3(0.0, 0.02, 0.0)  # Slightly above terrain to avoid z-fighting
	_borders.layers = 1  # Layer 1 (bit 0)
	add_child(_borders)


func _build_clouds() -> void:
	var mesh := PlaneMesh.new()
	mesh.size = Vector2(world_size.x, world_size.y * 3.0)  # Match terrain 3x height
	# Lower subdivisions for clouds (optimization - clouds don't need high detail)
	mesh.subdivide_width = 64
	mesh.subdivide_depth = 48  # More depth subdivisions for taller mesh
	_cloud_mat = ShaderMaterial.new()
	_cloud_mat.shader = load(_base_dir + "/shaders/clouds.gdshader")
	_cloud_mat.set_shader_parameter("world_size", world_size)
	_cloud_mat.set_shader_parameter("cloud_coverage", cloud_coverage)
	_cloud_mat.set_shader_parameter("animate", false)  # TIME animasyonları kapalı
	_clouds = MeshInstance3D.new()
	_clouds.name = "Clouds"
	_clouds.mesh = mesh
	_clouds.material_override = _cloud_mat
	_clouds.position = Vector3(0.0, cloud_height, 0.0)
	_clouds.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	_clouds.visible = clouds_enabled
	add_child(_clouds)


func _create_owner_texture() -> void:
	_owner_img = Image.create(provinces.size(), 1, false, Image.FORMAT_RGBA8)
	_owner_img.set_pixel(0, 0, Color(0, 0, 0, 0))
	for id in range(1, provinces.size()):
		_write_owner_pixel(id)
	_owner_tex = ImageTexture.create_from_image(_owner_img)


func _write_owner_pixel(pid: int) -> void:
	var o: int = provinces[pid]["owner"]
	if o >= 0 and o < countries.size():
		var c: Color = countries[o]["color"]
		_owner_img.set_pixel(pid, 0, Color(c.r, c.g, c.b, 1.0))
	else:
		_owner_img.set_pixel(pid, 0, Color(0, 0, 0, 0))


func _build_province_positions() -> void:
	_prov_pos.resize(provinces.size())
	for id in range(1, provinces.size()):
		var p: Dictionary = provinces[id]
		_prov_pos[id] = px_to_world(float(p["cx"]), float(p["cy"]))
		if id % 800 == 0:
			await get_tree().process_frame


# ================================================================== YAZILAR
func _make_label(text: String, size_px: int, pixel_size: float) -> Label3D:
	var l := Label3D.new()
	l.text = text
	l.font_size = size_px
	l.pixel_size = pixel_size
	l.outline_size = 14
	l.outline_modulate = Color(0, 0, 0, 0.85)
	l.shaded = false
	l.double_sided = true
	l.no_depth_test = true
	l.rotation_degrees = Vector3(-90.0, 0.0, 0.0)
	l.visible = false
	_labels_root.add_child(l)
	return l


func _build_country_labels() -> void:
	for c in countries:
		var area: float = float(c["area_km2"])
		if area < 2000.0 or c["capital"] <= 0:
			continue
		var lab: Array = c["label"]
		var pos := px_to_world(float(lab[0]), float(lab[1]))
		var s := clampf(sqrt(area) / 1500.0, 0.5, 2.6)
		var l := _make_label(String(c["name"]).to_upper(), 96, 0.020 * s)
		l.position = pos + Vector3(0.0, 0.3, 0.0)
		var vis_max := clampf(sqrt(area) / 6.0, 15.0, 400.0)
		var low := minf(22.0, vis_max * 0.5)
		_clabels.append([l, vis_max, low])


func _build_province_label_pool() -> void:
	for i in 140:
		var l := _make_label("", 64, 0.008)
		l.outline_size = 10
		_plabels.append(l)


func _update_province_labels() -> void:
	var dist: float = _cam.distance
	if not _show_labels or dist > 38.0:
		for l in _plabels:
			l.visible = false
		return
	var cam_camera: Camera3D = _cam.camera
	if not cam_camera:
		return
	var vp_size := get_viewport().get_visible_rect().size
	var focus: Vector3 = _cam.position
	var radius := maxf(10.0, dist * 1.1)
	var min_area := pow(dist / 10.0, 2.0) * 800.0
	var cand: Array = []
	for pid in range(1, provinces.size()):
		var p: Vector3 = _prov_pos[pid]
		if absf(p.x - focus.x) < radius * 1.7 and absf(p.z - focus.z) < radius:
			if float(provinces[pid]["area_km2"]) >= min_area:
				cand.append(pid)
	cand.sort_custom(func(a, b): return provinces[a]["area_km2"] > provinces[b]["area_km2"])
	var pa := 1.0 - smoothstep(26.0, 38.0, dist)
	var ps := clampf(dist * 0.00042, 0.0035, 0.016)
	for i in _plabels.size():
		var l: Label3D = _plabels[i]
		if i < cand.size():
			var pid: int = cand[i]
			l.text = provinces[pid]["name"]
			l.position = _prov_pos[pid] + Vector3(0.0, 0.12, 0.0)
			l.pixel_size = ps
			# Screen bounds check
			var screen_pos := cam_camera.unproject_position(l.position)
			var valid_pos := is_finite(screen_pos.x) and is_finite(screen_pos.y)
			var offscreen := not valid_pos or screen_pos.x < -80.0 or screen_pos.x > vp_size.x + 80.0 or \
				screen_pos.y < -40.0 or screen_pos.y > vp_size.y + 40.0
			if offscreen:
				l.visible = false
			else:
				l.modulate.a = pa
				l.visible = true
		else:
			l.visible = false


# ================================================================== DONGU
func _process(delta: float) -> void:
	if not ready_ok:
		return
	var mp := get_viewport().get_mouse_position()
	# Ensure camera transform is current after potential keyboard input
	if _cam:
		_cam._apply()
	var cam: Camera3D = _cam.camera if _cam else null
	if not cam:
		return
	var hit := _ray_terrain(cam.project_ray_origin(mp), cam.project_ray_normal(mp))
	var pid := 0
	if not hit.is_empty():
		pid = province_at_world(hit["pos"])
	if pid != hovered_id:
		hovered_id = pid
		if _mat:
			_mat.set_shader_parameter("hovered_id", pid if pid > 0 else -1)
		if _border_mat:
			_border_mat.set_shader_parameter("hovered_id", pid if pid > 0 else -1)
		province_hovered.emit(pid)
		if pid > 0:
			var p: Dictionary = provinces[pid]
			var c := get_country(int(p["owner"]))
			_hover_label.text = "%s  ·  %s" % [p["name"], c["name"] if not c.is_empty() else "?"]
		else:
			_hover_label.text = ""
	_hover_label.position = mp + Vector2(18.0, 22.0)

	var dist: float = _cam.distance if _cam else 0.0
	var vp_size := get_viewport().get_visible_rect().size
	var cam_camera: Camera3D = _cam.camera if _cam else null
	if not cam_camera:
		return
	for entry in _clabels:
		var l: Label3D = entry[0]
		var vis_max: float = entry[1]
		var low: float = entry[2]
		var a := 1.0 - smoothstep(vis_max * 0.8, vis_max, dist)
		a *= smoothstep(low * 0.8, low * 1.25, dist)
		# Ekran sınırı kontrolü — sağ/sol kenarda taşan ülke etiketlerini gizle
		var should_show := _show_labels and a > 0.02
		if should_show:
			var screen_pos := cam_camera.unproject_position(l.position)
			# Geçersiz (NaN/Inf) veya kameranın arkasında (z < 0) veya ekran dışı ise gizle
			var valid_pos := is_finite(screen_pos.x) and is_finite(screen_pos.y)
			var offscreen := not valid_pos or screen_pos.x < -80.0 or screen_pos.x > vp_size.x + 80.0 or \
				screen_pos.y < -40.0 or screen_pos.y > vp_size.y + 40.0
			if offscreen:
				should_show = false
			l.visible = should_show
			if should_show:
				l.modulate.a = a
		else:
			l.visible = false
	_plabel_timer -= delta
	if _plabel_timer <= 0.0:
		_plabel_timer = 0.2
		_update_province_labels()


func _unhandled_input(event: InputEvent) -> void:
	if not ready_ok:
		return

	# Handle left mouse click (standard mouse + macOS trackpad click)
	if event is InputEventMouseButton and event.pressed and event.button_index == MOUSE_BUTTON_LEFT:
		select_province(hovered_id)
	# Handle trackpad tap / touch screen tap (macOS trackpad tap-to-click, mobile)
	elif event is InputEventScreenTouch and event.pressed:
		var mp := get_viewport().get_mouse_position()
		var cam: Camera3D = _cam.camera
		if cam:
			var hit := _ray_terrain(cam.project_ray_origin(mp), cam.project_ray_normal(mp))
			var pid := 0
			if not hit.is_empty():
				pid = province_at_world(hit["pos"])
			select_province(pid)
			hovered_id = pid
			if _mat:
				_mat.set_shader_parameter("hovered_id", pid if pid > 0 else -1)
			province_hovered.emit(pid)
	# Handle trackpad force click / secondary click (often generates as mouse button 2 or 3 on macOS)
	# Also handle macOS Force Click (deep click) which can register as MOUSE_BUTTON_LEFT with high pressure
	elif event is InputEventMouseButton and event.pressed:
		if event.button_index == MOUSE_BUTTON_RIGHT or event.button_index == MOUSE_BUTTON_MIDDLE:
			select_province(hovered_id)
		elif event.button_index == MOUSE_BUTTON_LEFT:
			if event.pressure > 0.5 or event.click_count >= 2:
				select_province(hovered_id)
	# Handle touch drag / trackpad drag for hover updates during touch
	elif event is InputEventScreenDrag:
		var mp := get_viewport().get_mouse_position()
		var cam: Camera3D = _cam.camera
		if cam:
			var hit := _ray_terrain(cam.project_ray_origin(mp), cam.project_ray_normal(mp))
			var pid := 0
			if not hit.is_empty():
				pid = province_at_world(hit["pos"])
			if pid != hovered_id:
				hovered_id = pid
				if _mat:
					_mat.set_shader_parameter("hovered_id", pid if pid > 0 else -1)
				province_hovered.emit(pid)
	elif event is InputEventKey and event.pressed and not event.echo:
		match event.keycode:
			KEY_1:
				set_map_mode(1)
			KEY_2:
				set_map_mode(2)
			KEY_3:
				set_map_mode(3)
			KEY_4:
				set_map_mode(4)
			KEY_B:
				_borders_on = not _borders_on
				_apply_mode()
			KEY_C:
				clouds_enabled = not clouds_enabled
				_clouds.visible = clouds_enabled
				_mat.set_shader_parameter("cloud_shadow_strength", cloud_shadow_strength if clouds_enabled else 0.0)
			KEY_L:
				_show_labels = not _show_labels
			KEY_ESCAPE:
				select_province(0)
			KEY_F:
				if selected_id > 0:
					focus_province(selected_id)


func set_map_mode(mode: int) -> void:
	_mode = mode
	_apply_mode()


func set_animate(enabled: bool) -> void:
	_mat.set_shader_parameter("animate", enabled)
	_cloud_mat.set_shader_parameter("animate", enabled)
	if _border_mat:
		_border_mat.set_shader_parameter("animate", enabled)


func _apply_mode() -> void:
	var pol := 0.0
	var prov := 0.0
	var cty := 0.6
	match _mode:
		2:
			pol = 0.55
			prov = 0.30
			cty = 0.95
		3:
			prov = 0.70
			cty = 1.0
		4:
			cty = 0.0
	if not _borders_on:
		prov = 0.0
		cty = 0.0
	_mat.set_shader_parameter("political_strength", pol)
	_mat.set_shader_parameter("prov_border_strength", prov)
	_mat.set_shader_parameter("country_border_strength", cty)
	# Update border shader visibility
	if _border_mat:
		_border_mat.set_shader_parameter("border_width", 0.0 if not _borders_on else 1.5)
	if _borders:
		_borders.visible = _borders_on


# ================================================================== PICKING
func _terrain_y(x: float, z: float) -> float:
	var u := x / world_size.x + 0.5
	var v := z / world_size.y + 0.5
	if u < 0.0 or u >= 1.0 or v < 0.0 or v >= 1.0:
		return 0.0
	return maxf(_data.elevation_at_uv(u, v), 0.0) * units_per_meter


func _ray_terrain(o: Vector3, d: Vector3) -> Dictionary:
	if d.y >= -0.0001:
		return {}
	var top := float(_data.meta["elev_max"]) * units_per_meter + 0.2
	var t := 0.0
	if o.y > top:
		t = (top - o.y) / d.y
	var prev_t := t
	for i in 1500:
		var p := o + d * t
		if p.y <= _terrain_y(p.x, p.z):
			var lo := prev_t
			var hi := t
			for j in 10:
				var mid := (lo + hi) * 0.5
				var pm := o + d * mid
				if pm.y <= _terrain_y(pm.x, pm.z):
					hi = mid
				else:
					lo = mid
			return {"pos": o + d * hi}
		prev_t = t
		t += 0.12
	return {}


# ================================================================== KOORDINATLAR
func px_to_world(px: float, py: float) -> Vector3:
	var x := (px / float(_data.W) - 0.5) * world_size.x
	var z := (py / float(_data.H) - 0.5) * world_size.y
	return Vector3(x, _terrain_y(x, z), z)


func lonlat_to_world_flat(lon: float, lat: float) -> Vector3:
	var u: float = (lon + 180.0) / 360.0
	var lat_top: float = float(_data.lat_top)
	var lat_bottom: float = float(_data.lat_bottom)
	var v_coord: float = (lat_top - lat) / (lat_top - lat_bottom)
	return Vector3((u - 0.5) * world_size.x, 0.0, (v_coord - 0.5) * world_size.y)


func lonlat_to_world(lon: float, lat: float) -> Vector3:
	var p := lonlat_to_world_flat(lon, lat)
	p.y = _terrain_y(p.x, p.z)
	return p


func get_camera() -> Camera3D:
	return _cam.camera if _cam else null


# ================================================================== API
func province_at_world(pos: Vector3) -> int:
	var u := pos.x / world_size.x + 0.5
	var v := pos.z / world_size.y + 0.5
	if u < 0.0 or u >= 1.0 or v < 0.0 or v >= 1.0:
		return 0
	return _data.province_id_at_px(int(u * _data.W), int(v * _data.H))


func province_world_position(pid: int) -> Vector3:
	if pid > 0 and pid < _prov_pos.size():
		return _prov_pos[pid]
	return Vector3.ZERO


func get_province(pid: int) -> Dictionary:
	if pid > 0 and pid < provinces.size():
		return provinces[pid]
	return {}


func get_country(cid: int) -> Dictionary:
	if cid >= 0 and cid < countries.size():
		return countries[cid]
	return {}


func find_province_by_name(pname: String) -> int:
	var q := pname.to_lower()
	for id in range(1, provinces.size()):
		if String(provinces[id]["name"]).to_lower() == q:
			return id
	return 0


func find_country_by_a3(a3: String) -> int:
	for c in countries:
		if c["a3"] == a3:
			return c["id"]
	return -1


func set_province_owner(pid: int, country_id: int) -> void:
	if pid <= 0 or pid >= provinces.size():
		return
	provinces[pid]["owner"] = country_id
	_write_owner_pixel(pid)
	_owner_tex.update(_owner_img)
	province_owner_changed.emit(pid, country_id)
	if pid == selected_id:
		_info_label.text = _province_info(pid)


func set_country_color(country_id: int, color: Color) -> void:
	if country_id < 0 or country_id >= countries.size():
		return
	countries[country_id]["color"] = color
	for id in range(1, provinces.size()):
		if provinces[id]["owner"] == country_id:
			_write_owner_pixel(id)
	_owner_tex.update(_owner_img)


func select_province(pid: int) -> void:
	print("[WorldMap] select_province called with pid: ", pid)
	selected_id = pid
	if _mat:
		_mat.set_shader_parameter("selected_id", pid if pid > 0 else -1)
	if _border_mat:
		_border_mat.set_shader_parameter("selected_id", pid if pid > 0 else -1)
	_info_label.text = _province_info(pid) if pid > 0 else "Bir eyalete tıkla"
	province_selected.emit(pid)


func focus_province(pid: int) -> void:
	if pid > 0 and pid < _prov_pos.size():
		_cam.focus_on(_prov_pos[pid], 22.0)


func _fmt_int(n: int) -> String:
	var s := str(absi(n))
	var out := ""
	var cnt := 0
	for i in range(s.length() - 1, -1, -1):
		out = s[i] + out
		cnt += 1
		if cnt % 3 == 0 and i > 0:
			out = "." + out
	return ("-" if n < 0 else "") + out


func _province_info(pid: int) -> String:
	if pid <= 0 or pid >= provinces.size():
		return ""
	var p: Dictionary = provinces[pid]
	var c := get_country(int(p["owner"]))
	var home := get_country(int(p["country"]))
	var owner_name: String = String(c["name"]) if not c.is_empty() else "Sahipsiz"
	var terr := {"mountain": "Dağlık", "highland": "Yayla", "lowland": "Ova"}
	var line := "%s\nSahip: %s\n" % [p["name"], owner_name]
	if int(p["owner"]) != int(p["country"]) and not home.is_empty():
		line += "Asıl ülke: %s\n" % home["name"]
	line += "Alan: %s km²\nOrtalama yükseklik: %s m\nArazi: %s%s\nKomşu eyalet: %d\nEyalet ID: %d" % [
		_fmt_int(int(float(p["area_km2"]))), _fmt_int(int(float(p["elev_mean"]))),
		terr.get(p["terrain"], "?"), " (kıyı)" if p["coastal"] else "",
		(p["neighbors"] as Array).size(), pid]
	return line
