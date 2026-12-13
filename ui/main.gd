extends "res://world/scene.gd"

const WorldSetup = preload("res://ui/world_setup.gd")
const WorldHUD = preload("res://ui/world_hud.gd")
const Pointer = preload("res://ui/world_pointer.gd")
const Spawn = preload("res://world/entities/rendering/spawn_effect.gd")

@onready var _setup: WorldSetup = $Interface/WorldSetup
@onready var _hud: WorldHUD = $Interface/WorldHUD
@onready var _veil: ColorRect = $Interface/Veil

var _generator := Thread.new()
var _seen_humans: Dictionary[int, bool] = {}
var _pointer := Pointer.new()


func _ready() -> void:
	super._ready()
	_renderer.hide()
	_setup.world_requested.connect(_load_world)
	_hud.speed_requested.connect(_set_simulation_speed)
	_pointer.name = "WorldPointer"
	_pointer.bind(self, _hud)
	_hud.add_child(_pointer)
	_hud.move_child(_pointer, 0)
	if not DisplayServer.accessibility_should_reduce_animation():
		for layer in [_human_renderer, _animal_renderer.get_node("GroundAnimals"),
				_animal_renderer.get_node("FlyingAnimals"), _animal_renderer.get_node("Eggs")]:
			layer.child_entered_tree.connect(_on_spawn)


func _on_spawn(sprite: Node) -> void:
	# Indoor humans leave the renderer temporarily. Only animate their first appearance.
	if sprite.has_meta(&"human_id"):
		var id: int = sprite.get_meta(&"human_id")
		if _seen_humans.has(id):
			return
		_seen_humans[id] = true
	if _hud.visible:
		Spawn.start.call_deferred(sprite)


func _load_world(seed_text: String, size: Vector2i, use_ga: bool) -> void:
	# The generator owns the world data until it finishes. Scene and GPU
	# resources (including the overview texture) stay on the main thread.
	var bounds: Rect2i
	var generate := _world.GenerateWithGenetics.bind(seed_text, size, use_ga)
	if _generator.start(generate) == OK:
		while _generator.is_alive():
			await get_tree().process_frame
		bounds = _generator.wait_to_finish()
	else:
		# Give the loading screen a frame even if a worker could not start.
		await get_tree().process_frame
		await get_tree().process_frame
		bounds = generate.call()

	var animate := not DisplayServer.accessibility_should_reduce_animation()
	_renderer.show()
	_seen_humans.clear()
	_present_world(bounds)
	if animate:
		set_physics_process(false)
		_set_intro_zoom(1.24)

	# The overview is ready now, but the camera view and ocean are set on the
	# next process pass. Leave the loading screen up through that pass.
	await get_tree().process_frame
	await get_tree().process_frame
	_hud.populate(_world.GetPlacementOptions())
	_hud.bind_population(_world)
	if animate:
		_veil.modulate.a = 0.0
		_veil.show()
		var fade := create_tween().set_trans(Tween.TRANS_SINE)
		fade.tween_property(_veil, "modulate:a", 1.0, 0.3)
		await fade.finished
	_setup.hide()
	if animate:
		var reveal := create_tween().set_parallel().set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
		reveal.tween_property(_veil, "modulate:a", 0.0, 0.85)
		reveal.tween_method(_set_intro_zoom, 1.24, 1.0, 1.05)
		await reveal.finished
		_veil.hide()
		set_physics_process(_simulation_speed > 0)
		_hud.modulate.a = 0.0
		create_tween().tween_property(_hud, "modulate:a", 1.0, 0.28)
	_hud.show()


func _set_intro_zoom(factor: float) -> void:
	_camera.zoom = Vector2.ONE * _fit_zoom() * factor
	_constrain_camera()


func pick_radius() -> float:
	return clampf(6.0 / (TILE_SIZE * _camera.zoom.x), 0.5, 1.5)


func _unhandled_input(event: InputEvent) -> void:
	if not _hud.visible:
		return
	if _hud.has_selection():
		if event.is_action_pressed(&"ui_cancel") or (
			event is InputEventMouseButton and event.pressed and event.button_index == MOUSE_BUTTON_RIGHT
		):
			_hud.clear_selection()
			get_viewport().set_input_as_handled()
			return
		if event is InputEventMouseButton and event.button_index == MOUSE_BUTTON_LEFT:
			if event.pressed and _pointer.try_place(event.position):
				_sync_entities()
			get_viewport().set_input_as_handled()
			return
		if event is InputEventMouseMotion and not (event.button_mask & MOUSE_BUTTON_MASK_MIDDLE):
			return
	elif event is InputEventMouseButton and event.pressed and event.button_index == MOUSE_BUTTON_RIGHT:
		var point: Vector2 = get_canvas_transform().affine_inverse() * event.position / TILE_SIZE
		_hud.show_traits(_humans.InspectNearby(point, pick_radius()))
		get_viewport().set_input_as_handled()
		return
	elif event.is_action_pressed(&"ui_cancel"):
		_hud.show_traits({})
	super._unhandled_input(event)


func _exit_tree() -> void:
	if _generator.is_started():
		_generator.wait_to_finish()
