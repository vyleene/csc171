extends SceneTree

const World = preload("res://world/chunks/WorldChunks.cs")
const Catalog = preload("res://world/regions/region_catalog.gd")
const Checks = preload("res://tests/GeneticsChecks.cs")
const Profile = preload("res://ui/human_profile.gd")


func _initialize() -> void:
	var path := ProjectSettings.globalize_path("res://.godot/genetics-%d.save" % OS.get_process_id())
	var include_candidates := OS.get_cmdline_user_args().has("--candidates")
	var passed: bool = Checks.new().Run(include_candidates) and _check(path)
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
	var baseline: Dictionary = humans.EvolutionPopulation()
	if baseline.alive != 22 or baseline.counts.size() != founder.catalog.size() or baseline.counts != baseline.founders.counts:
		return false
	var empty := {"alive": 0, "founders": baseline}
	if Profile.prevalence(empty, "Example") != "No data" or Profile.prevalence_change(empty, "Example") != "":
		return false
	var example := {"alive": 156, "counts": {"Example": 24}, "founders": {"alive": 22, "counts": {"Example": 2}}}
	if Profile.prevalence_change(example, "Example") != "+6.29":
		return false
	if founder.vitals.efficiency != 0.5 or not _valid_profile(founder):
		return false
	const YEARS := 20
	world.AdvanceSteps(1.0 / 30, YEARS * 1080)
	var family: Dictionary = humans.FamilySummary()
	var history: Array = humans.EvolutionHistory()
	if history.size() != YEARS + 1 or history.size() != humans.WorldYear() or history[0] != baseline.founders:
		return false
	for i in history.size():
		if history[i].year != i + 1:
			return false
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
		var mother: Dictionary = humans.InspectFamily(record.parents[0].index).traits
		var father: Dictionary = humans.InspectFamily(record.parents[1].index).traits
		for trait_name: String in person.catalog:
			var parental := mother.has(trait_name) or father.has(trait_name)
			var expressed: bool = person.traits.has(trait_name)
			if record.comparisons.has(trait_name) != (parental or expressed):
				return false
			if expressed and not parental and record.comparisons[trait_name] != "Newly expressed":
				return false
			if parental and not expressed and not "child:" in record.comparisons[trait_name]:
				return false
		if not record.has("sbx_scores") or record.sbx_scores.size() != 12:
			return false
		# Reconstruct the pre-budget chromosome from the actual crossover draws.
		var adjustments: Array[int] = []
		for i in 12:
			var key: String = person.scores.keys()[i]
			var before: int = record.sbx_scores[i]
			if person.changes.get(key, {}).get("before", person.scores[key]) != before:
				return false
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
	var annual: float = adult.vitals.net_value / (YEARS + 1.0) # One neutral prior year.
	if not is_equal_approx(adult.vitals.efficiency, 0.5 + 0.5 * annual / (4 + absf(annual))):
		return false
	var child: Dictionary = humans.InspectFamily(family.latest)
	var lineages: Dictionary = humans.EvolutionLineages()
	if lineages.births != family.births or lineages.origins.size() != 22:
		return false
	var slots := 0
	for origin: Dictionary in lineages.origins:
		slots += origin.positions
	if slots != 12 * family.alive:
		return false
	if not world.SaveGame(path, Vector2.ZERO, 1.0, 1, true, -1) or world.ReadSave(path).is_empty():
		return false
	if not world.RestoreGame().has_area():
		return false
	humans = world.GetHumans()
	if humans.EvolutionHistory() != history or humans.EvolutionLineages() != lineages:
		return false
	if humans.InspectVitals(0) != adult.vitals or humans.InspectFamily(family.latest) != child:
		return false
	var target := world.PlacementTarget(-1, Vector2i.ZERO)
	if not target.has("tile") or not world.TryPlaceEntity(-1, target.tile):
		return false
	var current: Dictionary = humans.EvolutionPopulation()
	var after: Dictionary = humans.EvolutionLineages()
	var placed: Dictionary = after.origins.back()
	if after.origins.size() != 23 or placed.origin != "Placement" or placed.positions != 12 or placed.descendants:
		return false
	if current.alive != family.alive + 1 or current.founders != baseline.founders or humans.EvolutionHistory() != history:
		return false
	if humans.FamilyGenerations()[0].total != 23 or not _valid_profile(humans.InspectHuman(family.count)):
		return false
	world.AdvanceSteps(1.0 / 30, 1080)
	if humans.EvolutionHistory().size() != humans.WorldYear() or humans.WorldYear() <= history.size():
		return false
	# Archive both ends of a real parent link, then reload and keep simulating.
	var parent_index: int = child.parents[0].index
	for index in [parent_index, family.latest]:
		Checks.new().AgeToLimit(humans, index)
	world.AdvanceSteps(1.0 / 30, 1)
	var archived: Dictionary = humans.InspectFamilyMember(family.latest)
	var parent: Dictionary = humans.InspectFamily(parent_index)
	if not archived.vitals.dead or archived.vitals.cause != "Old age" or not parent.dead \
			or archived.vitals.birth_date == "Unknown" or archived.vitals.death_date == "Unknown" \
			or not parent.partner_indices.has(child.parents[1].index):
		return false
	if not world.SaveGame(path, Vector2.ZERO, 1.0, 1, true, -1) or world.ReadSave(path).is_empty() \
			or not world.RestoreGame().has_area():
		return false
	humans = world.GetHumans()
	if humans.InspectFamily(parent_index) != parent or not humans.InspectHuman(family.latest).is_empty():
		return false
	world.AdvanceSteps(1.0 / 30, 120)
	return humans.InspectFamilyMember(family.latest) == archived and humans.InspectVitals(parent_index).is_empty()


func _valid_profile(person: Dictionary) -> bool:
	if person.scores.size() != 12:
		return false
	var total := 0
	for score: int in person.scores.values():
		if score < 0 or score > 100:
			return false
		total += score
	if total != 600:
		return false
	var counts := {"Physical": 0, "Mental": 0, "Personality": 0, "Social": 0}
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
		if Profile.trait_icon(entry.icon).get_size() != Vector2(24, 24):
			return false
	for count in counts.values():
		if count != 16:
			return false
	var v: Dictionary = person.vitals
	var years := 65.0 + 0.35 * float(person.scores.Vitality) + 0.15 * float(person.scores.Endurance)
	years += 5.0 if person.traits.has("Long-Lived") else (-5.0 if person.traits.has("Short-Lived") else 0.0)
	if not is_equal_approx(v.lifespan, years) or not is_equal_approx(v.elder_age, years * 2.0 / 3.0):
		return false
	var condition := pow(v.hp / person.max_hp * v.satiety * v.energy, 1.0 / 3.0)
	# The profile shows completed years; fitness uses fractional age.
	var expected: float = 0.4 * v.age / 90.0 + 0.4 * v.efficiency + 0.2 * condition
	return v.fitness >= expected - 0.00001 and v.fitness <= expected + 0.4 / 90.0
