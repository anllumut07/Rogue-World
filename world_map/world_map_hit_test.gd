extends RefCounted
class_name WorldMapHitTest

## Hit testing for the accompanying Natural Earth 1:10m GeoJSON.
## Use the EXACT same Rect2 for drawing the map and for hit testing.
## Coordinates are WGS84 lon/lat and the map uses an equirectangular (Plate Carrée) projection.

var features: Array = []

func load_geojson(path: String = "res://world_map/countries.geojson") -> Error:
	var file := FileAccess.open(path, FileAccess.READ)
	if file == null:
		push_error("WorldMapHitTest: Cannot open GeoJSON: " + path)
		return FileAccess.get_open_error()
	var parsed = JSON.parse_string(file.get_as_text())
	if typeof(parsed) != TYPE_DICTIONARY or not parsed.has("features"):
		push_error("WorldMapHitTest: Invalid GeoJSON FeatureCollection.")
		return ERR_PARSE_ERROR
	features = parsed["features"]
	return OK

## Convert a point in the displayed map rectangle to WGS84 coordinates.
func screen_to_lon_lat(screen_position: Vector2, map_rect: Rect2) -> Vector2:
	if map_rect.size.x <= 0.0 or map_rect.size.y <= 0.0:
		return Vector2(INF, INF)
	var u := clampf((screen_position.x - map_rect.position.x) / map_rect.size.x, 0.0, 1.0)
	var v := clampf((screen_position.y - map_rect.position.y) / map_rect.size.y, 0.0, 1.0)
	return Vector2(u * 360.0 - 180.0, 90.0 - v * 180.0)

## Returns the GeoJSON feature dictionary at this screen position, or an empty dictionary.
## Search is reversed because later features are painted later in the SVG.
func country_at_screen_position(screen_position: Vector2, map_rect: Rect2) -> Dictionary:
	if not map_rect.has_point(screen_position):
		return {}
	var lon_lat := screen_to_lon_lat(screen_position, map_rect)
	for i in range(features.size() - 1, -1, -1):
		var feature: Dictionary = features[i]
		var geometry: Dictionary = feature.get("geometry", {})
		if _geometry_contains(geometry, lon_lat.x, lon_lat.y):
			return feature
	return {}

func country_id_at_screen_position(screen_position: Vector2, map_rect: Rect2) -> String:
	var feature := country_at_screen_position(screen_position, map_rect)
	if feature.is_empty():
		return ""
	return str(feature.get("properties", {}).get("id", ""))

func country_name_at_screen_position(screen_position: Vector2, map_rect: Rect2) -> String:
	var feature := country_at_screen_position(screen_position, map_rect)
	if feature.is_empty():
		return ""
	return str(feature.get("properties", {}).get("name", ""))

func _geometry_contains(geometry: Dictionary, lon: float, lat: float) -> bool:
	var kind := str(geometry.get("type", ""))
	var coordinates = geometry.get("coordinates", [])
	if kind == "Polygon":
		return _polygon_contains(coordinates, lon, lat)
	if kind == "MultiPolygon":
		for polygon in coordinates:
			if _polygon_contains(polygon, lon, lat):
				return true
	return false

## GeoJSON polygon: first ring is exterior; remaining rings are holes.
func _polygon_contains(rings: Array, lon: float, lat: float) -> bool:
	if rings.is_empty() or not _ring_contains(rings[0], lon, lat):
		return false
	for ring_index in range(1, rings.size()):
		if _ring_contains(rings[ring_index], lon, lat):
			return false
	return true

func _ring_contains(ring: Array, lon: float, lat: float) -> bool:
	var inside := false
	var count := ring.size()
	if count < 4:
		return false
	var j := count - 1
	for i in range(count):
		var pi = ring[i]
		var pj = ring[j]
		var xi := float(pi[0])
		var yi := float(pi[1])
		var xj := float(pj[0])
		var yj := float(pj[1])
		if ((yi > lat) != (yj > lat)):
			var denominator := yj - yi
			if absf(denominator) > 0.0000001:
				var crossing_x := (xj - xi) * (lat - yi) / denominator + xi
				if lon < crossing_x:
					inside = not inside
		j = i
	return inside
