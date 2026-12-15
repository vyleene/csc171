extends SceneTree

const World = preload("res://world/chunks/WorldChunks.cs")
const Catalog = preload("res://world/regions/region_catalog.gd")
const Checks = preload("res://tests/GeneticsChecks.cs")


func _initialize() -> void:
	var path := ProjectSettings.globalize_path("res://.godot/genetics-%d.save" % OS.get_process_id())
	var passed: bool = Checks.new().Run() and _check(path)
	if FileAccess.file_exists(path):
		DirAccess.remove_absolute(path)
	if passed:
		print("Chromosome, trait, fitness and inheritance checks passed.")
	else:
		push_error("Genetics check failed.")
	quit(0 if passed else 1)


func _check(path: String) -> bool:
	var world := World.new()
	var catalog := Catalog.new()
	world.ConfigureRegions(catalog.profiles, catalog.props.configuration())
	world.Generate("kinfield", Vector2i(128, 128), 22)
	var humans := world.GetHumans()
	var founder: Dictionary = humans.InspectHuman(0)
	if founder.vitals.efficiency != 0.5 or not _valid_profile(founder):
		return false
	world.SendSupplies()
	world.AdvanceSteps(1.0 / 30, 10800)
	var family: Dictionary = humans.FamilySummary()
	var groups: Array = humans.FamilyGenerations()
	if family.births == 0 or groups.size() < 2 or groups[0].diversity <= 0:
		return false
	var mutations := 0
	for index in family.count:
		var person: Dictionary = humans.InspectHuman(index)
		if person.is_empty():
			continue
		if not _valid_profile(person):
			return false
		var record: Dictionary = humans.InspectFamily(index)
		if record.parents.is_empty():
			continue
		# Reconstruct the pre-budget chromosome from the actual crossover draws.
		var adjustments: Array[int] = []
		for i in 12:
			var key: String = person.scores.keys()[i]
			var parent: int = (record.father_mask >> i) & 1
			var before: int = record.parents[parent].scores[key]
			var step: int = record.steps[i]
			if absi(step) > 10 or (step != 0) != bool(record.mutation_mask & (1 << i)):
				return false
			if step != 0:
				mutations += 1
			adjustments.append(person.scores[key] - clampi(before + step, 0, 100))
		if adjustments.min() < 0 and adjustments.max() > 0:
			return false
	var adult: Dictionary = humans.InspectHuman(0)
	if mutations == 0 or adult.scores != founder.scores or adult.vitals.net_value == 0:
		return false
	var annual: float = adult.vitals.net_value / 11.0 # Ten observed years plus one neutral year.
	if not is_equal_approx(adult.vitals.efficiency, 0.5 + 0.5 * annual / (4 + absf(annual))):
		return false
	var child: Dictionary = humans.InspectFamily(family.latest)
	if not world.SaveGame(path, Vector2.ZERO, 1.0, 1, true, -1) or world.ReadSave(path).is_empty():
		return false
	if not world.RestoreGame().has_area():
		return false
	humans = world.GetHumans()
	if humans.InspectVitals(0) != adult.vitals or humans.InspectFamily(family.latest) != child:
		return false
	var target := world.PlacementTarget(-1, Vector2i.ZERO)
	if not target.has("tile") or not world.TryPlaceEntity(-1, target.tile):
		return false
	return _valid_profile(humans.InspectHuman(family.count))


func _valid_profile(person: Dictionary) -> bool:
	if person.scores.size() != 12 or person.catalog.size() != 32:
		return false
	var total := 0
	for score: int in person.scores.values():
		if score < 0 or score > 100:
			return false
		total += score
	if total != 600:
		return false
	var counts := {"Physical": 0, "Mental": 0, "Personality": 0}
	for key: String in person.catalog:
		var entry: Dictionary = person.catalog[key]
		if not counts.has(entry.category):
			return false
		counts[entry.category] += 1
		var matches := true
		for clause in entry.rule.split(" and "):
			var parts: PackedStringArray = clause.split(" ")
			var score: int = person.scores[parts[0]]
			var threshold := int(parts[2])
			matches = matches and (score >= threshold if parts[1] == ">=" else score <= threshold)
		if matches != person.traits.has(key) or (matches and person.traits.has(entry.opposite)):
			return false
	if counts != {"Physical": 10, "Mental": 10, "Personality": 12}:
		return false
	var v: Dictionary = person.vitals
	var condition := pow(v.hp / person.max_hp * v.satiety * v.energy, 1.0 / 3.0)
	# The profile shows completed years; fitness uses fractional age.
	var expected: float = 0.4 * v.age / 90.0 + 0.4 * v.efficiency + 0.2 * condition
	return v.fitness >= expected - 0.00001 and v.fitness <= expected + 0.4 / 90.0
