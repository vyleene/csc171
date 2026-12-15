extends SceneTree

# After dotnet build: godot --headless --script tests/perf.gd -- [save path]
# Replay read-only; RestoreGame verifies the original population checksum.
const World = preload("res://world/chunks/WorldChunks.cs")
const Catalog = preload("res://world/regions/region_catalog.gd")

func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	var path := args[0] if args.size() else "user://world.kinfield"
	var catalog := Catalog.new()
	var world := World.new()
	world.ConfigureRegions(catalog.profiles, catalog.props.configuration())
	var save := world.ReadSave(ProjectSettings.globalize_path(path))
	if save.is_empty():
		push_error("Cannot read save: " + path)
		quit(1)
		return
	print("Replaying seed %s to year %d" % [save.seed, save.year])
	var start := Time.get_ticks_msec()
	var thread := Thread.new()
	if thread.start(world.RestoreGame) != OK:
		push_error("Could not start replay")
		quit(1)
		return
	var milestone := 5
	while thread.is_alive():
		if world.RestoreProgress() >= milestone:
			print("%d%% at %d ms" % [milestone, Time.get_ticks_msec() - start])
			milestone += 5
		OS.delay_msec(100)
	var bounds: Rect2i = thread.wait_to_finish()
	# A failed action leaves a usable simulation prefix, not a valid restore.
	# Report that prefix separately and still fail the test after timing it.
	if not bounds.has_area():
		push_error("Replay failed at %d%%. Timing partial state only." % world.RestoreProgress())
	var humans := world.GetHumans()
	print("Replay ms: ", Time.get_ticks_msec() - start, " year: ", humans.WorldYear(),
			" ", humans.FamilySummary())
	var total := 0
	for batch in 5:
		var before := Time.get_ticks_usec()
		for tick in 1200:
			world.AdvanceSimulation(1.0 / 60)
		var elapsed := Time.get_ticks_usec() - before
		total += elapsed
		print("us/tick ", elapsed / 1200.0)
	print("Mean ms/tick: ", total / 6000000.0)
	quit(0 if bounds.has_area() else 1)
