extends SceneTree

const World = preload("res://world/chunks/WorldChunks.cs")
const Catalog = preload("res://world/regions/region_catalog.gd")
const Checks = preload("res://tests/MutationChecks.cs")


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() == 1 and args[0] == "--validate-eta":
		quit(0 if Checks.new().ValidateEta() else 1)
		return
	if args.size() == 1 and args[0] in ["--validate", "--validate-magnitude"]:
		Checks.new().ValidateRates(args[0] == "--validate-magnitude")
		quit()
		return
	if args.size() not in [2, 3, 4] or args[0] not in ["0", "24", "12", "6"] or (
		args.size() >= 3 and args[2] not in ["1", "5", "10", "15", "20"]) or (
		args.size() == 4 and args[3] not in ["2", "5", "10", "20", "50"]):
		push_error("Expected: -- <denominator> <seed> [max step] [SBX eta: 2, 5, 10, 20, 50]")
		quit(1)
		return
	var catalog := Catalog.new()
	var world := World.new()
	world.ConfigureRegions(catalog.profiles, catalog.props.configuration())
	var maximum := int(args[2]) if args.size() >= 3 else 10
	var eta := int(args[3]) if args.size() == 4 else 0 # Use the study's control index.
	quit(0 if Checks.new().RunWorld(world, args[1], int(args[0]), maximum, eta) else 1)
