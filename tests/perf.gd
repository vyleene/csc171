extends SceneTree

# After dotnet build: godot --headless --script tests/perf.gd -- [save path]
# Read-only snapshot load and simulation benchmark.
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
	print("Loading seed %s at year %d" % [save.seed, save.year])
	var start := Time.get_ticks_msec()
	var thread := Thread.new()
	if thread.start(world.RestoreGame) != OK:
		push_error("Could not start restore")
		quit(1)
		return
	var milestone := 5
	while thread.is_alive():
		if world.RestoreProgress() >= milestone:
			print("%d%% at %d ms" % [milestone, Time.get_ticks_msec() - start])
			milestone += 5
		OS.delay_msec(100)
	var bounds: Rect2i = thread.wait_to_finish()
	if not bounds.has_area():
		push_error("Restore failed at %d%%." % world.RestoreProgress())
		quit(1)
		return
	var humans := world.GetHumans()
	print("Restore ms: ", Time.get_ticks_msec() - start, " year: ", humans.WorldYear(),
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
	quit(0)
