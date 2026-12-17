extends Control

signal profile_requested(index: int)
signal follow_started

const Art = preload("res://ui/hud_art.gd")
const WorldScene = preload("res://world/scene.gd")
const GOLD := Color("ffda60")
const INK := Color("150e2b")
const PAN_SPEED := 600.0

var _world: WorldScene
var _camera: Camera2D
var following_index := -1
var _follow_point := Vector2.INF
var _portrait := ""
var _last_view := Transform2D.IDENTITY
var _refresh_in := 0.0
var _markers := false
var _covered := false


func _ready() -> void:
	set_process(false)
	$Follow.mouse_force_pass_scroll_events = false
	$Follow/Back.pressed.connect(cycle.bind(-1))
	$Follow/Next.pressed.connect(cycle.bind(1))
	$Follow/Inspect.pressed.connect(inspect)
	$Follow/Stop.pressed.connect(stop_following)


func bind(world: WorldScene) -> void:
	_world = world
	_camera = world._camera
	stop_following()
	_last_view = Transform2D.IDENTITY
	set_process(true)


func set_covered(covered: bool) -> void:
	_covered = covered
	$Follow.visible = is_following() and not covered
	queue_redraw()


func _process(delta: float) -> void:
	var direction := Vector2(
		int(Input.is_key_pressed(KEY_D)) - int(Input.is_key_pressed(KEY_A)),
		int(Input.is_key_pressed(KEY_S)) - int(Input.is_key_pressed(KEY_W)))
	if direction and not Input.is_key_pressed(KEY_CTRL) and not Input.is_key_pressed(KEY_ALT):
		stop_following()
		_camera.position += direction.normalized() * PAN_SPEED * delta / _camera.zoom
		_world._constrain_camera()
	elif is_following() and not _world.simulation_busy():
		_follow_point = _world._humans.DisplayedHumanPosition(following_index)
		if not _follow_point.is_finite():
			stop_following()
		elif _camera.position != _follow_point * _world.TILE_SIZE:
			_camera.position = _follow_point * _world.TILE_SIZE
			_world._constrain_camera()

	if not is_visible_in_tree():
		return
	var view := _world.get_canvas_transform()
	_refresh_in -= delta
	if _refresh_in <= 0 and not _world.simulation_busy():
		_refresh()
		_refresh_in = 0.2
		if _markers or is_following():
			queue_redraw()
	if view != _last_view:
		_last_view = view
		_markers = _camera.zoom.x * _world.TILE_SIZE < 14
		queue_redraw()


func _refresh() -> void:
	if not is_following():
		return
	var data := _world._humans.InspectVitals(following_index)
	if data.is_empty():
		stop_following()
		return
	if data.portrait != _portrait:
		_portrait = data.portrait
		$Follow/Portrait.texture = Art.portrait(_portrait)
	var action := String(data.action).capitalize()
	$Follow/Action.text = "Indoors" if data.indoors else action
	$Follow/Action.tooltip_text = "%s  /  %d yr\n%s" % [data.stage, data.age, action]
	var defense := String(data.get("defense", ""))
	if not defense.is_empty():
		$Follow/Action.tooltip_text += "\n" + defense


func is_following() -> bool:
	return following_index >= 0


func cycle(direction: int) -> void:
	if is_following():
		follow(_world._humans.NextLivingHuman(following_index, direction))


func follow(index: int) -> void:
	if not _world or index < 0:
		return
	var point := _world._humans.DisplayedHumanPosition(index)
	if not point.is_finite():
		return
	follow_started.emit()
	following_index = index
	_follow_point = point
	_world._human_renderer.focus_human(index)
	$Follow/Name.text = _world._humans.InspectHuman(index).full_name
	$Follow/Name.tooltip_text = "Following " + $Follow/Name.text
	$Follow.show()
	_refresh()
	_camera.position = point * _world.TILE_SIZE
	_camera.zoom = Vector2.ONE * maxf(1.0, _camera.zoom.x)
	_world._constrain_camera()
	queue_redraw()


func inspect() -> void:
	if is_following():
		profile_requested.emit(following_index)


func stop_following() -> void:
	if not is_following():
		return
	following_index = -1
	_world._human_renderer.focus_human(-1)
	$Follow.hide()
	queue_redraw()


func fit() -> void:
	if _world:
		stop_following()
		_camera.zoom = Vector2.ONE * _world._fit_zoom()
		_camera.position = _world._map.get_center()
		_world._constrain_camera()


func zoom(direction: int) -> void:
	if _world:
		_camera.zoom *= pow(_world.ZOOM_STEP, direction)
		_world._constrain_camera()


func _draw_people(canvas: Transform2D) -> void:
	var people := _world._human_renderer
	for i in people.count:
		var point := canvas * (people.positions[i] * _world.TILE_SIZE)
		var dot := Rect2((point - Vector2(2.5, 2.5)).round(), Vector2(5, 5))
		draw_rect(dot.grow(1), INK)
		draw_rect(dot, GOLD)


func _draw() -> void:
	if not _world:
		return
	# Gold markers use world-to-viewport coordinates, independently of dock scale.
	draw_set_transform_matrix(get_global_transform().affine_inverse())
	var canvas := _world.get_canvas_transform()
	if _markers:
		_draw_people(canvas)
	if is_following() and not _covered:
		# Draw from the same snapshot as the camera, without joining the worker.
		var tip := (canvas * (_follow_point * _world.TILE_SIZE)).round()
		tip.y -= maxf(12, _camera.zoom.x * _world.TILE_SIZE * 0.92)
		for i in 4:
			var line := Rect2(tip + Vector2(-8 + i * 2, i * 2 - 8), Vector2(16 - i * 4, 2))
			draw_rect(line.grow(2), INK)
		for i in 4:
			draw_rect(Rect2(tip + Vector2(-8 + i * 2, i * 2 - 8), Vector2(16 - i * 4, 2)), GOLD)
