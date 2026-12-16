extends SceneTree

# godot --fixed-fps 60 --disable-vsync --script tests/frametime.gd -- [save path]
# Use --headless for CPU-only measurements. Never write to the player's save.
const Scene = preload("res://world/world.tscn")
const WorldScene = preload("res://world/scene.gd")
const WARMUP := 120
const FRAMES := 900


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	Engine.max_fps = 0
	var scene: WorldScene = Scene.instantiate()
	root.add_child(scene)
	var args := OS.get_cmdline_user_args()
	var path := args[0] if args.size() else "user://world.kinfield"
	var save := scene._world.ReadSave(ProjectSettings.globalize_path(path))
	var bounds := scene._world.RestoreGame() if not save.is_empty() else Rect2i()
	if not bounds.has_area():
		push_error("Cannot restore snapshot: " + path)
		quit(1)
		return

	scene._present_world(bounds)
	scene._camera.position = save.camera
	scene._camera.zoom = Vector2.ONE * save.zoom
	scene._constrain_camera()
	print("Seed %s, year %d, %dx, zoom %.3f, %s" % [
		save.seed, save.year, save.speed, save.zoom, scene._humans.FamilySummary()])
	# Stream the saved view before timing steady-state play.
	while scene.is_processing():
		await process_frame
	await physics_frame
	scene._set_simulation_speed(save.speed)
	var start_time := scene._humans.SimulationSeconds()
	var start_frame := Engine.get_process_frames()
	var samples := PackedInt64Array()
	var previous := Time.get_ticks_usec()
	for frame in WARMUP + FRAMES:
		# Join before the next physics callback so slow frames cannot skip snapshots.
		await physics_frame
		scene._finish_simulation()
		var now := Time.get_ticks_usec()
		if frame >= WARMUP:
			samples.append(now - previous)
		previous = now
	var ticks := roundi((scene._humans.SimulationSeconds() - start_time) * 60)
	if ticks != (WARMUP + FRAMES) * int(save.speed) or Engine.get_process_frames() - start_frame != WARMUP + FRAMES:
		push_error("Expected one physics callback per frame. Run with --fixed-fps 60.")
		quit(1)
		return
	var total := 0
	var over_budget := 0
	for sample in samples:
		total += sample
		if sample > 1000000.0 / 60:
			over_budget += 1
	samples.sort()
	print("%d frames (ms): mean %.2f, p50 %.2f, p95 %.2f, p99 %.2f, max %.2f; >16.67 ms: %d" % [
		FRAMES, total / (1000.0 * FRAMES), samples[ceili(FRAMES * 0.50) - 1] / 1000.0,
		samples[ceili(FRAMES * 0.95) - 1] / 1000.0, samples[ceili(FRAMES * 0.99) - 1] / 1000.0,
		samples[-1] / 1000.0, over_budget])
	var humans := scene._humans
	var people := humans.GetRenderState()
	var ground := scene._animals.GetGroundRenderState()
	var birds := scene._animals.GetFlyingRenderState()
	# Exclude unused buffer capacity and process-local sprite IDs.
	var digest := hash([people.ids.slice(0, people.count), people.positions.slice(0, people.count),
		people.poses.slice(0, people.count), people.health.slice(0, people.count),
		ground.positions.slice(0, ground.count), birds.positions.slice(0, birds.count),
		humans.FamilySummary(), humans.GetVillageRenderState(), humans.GetFarmRenderState(),
		humans.GetPathRenderState(), scene._world.GetPopulationCensus()])
	print("Ticks: ", ticks, " state hash: ", digest)
	scene.free()
	quit()
