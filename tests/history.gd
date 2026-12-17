extends SceneTree

const World = preload("res://world/chunks/WorldChunks.cs")
const Catalog = preload("res://world/regions/region_catalog.gd")
const Checks = preload("res://tests/HistoryChecks.cs")


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 3:
		push_error("Expected: -- <condition> <efficiency> <seed>")
		quit(1)
		return
	var catalog := Catalog.new()
	var world := World.new()
	world.ConfigureRegions(catalog.profiles, catalog.props.configuration())
	quit(0 if Checks.new().Measure(world, args[2], args[0], args[1]) else 1)
