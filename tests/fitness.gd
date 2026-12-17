extends SceneTree

const World = preload("res://world/chunks/WorldChunks.cs")
const Catalog = preload("res://world/regions/region_catalog.gd")
const Checks = preload("res://tests/FitnessChecks.cs")


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 2:
		push_error("Expected: -- <fitness arm> <world seed>")
		quit(1)
		return
	var catalog := Catalog.new()
	var world := World.new()
	world.ConfigureRegions(catalog.profiles, catalog.props.configuration())
	quit(0 if Checks.new().Measure(world, args[1], args[0]) else 1)
