extends "res://world/scene.gd"

const WorldSetup = preload("res://ui/world_setup.gd")
const WorldHUD = preload("res://ui/world_hud.gd")
const Pointer = preload("res://ui/world_pointer.gd")
const Spawn = preload("res://world/entities/rendering/spawn_effect.gd")
const INTRO_ZOOM := 1.24

@onready var _setup: WorldSetup = $Interface/WorldSetup
@onready var _hud: WorldHUD = $Interface/WorldHUD
@onready var _veil: ColorRect = $Interface/Veil
@onready var _pointer: Pointer = $Interface/WorldHUD/WorldPointer

var _generator := Thread.new()
var _seen_humans: Dictionary[int, bool] = {}
var save_path := ProjectSettings.globalize_path("user://world.kinfield")
var _save: Dictionary = {}
var _cancelled := false


func _ready() -> void:
	super._ready()
	_renderer.hide()
	_setup.world_requested.connect(_new_game)
	_setup.continue_requested.connect(_continue_game)
	_setup.cancel_requested.connect(_cancel_restore)
	_hud.game_menu.save_requested.connect(_save_game)
	_hud.game_menu.title_requested.connect(_return_to_title)
	_hud.speed_requested.connect(_set_simulation_speed)
	_show_title()
	_pointer.bind(self, _hud)
	if not DisplayServer.accessibility_should_reduce_animation():
		for layer in [_human_renderer, _animal_renderer.get_node("GroundAnimals"),
				_animal_renderer.get_node("FlyingAnimals"), _animal_renderer.get_node("Eggs")]:
			layer.child_entered_tree.connect(_on_spawn)


func _show_title(message := "") -> void:
	_save = _world.ReadSave(save_path)
	if message.is_empty() and _save.is_empty() and FileAccess.file_exists(save_path):
		message = "Save unreadable or incompatible."
	_setup.show_title(_save, message)


func _on_spawn(sprite: Node) -> void:
	# Indoor humans leave the renderer temporarily. Only animate their first appearance.
	if sprite.has_meta(&"human_id"):
		var id: int = sprite.get_meta(&"human_id")
		if _seen_humans.has(id):
			return
		_seen_humans[id] = true
	if _hud.visible:
		Spawn.start.call_deferred(sprite)


func _save_game(leave: bool) -> void:
	_flush_simulation()
	var saved := _world.SaveGame(save_path, _camera.position, _camera.zoom.x,
		_hud.running_speed, _hud.menu_was_paused, _hud.navigation.following_index)
	if saved and leave:
		_return_to_title()
	else:
		_hud.game_menu.saved(saved)


func _return_to_title() -> void:
	# Recreate the scene so no old camera, timers or render nodes enter the next world.
	if get_tree().reload_current_scene() != OK:
		push_error("Could not return to the main menu.")


func _continue_game() -> void:
	_cancelled = false
	_load_world(_save.seed, _world.RestoreGame, true)


func _cancel_restore() -> void:
	_cancelled = true
	_world.CancelRestore()


func _new_game(seed_text: String, size: Vector2i, founders: int) -> void:
	_load_world(seed_text, _world.Generate.bind(seed_text, size, founders), false)


func _generate_bounds(generate: Callable, restoring: bool) -> Rect2i:
	# Only world data belongs on the worker. Scene and GPU resources stay on the main thread.
	if _generator.start(generate) != OK:
		await _wait_for_draw()
		return generate.call()
	while _generator.is_alive():
		if restoring:
			_setup.show_progress(_world.RestoreProgress())
		await get_tree().process_frame
	return _generator.wait_to_finish()


func _wait_for_draw() -> void:
	# process_frame fires before processing, so wait through one complete pass.
	await get_tree().process_frame
	await get_tree().process_frame


func _load_world(seed_text: String, generate: Callable, restoring: bool) -> void:
	var bounds := await _generate_bounds(generate, restoring)
	if restoring:
		_setup.finish_restore()
		if _cancelled or not bounds.has_area():
			_show_title("" if _cancelled else "Could not restore this world. Your save is unchanged.")
			return
	_hud.game_menu.needs_overwrite = not restoring and FileAccess.file_exists(save_path)
	var animate := not restoring and not DisplayServer.accessibility_should_reduce_animation()
	_renderer.show()
	_seen_humans.clear()
	_present_world(bounds)
	if animate:
		_set_intro_zoom(INTRO_ZOOM)
	elif restoring:
		_camera.position = _save.camera
		_camera.zoom = Vector2.ONE * _save.zoom
		_constrain_camera()

	# Keep the loading screen up until the camera and ocean are ready.
	await _wait_for_draw()
	_hud.populate(_world.GetPlacementOptions())
	_hud.bind_population(self)
	_hud.navigation.bind(self, seed_text)
	if restoring:
		_hud.navigation.follow(_save.following)
		_camera.zoom = Vector2.ONE * _save.zoom
		_constrain_camera()
		_hud.restore_playback(_save.speed, _save.paused)
	if animate:
		await _play_intro()
	else:
		_setup.hide()
	set_physics_process(_simulation_speed > 0)
	_hud.show()


func _play_intro() -> void:
	_veil.modulate.a = 0.0
	_veil.show()
	var fade := create_tween().set_trans(Tween.TRANS_SINE)
	fade.tween_property(_veil, "modulate:a", 1.0, 0.3)
	await fade.finished
	_setup.hide()
	var reveal := create_tween().set_parallel().set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	reveal.tween_property(_veil, "modulate:a", 0.0, 0.85)
	reveal.tween_method(_set_intro_zoom, INTRO_ZOOM, 1.0, 1.05)
	await reveal.finished
	_veil.hide()
	_hud.modulate.a = 0.0
	create_tween().tween_property(_hud, "modulate:a", 1.0, 0.28)


func _set_intro_zoom(factor: float) -> void:
	_camera.zoom = Vector2.ONE * _fit_zoom() * factor
	_constrain_camera()


func _unhandled_input(event: InputEvent) -> void:
	if _hud.game_menu.visible or (not _hud.visible and not _hud.clean_view):
		return
	if event is InputEventMouseMotion:
		var middle_drag: bool = (event.button_mask & MOUSE_BUTTON_MASK_MIDDLE) != 0
		if _hud.has_selection() and not middle_drag:
			return
		if middle_drag or event.button_mask & MOUSE_BUTTON_MASK_LEFT:
			_hud.navigation.stop_following()
	elif event is InputEventMouseButton and _handle_pointer_button(event):
		get_viewport().set_input_as_handled()
		return
	super._unhandled_input(event)


func _handle_pointer_button(event: InputEventMouseButton) -> bool:
	if event.button_index == MOUSE_BUTTON_LEFT and _hud.has_selection():
		if event.pressed and _pointer.try_place(event.position):
			_sync_entities()
		return true
	if event.button_index != MOUSE_BUTTON_RIGHT or not event.pressed:
		return false
	if _hud.has_selection():
		_hud.clear_selection()
	elif not _hud.clean_view:
		_pointer.inspect_at(event.position)
	else:
		return false
	return true


func _exit_tree() -> void:
	super._exit_tree()
	if _generator.is_started():
		_world.CancelRestore()
		_generator.wait_to_finish()
