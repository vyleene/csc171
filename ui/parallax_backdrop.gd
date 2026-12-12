@tool
extends Control

const ART_SIZE := Vector2(1920, 1080)
const SKY_COLOR := Color("#9dd2df")
const DRIFT_PERIOD := 34.0

class Layer:
	var texture: Texture2D
	var source: Rect2
	var destination: Rect2
	var depth: float

var _layers: Array[Layer] = []
var _elapsed := 0.0
var _pointer_offset := Vector2.ZERO


func _ready() -> void:
	_load_forest()
	resized.connect(queue_redraw)
	visibility_changed.connect(_update_motion)
	_update_motion()


func _update_motion() -> void:
	var animate := (
		not Engine.is_editor_hint()
		and is_visible_in_tree()
		and not DisplayServer.accessibility_should_reduce_animation()
	)
	set_process(animate)
	if not animate:
		_elapsed = 0.0
		_pointer_offset = Vector2.ZERO
		queue_redraw()


func _process(delta: float) -> void:
	_elapsed = fposmod(_elapsed + delta, DRIFT_PERIOD)
	if size.x > 0.0 and size.y > 0.0:
		var cursor := get_local_mouse_position() / size
		var target := (cursor.clamp(Vector2.ZERO, Vector2.ONE) * 2.0 - Vector2.ONE)
		_pointer_offset = _pointer_offset.lerp(target * Vector2(23, 8), 1.0 - exp(-4.0 * delta))
	queue_redraw()


func _draw() -> void:
	if size.x <= 0.0 or size.y <= 0.0:
		return

	draw_rect(Rect2(Vector2.ZERO, size), SKY_COLOR)
	var cover := maxf(size.x / ART_SIZE.x, size.y / ART_SIZE.y)
	var art_origin := Vector2((size.x - ART_SIZE.x * cover) * 0.5, size.y - ART_SIZE.y * cover)
	draw_set_transform(art_origin, 0.0, Vector2.ONE * cover)

	# Pan within the art's overscan rather than repeating non-tileable textures.
	var drift := Vector2(sin(_elapsed * TAU / DRIFT_PERIOD) * 49.0, 0.0)
	for layer in _layers:
		var destination := layer.destination
		destination.position += (drift + _pointer_offset) * layer.depth
		draw_texture_rect_region(layer.texture, destination, layer.source)


func _add_layer(texture: Texture2D, source: Rect2, top_center: Vector2, width: float, depth: float) -> void:
	var layer := Layer.new()
	layer.texture = texture
	layer.source = source
	layer.destination = Rect2(
		top_center - Vector2(width * 0.5, 0.0),
		Vector2(width, width * source.size.y / source.size.x)
	)
	layer.depth = depth
	_layers.append(layer)


func _load_forest() -> void:
	_add_layer(
		preload("res://assets/ui/parallax/forest_sky.png"),
		Rect2(0, 0, 1900, 588), Vector2(960, -16), 2050, 0.03
	)
	_add_layer(
		preload("res://assets/ui/parallax/forest_mountain.png"),
		Rect2(0, 896, 3800, 476), Vector2(960, 401), 2240, 0.16
	)
	_add_layer(
		preload("res://assets/ui/parallax/forest_back.png"),
		Rect2(0, 1170, 3800, 714), Vector2(960, 532), 2260, 0.28
	)
	_add_layer(
		preload("res://assets/ui/parallax/forest_mid.png"),
		Rect2(0, 1394, 3800, 1006), Vector2(960, 653), 2300, 0.44
	)
	_add_layer(
		preload("res://assets/ui/parallax/forest_long.png"),
		Rect2(0, 543, 3800, 657), Vector2(960, 700), 2380, 0.72
	)
	_add_layer(
		preload("res://assets/ui/parallax/forest_short.png"),
		Rect2(0, 1092, 3800, 1308), Vector2(960, 843), 2460, 1.0
	)
