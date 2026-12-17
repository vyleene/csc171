extends SceneTree

const World = preload("res://world/chunks/WorldChunks.cs")
const Catalog = preload("res://world/regions/region_catalog.gd")
const Checks = preload("res://tests/GeneticsChecks.cs")
const STEPS_PER_YEAR := 36 * 30


func _initialize() -> void:
	var catalog := Catalog.new()
	var seeds := OS.get_cmdline_user_args()
	var sbx := not seeds.has("--uniform")
	if not sbx:
		seeds.remove_at(seeds.find("--uniform"))
	elif seeds.has("--sbx"):
		seeds.remove_at(seeds.find("--sbx"))
	print("Crossover: ", "bounded SBX (gameplay default)" if sbx else "uniform")
	if seeds.is_empty():
		seeds = PackedStringArray(["kinfield", "cross-02", "cross-03"])
	for seed_text in seeds:
		var world := World.new()
		world.ConfigureRegions(catalog.profiles, catalog.props.configuration())
		world.Generate(seed_text, Vector2i(128, 128), 22)
		if not sbx:
			Checks.new().EnableUniform(world.GetHumans())
		for year in range(0, 251, 25):
			if year > 0:
				world.AdvanceSteps(1.0 / 30, 25 * STEPS_PER_YEAR)
			_report(world.GetHumans(), seed_text, year)
	quit()


func _report(humans, seed_text: String, year: int) -> void:
	var summary: Dictionary = humans.FamilySummary()
	var fitness := 0.0
	var child_traits := 0
	var novel := 0
	var distinct := {}
	for i in summary.count:
		var vitals: Dictionary = humans.InspectVitals(i)
		if not vitals.is_empty():
			fitness += vitals.fitness
		var family: Dictionary = humans.InspectFamily(i)
		if family.origin != "Birth":
			continue
		for trait_name in family.traits:
			child_traits += 1
			distinct[trait_name] = true
			if family.comparisons[trait_name] == "Newly expressed":
				novel += 1
	var cohorts := []
	for group: Dictionary in humans.FamilyGenerations():
		cohorts.append("G%d:%d/%.4f" % [group.generation + 1, group.total, group.diversity])
	print(seed_text, " year=", year, " living=", summary.alive, " births=", summary.births,
		" fitness=", "%.6f" % (fitness / summary.alive) if summary.alive else "NA",
		" trait_instances=", child_traits, " unique=", distinct.size(), " novel=", novel,
		" cohorts=", cohorts)
