extends Node3D
## Strateji kamerası: WASD/oklar = kaydır, Q/E = zoom in/out (devamlı basılı tut),
## fare tekerleği = yakınlaştır (imlece doğru), Q/E bas = adım adım zoom,
## orta/sağ tuş sürükle = kaydır, SHIFT = hızlı.
## MacBook trackpad: pinch (büyüteç) ile zoom, iki parmak sürükleme ile pan

@export var min_distance: float = 4.0
@export var max_distance: float = 135.0
@export var pan_speed: float = 1.0
@export var smooth: float = 12.0
@export var edge_scroll: bool = false
@export var wrap_world: bool = true  # Dünya sarmalansın (kuzey-güney sınırında dur, doğu-batı sarmalansın)

var bounds: Vector2 = Vector2(100.0, 50.0)
var camera: Camera3D
var distance: float = 100.0
var target_distance: float = 100.0
var target_pos: Vector3 = Vector3.ZERO
var _last_valid_target_pos: Vector3 = Vector3.ZERO


func _ready() -> void:
	camera = Camera3D.new()
	camera.fov = 55.0
	camera.near = 0.1
	camera.far = 1500.0
	add_child(camera)
	camera.make_current()
	_apply()


func _process(delta: float) -> void:
	var dir := Vector2.ZERO
	if Input.is_key_pressed(KEY_A) or Input.is_key_pressed(KEY_LEFT):
		dir.x -= 1.0
	if Input.is_key_pressed(KEY_D) or Input.is_key_pressed(KEY_RIGHT):
		dir.x += 1.0
	if Input.is_key_pressed(KEY_W) or Input.is_key_pressed(KEY_UP):
		dir.y -= 1.0
	if Input.is_key_pressed(KEY_S) or Input.is_key_pressed(KEY_DOWN):
		dir.y += 1.0

	if edge_scroll:
		var vp := get_viewport()
		var mp := vp.get_mouse_position()
		var sz := vp.get_visible_rect().size
		if mp.x >= 0.0 and mp.y >= 0.0 and mp.x <= sz.x and mp.y <= sz.y:
			if mp.x < 6.0:
				dir.x -= 1.0
			elif mp.x > sz.x - 6.0:
				dir.x += 1.0
			if mp.y < 6.0:
				dir.y -= 1.0
			elif mp.y > sz.y - 6.0:
				dir.y += 1.0

	if dir != Vector2.ZERO:
		dir = dir.normalized()
	var speed := distance * 0.85 * pan_speed
	if Input.is_key_pressed(KEY_SHIFT):
		speed *= 2.5
	target_pos.x += dir.x * speed * delta
	target_pos.z += dir.y * speed * delta
	_clamp_target()

	# Keyboard zoom (hold Q/E for continuous zoom)
	if Input.is_key_pressed(KEY_Q):
		_zoom_continuous(0.98, delta)  # Zoom in
	if Input.is_key_pressed(KEY_E):
		_zoom_continuous(1.02, delta)  # Zoom out

	# Smooth lerp with higher smooth factor to eliminate shaking
	var k := 1.0 - exp(-smooth * delta)
	position = position.lerp(target_pos, k)
	distance = lerpf(distance, target_distance, k)
	_apply()


func _unhandled_input(event: InputEvent) -> void:
	# Mouse wheel zoom
	if event is InputEventMouseButton and event.pressed:
		if event.button_index == MOUSE_BUTTON_WHEEL_UP:
			_zoom(0.85, event.position)
		elif event.button_index == MOUSE_BUTTON_WHEEL_DOWN:
			_zoom(1.0 / 0.85, event.position)
	# Keyboard zoom (press Q/E for discrete zoom steps)
	elif event is InputEventKey and event.pressed and not event.echo:
		if event.keycode == KEY_Q:
			_zoom_discrete(0.85)
		elif event.keycode == KEY_E:
			_zoom_discrete(1.0 / 0.85)
	# MacBook trackpad two-finger pan (InputEventPanGesture)
	elif event is InputEventPanGesture:
		# PanGesture has delta (Vector2) for two-finger drag
		# Ignore momentum scrolling (tiny deltas after gesture ends on macOS)
		if event.delta.length() < 0.5:
			return
		var k := distance * 0.0017
		target_pos.x -= event.delta.x * k
		target_pos.z -= event.delta.y * k * 1.3
		_clamp_target()
		position = target_pos
	# Mouse drag pan (middle/right button)
	elif event is InputEventMouseMotion:
		if event.button_mask & (MOUSE_BUTTON_MASK_MIDDLE | MOUSE_BUTTON_MASK_RIGHT):
			var k := distance * 0.0017
			target_pos.x -= event.relative.x * k
			target_pos.z -= event.relative.y * k * 1.3
			_clamp_target()
			position = target_pos


