extends SceneTree

const World = preload("res://world/chunks/WorldChunks.cs")
const Catalog = preload("res://world/regions/region_catalog.gd")
const Checks = preload("res://tests/AdaptationChecks.cs")


func _initialize() -> void:
	var catalog := Catalog.new()
	var seeds := OS.get_cmdline_user_args()
	var pressure := "All"
	if not seeds.is_empty() and seeds[0].begins_with("--pressure="):
		pressure = seeds[0].trim_prefix("--pressure=")
		seeds.remove_at(0)
	if seeds.is_empty():
		seeds.append("kinfield")
	for seed_text in seeds:
		var founders := []
		for enabled in [false, true]:
			var world := World.new()
			world.ConfigureRegions(catalog.profiles, catalog.props.configuration())
			world.Generate(seed_text, Vector2i(128, 128), 22)
			var humans := world.GetHumans()
			var initial := []
			for i in humans.FamilySummary().count:
				initial.append([humans.HumanPosition(i), humans.InspectFamily(i)])
			if enabled and founders != initial:
				push_error("Founder mismatch")
				quit(1)
				return
			founders = initial
			var arm := pressure if enabled else "None"
			print("Seed: %s, environment pressures: %s" % [seed_text, arm])
			if not Checks.new().Measure(world, 20, arm):
				push_error("Unknown pressure: " + arm)
				quit(1)
				return
			for group: Dictionary in humans.FamilyGenerations():
				print("G%d n=%d living=%d diversity=%.2f means=%s" % [
					group.generation + 1, group.total, group.alive, group.diversity, group.means])
	quit()
