extends SceneTree

const World = preload("res://world/chunks/WorldChunks.cs")
const Catalog = preload("res://world/regions/region_catalog.gd")
const Checks = preload("res://tests/DiversityChecks.cs")


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() not in [2, 3, 4] or args[0] not in ["-5", "0", "5"] or (
		args.size() >= 3 and args[2] not in ["50", "60", "70", "80", "90", "100"]) or (
		args.size() == 4 and args[3] not in ["2", "3"]):
		push_error("Expected: -- <shift: -5, 0, 5> <seed> [win percent: 50..100 by 10] [contestants: 2 or 3]")
		quit(1)
		return
	var catalog := Catalog.new()
	var world := World.new()
	world.ConfigureRegions(catalog.profiles, catalog.props.configuration())
	var win_percent := int(args[2]) if args.size() >= 3 else 60
	var contestants := int(args[3]) if args.size() == 4 else 2
	quit(0 if Checks.new().Measure(world, args[1], int(args[0]), win_percent, contestants) else 1)
