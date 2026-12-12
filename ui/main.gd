extends "res://world/scene.gd"

const WorldSetup = preload("res://ui/world_setup.gd")
const WorldHUD = preload("res://ui/world_hud.gd")

@onready var _setup: WorldSetup = $Interface/WorldSetup
@onready var _hud: WorldHUD = $Interface/WorldHUD

var _generator := Thread.new()


func _ready() -> void:
	super._ready()
	_renderer.hide()
	_setup.world_requested.connect(_load_world)
	_hud.speed_requested.connect(_set_simulation_speed)


func _load_world(seed_text: String, size: Vector2i) -> void:
	# The generator owns the world data until it finishes. Scene and GPU
	# resources (including the overview texture) stay on the main thread.
	var bounds: Rect2i
	if _generator.start(_world.Generate.bind(seed_text, size)) == OK:
		while _generator.is_alive():
			await get_tree().process_frame
		bounds = _generator.wait_to_finish()
	else:
		# Give the loading screen a frame even if a worker could not start.
		await get_tree().process_frame
		await get_tree().process_frame
		bounds = _world.Generate(seed_text, size)

	_renderer.show()
	_present_world(bounds)

	# The overview is ready now, but the camera view and ocean are set on the
	# next process pass. Leave the loading screen up through that pass.
	await get_tree().process_frame
	await get_tree().process_frame
	_setup.hide()
	_hud.populate(_world.GetPlacementOptions())
	_hud.bind_population(_world)
	_hud.show()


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
			if event.pressed:
				var world_position: Vector2 = get_canvas_transform().affine_inverse() * event.position
				var tile := Vector2i((world_position / TILE_SIZE).floor())
				var placed := _world.TryPlaceEntity(_hud.selected_entity(), tile)
				_hud.placement_feedback(placed)
				if placed:
					_sync_entities()
			get_viewport().set_input_as_handled()
			return
		if event is InputEventMouseMotion and not (event.button_mask & MOUSE_BUTTON_MASK_MIDDLE):
			return
	super._unhandled_input(event)


func _exit_tree() -> void:
	if _generator.is_started():
		_generator.wait_to_finish()
