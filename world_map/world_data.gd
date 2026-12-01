extends RefCounted
## prepare_world_data.py'nin urettigi dosyalari yukler (res://world_map/data/).
## Gorsel veriler import sistemine girmesin diye .bin uzantili ham baytlardir.

var error_text: String = ""
var meta: Dictionary = {}
var provinces: Array = []     # index = eyalet id (0 kullanilmaz)
var countries: Array = []     # index = ulke id

var W: int = 0
var H: int = 0
var HW: int = 0
var HH: int = 0
var lat_top: float = 84.0
var lat_bottom: float = -58.0

var ids_img: Image
var height_img: Image
var albedo_tex: ImageTexture
var borders_tex: ImageTexture
var height_tex: ImageTexture
var ids_tex: ImageTexture


func _read_bytes(path: String) -> PackedByteArray:
	var f := FileAccess.open(path, FileAccess.READ)
	if f == null:
		return PackedByteArray()
	var b := f.get_buffer(f.get_length())
	f.close()
	return b


func _read_json(path: String) -> Variant:
	var f := FileAccess.open(path, FileAccess.READ)
	if f == null:
		return null
	var txt := f.get_as_text()
	f.close()
	return JSON.parse_string(txt)


func _step(host: Node, progress: Callable, text: String, frac: float) -> void:
	if progress.is_valid():
		progress.call(text, frac)
	await host.get_tree().process_frame


func load_all(dir: String, host: Node, progress: Callable) -> bool:
	await _step(host, progress, "Dünya verisi okunuyor...", 0.02)
	var m = _read_json(dir + "/world_meta.json")
	if typeof(m) != TYPE_DICTIONARY:
		error_text = "Veri bulunamadı: " + dir + "/world_meta.json\n\nÖnce tools/prepare_world_data.py dosyasını çalıştır (README_TR.md)."
		return false
	meta = m
	W = int(meta["width"])
	H = int(meta["height"])
	HW = int(meta["height_width"])
	HH = int(meta["height_height"])
	lat_top = float(meta["lat_top"])
	lat_bottom = float(meta["lat_bottom"])

	var pj = _read_json(dir + "/provinces.json")
	var cj = _read_json(dir + "/countries.json")
	if typeof(pj) != TYPE_ARRAY or typeof(cj) != TYPE_ARRAY:
		error_text = "provinces.json / countries.json okunamadı."
		return false
	provinces.clear()
	provinces.append({})
	for p in pj:
		var d: Dictionary = p
		d["id"] = int(d["id"])
		d["country"] = int(d["country"])
		d["owner"] = d["country"]
		var nb: Array = []
		for q in d["neighbors"]:
			nb.append(int(q))
		d["neighbors"] = nb
		provinces.append(d)
	countries.clear()
	for c in cj:
		var cd: Dictionary = c
		cd["id"] = int(cd["id"])
		var col: Array = cd["color"]
		cd["color"] = Color8(int(col[0]), int(col[1]), int(col[2]))
		cd["capital"] = int(cd["capital"])
		countries.append(cd)

	await _step(host, progress, "Yükseklik haritası yükleniyor...", 0.10)
	var hb := _read_bytes(dir + "/height.bin")
	if hb.size() != HW * HH * 2:
		error_text = "height.bin boyutu beklenenden farklı (%d != %d)." % [hb.size(), HW * HH * 2]
		return false
	height_img = Image.create_from_data(HW, HH, false, Image.FORMAT_RH, hb)
	height_tex = ImageTexture.create_from_image(height_img)

	await _step(host, progress, "Eyalet haritası yükleniyor...", 0.25)
	var ib := _read_bytes(dir + "/ids.bin")
	if ib.size() != W * H * 2:
		error_text = "ids.bin boyutu beklenenden farklı (%d != %d)." % [ib.size(), W * H * 2]
		return false
	ids_img = Image.create_from_data(W, H, false, Image.FORMAT_RG8, ib)
	ids_tex = ImageTexture.create_from_image(ids_img)

	await _step(host, progress, "Sınır maskesi çözülüyor...", 0.45)
	var bb := _read_bytes(dir + "/borders.bin")
	var bimg := Image.new()
	if bimg.load_png_from_buffer(bb) != OK:
		error_text = "borders.bin (PNG) okunamadı."
		return false
	bimg.generate_mipmaps()
	borders_tex = ImageTexture.create_from_image(bimg)

	await _step(host, progress, "Uydu görüntüsü çözülüyor...", 0.60)
	var ab := _read_bytes(dir + "/albedo.bin")
	var aimg := Image.new()
	if aimg.load_jpg_from_buffer(ab) != OK:
		error_text = "albedo.bin (JPEG) okunamadı."
		return false
	await _step(host, progress, "Dokular hazırlanıyor (mipmap)...", 0.80)
	aimg.generate_mipmaps()
	albedo_tex = ImageTexture.create_from_image(aimg)
	await _step(host, progress, "Hazır", 0.95)
	return true


func province_id_at_px(x: int, y: int) -> int:
	if x < 0 or y < 0 or x >= W or y >= H:
		return 0
	var c := ids_img.get_pixel(x, y)
	return int(c.r * 255.0 + 0.5) + int(c.g * 255.0 + 0.5) * 256


func elevation_at_uv(u: float, v: float) -> float:
	var x := clampi(int(u * HW), 0, HW - 1)
	var y := clampi(int(v * HH), 0, HH - 1)
	return height_img.get_pixel(x, y).r
