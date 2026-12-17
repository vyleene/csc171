extends SceneTree

# godot --headless --script tests/field_trial.gd -- 2282445362 150
func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	var seed_text := args[0] if args.size() else "2282445362"
	var years := maxi(1, int(args[1])) if args.size() > 1 else 150
	var world := preload("res://world/chunks/WorldChunks.cs").new()
	var catalog := preload("res://world/regions/region_catalog.gd").new()
	world.ConfigureRegions(catalog.profiles, catalog.props.configuration())
	world.Generate(seed_text, Vector2i(256, 256), 22)
	var trial := preload("res://tests/FieldTrial.cs").new()
	if args.has("--health"):
		print("Seed ", seed_text, " | 256x256 | 22 founders | 60 Hz | health sampled every 0.5s")
		trial.RunHealth(world, years)
	else:
		print("Seed ", seed_text, " | cumulative successful / resolved actions")
		trial.Run(world, years)
	quit(0 if world.GetHumans().WorldYear() == years else 1)
