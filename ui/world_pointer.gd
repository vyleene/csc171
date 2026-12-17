extends Control

# This overlay is in viewport coordinates so the brackets stay legible when
# the camera is zoomed all the way out.
const WorldScene = preload("res://world/scene.gd")
const WorldHUD = preload("res://ui/world_hud.gd")

var _scene: WorldScene
var _hud: WorldHUD
var _point := Vector2.INF
var _radius := 0.0
var _color := Color.WHITE
var _caption := ""
var _until_check := 0.0
var _hand := false
var _pinned := false
var _tool: int
var _hover_tile: Vector2i
var _target_tile: Vector2i
var _blocked_reason := ""
var _last_mouse := Vector2.INF


func bind(scene: WorldScene, hud: WorldHUD) -> void:
	_scene = scene
	_hud = hud
	scale = Vector2.ONE / hud.scale


func _process(delta: float) -> void:
	if not _scene or _scene.simulation_busy():
		return
	var viewport := get_viewport()
	var mouse := viewport.get_mouse_position()
	_until_check -= delta
	if mouse == _last_mouse and _until_check > 0:
		return
	_last_mouse = mouse
	_until_check = 0.05
	if not _hud.visible or viewport.gui_get_hovered_control() != null:
		_hud.show_climate("")
		_clear()
		return
	_hud.show_climate(_scene._world.ClimateAt(Vector2i(_tile_position(mouse).floor())))
	_update_target(mouse)


func _tile_position(mouse: Vector2) -> Vector2:
	return _scene.get_canvas_transform().affine_inverse() * mouse / _scene.TILE_SIZE


func _pick_radius() -> float:
	return clampf(6.0 / (_scene.TILE_SIZE * _scene._camera.zoom.x), 0.5, 4.5)


func inspect_at(mouse: Vector2) -> void:
	_hud.show_traits(_scene._humans.InspectNearby(_tile_position(mouse), _pick_radius()))


func try_place(mouse: Vector2) -> bool:
	# A press can arrive before the first preview frame at the new position.
	_scene._flush_simulation()
	_update_target(mouse)
	if not _pinned or not _caption.is_empty():
		return false
	var placed: bool = _scene._world.TryPlaceEntity(_tool, _target_tile)
	_update_target(mouse)
	return placed


func _update_target(mouse: Vector2) -> void:
	var canvas: Transform2D = _scene.get_canvas_transform()
	var point := _tile_position(mouse)
	var pixels: float = canvas.x.length() * _scene.TILE_SIZE
	_radius = maxf(8.0, pixels * 0.5)
	if _hud.has_selection():
		_cursor(false)
		var tile := Vector2i(point.floor())
		if not _pinned or tile != _hover_tile or _tool != _hud.selected_entity():
			_pinned = true
			_hover_tile = tile
			_tool = _hud.selected_entity()
			var target: Dictionary = _scene._world.PlacementTarget(_tool, tile)
			_target_tile = target.get("tile", tile)
			_blocked_reason = target.get("reason", "Marked spot is occupied")
		_point = canvas * ((Vector2(_target_tile) + Vector2.ONE * 0.5) * _scene.TILE_SIZE)
		var available: bool = _scene._world.CanPlaceEntity(_tool, _target_tile)
		_color = Color("92ff88") if available else Color("ff7161")
		_caption = "" if available else _blocked_reason
	else:
		_pinned = false
		var radius := _pick_radius()
		var human: String = _scene._humans.HumanNameAt(point, radius)
		if human.is_empty():
			_clear()
			return
		_point = canvas * (_scene._humans.HoverHuman(point, radius) * _scene.TILE_SIZE)
		_color = Color("ffdf66")
		_caption = human + "  /  Right-click to inspect"
		_cursor(true)
	queue_redraw()


func _cursor(hand: bool) -> void:
	if _hand != hand:
		_hand = hand
		Input.set_default_cursor_shape(Input.CURSOR_POINTING_HAND if hand else Input.CURSOR_ARROW)


func _clear() -> void:
	_pinned = false
	_cursor(false)
	if _point.is_finite():
		_point = Vector2.INF
		queue_redraw()


func _exit_tree() -> void:
	_cursor(false)


func _draw() -> void:
	if not _point.is_finite():
		return
	for color in [Color("150e2b"), _color]:
		for dx in [-1, 1]:
			for dy in [-1, 1]:
				var corner := (_point + Vector2(dx, dy) * _radius).round()
				var width := 4 if color != _color else 2
				draw_line(corner, corner - Vector2(dx * 6, 0), color, width)
				draw_line(corner, corner - Vector2(0, dy * 6), color, width)
	if _caption.is_empty():
		return
	var font := get_theme_default_font()
	var extent := font.get_string_size(_caption, HORIZONTAL_ALIGNMENT_LEFT, -1, 16) + Vector2(14, 8)
	var pos := _point - Vector2(extent.x / 2, _radius + extent.y + 7)
	if pos.y < 0:
		pos.y = _point.y + _radius + 7
	pos.x = clampf(pos.x, 0, get_viewport_rect().size.x - extent.x)
	draw_rect(Rect2(pos.round(), extent), Color("150e2b"))
	draw_string(font, pos.round() + Vector2(7, 20), _caption, HORIZONTAL_ALIGNMENT_LEFT, -1, 16, _color)
