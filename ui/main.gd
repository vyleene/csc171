extends "res://world/scene.gd"

const WorldSetup = preload("res://ui/world_setup.gd")

@onready var _setup: WorldSetup = $Interface/WorldSetup

var _generator := Thread.new()


func _ready() -> void:
	super._ready()
	_renderer.hide()
	_setup.world_requested.connect(_load_world)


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


func _exit_tree() -> void:
	if _generator.is_started():
		_generator.wait_to_finish()
