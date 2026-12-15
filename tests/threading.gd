extends SceneTree

# After dotnet build: godot --headless --script tests/threading.gd
const Scene = preload("res://world/world.tscn")
const WorldScene = preload("res://world/scene.gd")
const World = preload("res://world/chunks/WorldChunks.cs")
const Layout = preload("res://world/chunks/chunk_layout.gd")
const STEP := 1.0 / 60


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	var scene: WorldScene = Scene.instantiate()
	root.add_child(scene)
	var path := ProjectSettings.globalize_path("res://.godot/threading-%d.save" % OS.get_process_id())
	var passed := _check_simulation(scene, path)
	scene.free()
	if FileAccess.file_exists(path):
		DirAccess.remove_absolute(path)
	if passed:
		print("Threaded simulation and replay checks passed.")
	else:
		push_error("Threaded simulation diverged from the expected frame or replay.")
	quit(0 if passed else 1)


func _check_simulation(scene: WorldScene, path: String) -> bool:
	var world := scene._world
	var bounds := world.Generate("kinfield", Vector2i(128, 128), 22)
	scene._present_world(bounds)
	var ticks := 0
	for speed in [1, 4, 0, 2, 1]:
		scene._set_simulation_speed(speed)
		if not is_equal_approx(scene._humans.SimulationSeconds(), ticks * STEP):
			return false
		if speed == 0:
			if scene.is_physics_processing() or not world.SendSupplies():
				return false
			if scene._human_renderer.positions != scene._humans.GetRenderState().positions:
				return false
			continue
		for frame in 120:
			var before := scene._humans.GetRenderState()
			# Drive separate presentations even though this test runs in one engine frame.
			scene._sync_entities(STEP)
			ticks += speed
			if not is_equal_approx(scene._humans.SimulationSeconds(), ticks * STEP):
				return false
			if scene._human_renderer.positions != before.positions:
				return false
			if scene._humans.DisplayedHumanPosition(before.ids[0]) != before.positions[0]:
				return false
	# Catch-up callbacks in one draw frame must still account for every tick.
	scene._physics_process(STEP)
	scene._physics_process(STEP)
	if not is_equal_approx(scene._humans.SimulationSeconds(), (ticks + 2) * STEP):
		return false
	scene._set_simulation_speed(0)
	var humans := scene._humans.GetRenderState()
	var animals := scene._animals.GetGroundRenderState()
	var birds := scene._animals.GetFlyingRenderState()
	var chunks := _chunk_digest(world, bounds)
	if not world.SaveGame(path, Vector2.ZERO, 1.0, 1, true, -1) or world.ReadSave(path).is_empty():
		return false
	# Restore uses the serial tick loop, not the scene's worker batches.
	if world.RestoreGame() != bounds:
		return false
	return world.GetHumans().GetRenderState().positions == humans.positions \
			and world.GetAnimals().GetGroundRenderState().positions == animals.positions \
			and world.GetAnimals().GetFlyingRenderState().positions == birds.positions \
			and _chunk_digest(world, bounds) == chunks


func _chunk_digest(world: World, bounds: Rect2i) -> PackedByteArray:
	var digest := HashingContext.new()
	digest.start(HashingContext.HASH_SHA256)
	var first := bounds.position / Layout.SIDE
	var end := bounds.end / Layout.SIDE
	for y in range(first.y, end.y):
		for x in range(first.x, end.x):
			digest.update(var_to_bytes(world.BuildChunk(Vector2i(x, y))))
	return digest.finish()
