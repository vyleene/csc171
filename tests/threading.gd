extends SceneTree

# After dotnet build: godot --headless --script tests/threading.gd
const Scene = preload("res://world/world.tscn")
const WorldScene = preload("res://world/scene.gd")
const World = preload("res://world/chunks/WorldChunks.cs")
const Layout = preload("res://world/chunks/chunk_layout.gd")
const STEP := 1.0 / 60

var _clock := -1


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
		print("Threaded simulation and snapshot checks passed.")
	else:
		push_error("Threaded simulation diverged from the expected frame or snapshot.")
	quit(0 if passed else 1)


func _check_simulation(scene: WorldScene, path: String) -> bool:
	var world := scene._world
	var bounds := world.Generate("kinfield", Vector2i(128, 128), 22)
	scene.time_updated.connect(func(_year: int, seconds: int) -> void: _clock = seconds)
	scene._present_world(bounds)
	if _clock != 0 or not _check_foliage(scene):
		return false
	var ticks := 0
	for speed in [1, 4, 0, 2, 1]:
		scene._set_simulation_speed(speed)
		if _clock != floori(ticks * STEP) or not is_equal_approx(scene._humans.SimulationSeconds(), ticks * STEP):
			return false
		if speed == 0:
			if scene.is_physics_processing():
				return false
			if scene._human_renderer.positions != scene._humans.GetRenderState().positions:
				return false
			continue
		for frame in 120:
			var before := scene._humans.GetRenderState()
			scene._physics_process(STEP)
			scene._process(STEP)
			# Drawing must not have joined the new task. Acquiring the live
			# humans below must join it, even if it already completed.
			if scene._simulation_task == -1:
				return false
			ticks += speed
			if not is_equal_approx(scene._humans.SimulationSeconds(), ticks * STEP) or scene._simulation_task != -1:
				return false
			if _clock != floori((ticks - speed) * STEP) or scene._human_renderer.positions != before.positions:
				return false
			if scene._humans.DisplayedHumanPosition(before.ids[0]) != before.positions[0]:
				return false
	# Catch-up callbacks in one draw frame must still account for every tick.
	scene._physics_process(STEP)
	scene._physics_process(STEP)
	if scene._queued_steps != 2 or scene._simulation_task != -1:
		return false
	# Pausing before idle processing must drain both pending callbacks.
	scene._set_simulation_speed(0)
	if not is_equal_approx(scene._humans.SimulationSeconds(), (ticks + 2) * STEP):
		return false
	if not _check_overrun(scene, world):
		return false
	var humans := scene._humans.GetRenderState()
	var animals := scene._animals.GetGroundRenderState()
	var birds := scene._animals.GetFlyingRenderState()
	var chunks := _chunk_digest(world, bounds)
	if not world.SaveGame(path, Vector2.ZERO, 1.0, 1, true, -1) or world.ReadSave(path).is_empty():
		return false
	# Restoring must reproduce the last completed worker batch.
	if world.RestoreGame() != bounds:
		return false
	return world.GetHumans().GetRenderState().positions == humans.positions \
			and world.GetAnimals().GetGroundRenderState().positions == animals.positions \
			and world.GetAnimals().GetFlyingRenderState().positions == birds.positions \
			and _chunk_digest(world, bounds) == chunks


func _check_foliage(scene: WorldScene) -> bool:
	# Compare a rebuilt chunk against uninterrupted sway, including the
	# fractional time left before each tree's next frame.
	var plan := scene._world.BuildChunk(Vector2i.ZERO)
	var control := scene._renderer.build(Vector2i.ZERO, plan, true)
	var rebuilt := scene._renderer.build(Vector2i.ZERO, plan, true)
	var passed := control.foliage != null and not control.foliage._trees.is_empty()
	if passed:
		control.foliage._process(5.25)
		rebuilt.foliage._process(5.25)
		for delta in [0.0, 0.6, 1.4]:
			scene._renderer.replace_props(rebuilt, plan.props)
			control.foliage._process(delta)
			rebuilt.foliage._process(delta)
			for cell in control.foliage._trees:
				if control.foliage._trees[cell].frame != rebuilt.foliage._trees[cell].frame:
					passed = false
	control.release()
	rebuilt.release()
	return passed


func _check_overrun(scene: WorldScene, world: World) -> bool:
	scene._set_simulation_speed(4)
	var before := scene._humans.SimulationSeconds()
	var positions := scene._human_renderer.positions
	# Hold a real batch across two frames. A timeout prevents a regression
	# to a blocking join from hanging this test indefinitely.
	var gate := Semaphore.new()
	var task := WorkerThreadPool.add_task(func() -> void:
		var deadline := Time.get_ticks_msec() + 2000
		while not gate.try_wait() and Time.get_ticks_msec() < deadline:
			OS.delay_msec(1)
		world.AdvanceSteps(STEP, 4))
	scene._simulation_task = task
	for frame in 2:
		scene._physics_process(STEP)
		scene._process(STEP)
	var deferred := scene._simulation_task == task and scene._queued_steps == 8 \
			and scene._human_renderer.positions == positions
	gate.post()
	# A UI read may join the worker between physics and idle. The completed
	# snapshot must still be presented before starting the queued steps.
	var completed := scene._humans.GetRenderState()
	scene._process(STEP)
	var presented: bool = scene._human_renderer.positions == completed.positions and scene._simulation_task != -1
	scene._set_simulation_speed(0)
	return deferred and presented and scene._simulation_task == -1 and scene._queued_steps == 0 \
			and is_equal_approx(scene._humans.SimulationSeconds(), before + 12 * STEP) \
			and scene._human_renderer.positions == scene._humans.GetRenderState().positions


func _chunk_digest(world: World, bounds: Rect2i) -> PackedByteArray:
	var digest := HashingContext.new()
	digest.start(HashingContext.HASH_SHA256)
	var first := bounds.position / Layout.SIDE
	var end := bounds.end / Layout.SIDE
	for y in range(first.y, end.y):
		for x in range(first.x, end.x):
			digest.update(var_to_bytes(world.BuildChunk(Vector2i(x, y))))
	return digest.finish()