func focus_on(world_pos: Vector3, dist: float = 28.0) -> void:
	target_pos = Vector3(world_pos.x, 0.0, world_pos.z)
	target_distance = clampf(dist, min_distance, max_distance)
	_clamp_target()


func _zoom(factor: float, mouse_pos: Vector2) -> void:
	if factor < 1.0 and camera != null:
		var ro := camera.project_ray_origin(mouse_pos)
		var rd := camera.project_ray_normal(mouse_pos)
		if rd.y < -0.01:
			var t := -ro.y / rd.y
			var hit := ro + rd * t
			target_pos = target_pos.lerp(Vector3(hit.x, 0.0, hit.z), 0.25)
			_clamp_target()
	target_distance = clampf(target_distance * factor, min_distance, max_distance)


func _zoom_discrete(factor: float) -> void:
	"""Discrete zoom step (like mouse wheel) towards screen center."""
	var vp := get_viewport()
	var center_pos := vp.get_visible_rect().size / 2.0
	_zoom(factor, center_pos)


func _zoom_continuous(factor_per_sec: float, delta: float) -> void:
	"""Continuous zoom when holding Q/E key."""
	# Apply zoom factor per second, scaled by delta time
	var factor := pow(factor_per_sec, delta)
	# Zoom towards screen center for continuous zoom
	var vp := get_viewport()
	var center_pos := vp.get_visible_rect().size / 2.0
	_zoom(factor, center_pos)


func _clamp_target() -> void:
	# Z (kuzey-güney) sınırla - zoom seviyesine göre dinamik hesapla
	# Viewport'un harita sınırlarını aşmaması için target_pos.z'yi clamp'le
	# KULLAN: distance (mevcut zoom), target_distance DEĞİL
	# _apply() fonksiyonu distance kullanıyor, bu yüzden clamp de distance kullanmalı
	# Bu, odaklanma (F tuşu) sırasında salınımı önler (commit 0a19341 fix'i)
	var t := clampf((distance - min_distance) / (max_distance - min_distance), 0.0, 1.0)
	var pitch := deg_to_rad(lerpf(28.0, 76.0, pow(t, 0.7)))

	# Dikey FOV yarım açısı (kamera.fov = 55.0)
	var v := tan(deg_to_rad(55.0 / 2.0))

	# Viewport üst/alt kenarlarının target_pos'z'ye göre world Z ofsetleri
	# z_top_offset < 0 (kuzey), z_bottom_offset > 0 (güney)
	# distance kullan çünkü _apply() distance kullanıyor - tutarlılık için (commit 0a19341 fix'i)
	var z_top_offset := distance * v / (v * cos(pitch) - sin(pitch))
	var z_bottom_offset := distance * v / (v * cos(pitch) + sin(pitch))

	# Valid texture covers lat -90 to +90 (full globe). Mesh is 3x taller (extends to poles with fade).
	# bounds.y = mesh_h * 0.5 = world_size.y * 1.5
	# Valid texture half-height = world_size.y / 2 = bounds.y / 3.0
	var valid_bounds_y := bounds.y / 3.0
	var valid_min_z := valid_bounds_y - z_bottom_offset
	var valid_max_z := -valid_bounds_y - z_top_offset

	target_pos.z = clampf(target_pos.z, valid_min_z, valid_max_z)

	if wrap_world:
		# X (doğu-batı) sarmalayın - dünya yuvarlaktır
		var world_w := bounds.x * 2.0
		target_pos.x = fposmod(target_pos.x + bounds.x, world_w) - bounds.x
	else:
		target_pos.x = clampf(target_pos.x, -bounds.x, bounds.x)

	target_pos.y = 0.0

	# Store last valid position for recovery
	_last_valid_target_pos = target_pos


func _apply() -> void:
	var t := clampf((distance - min_distance) / (max_distance - min_distance), 0.0, 1.0)
	var pitch := deg_to_rad(lerpf(28.0, 76.0, pow(t, 0.7)))
	camera.position = Vector3(0.0, sin(pitch), cos(pitch)) * distance
	camera.rotation = Vector3(-pitch, 0.0, 0.0)
