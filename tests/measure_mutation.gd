extends SceneTree

# Validate a matched block before publishing its year-250 summaries.
func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	var mode := "mutation"
	if args.size() and args[0] in ["--magnitude", "--eta", "--confirm"]:
		mode = args[0].trim_prefix("--")
		args.remove_at(0)
	var first := int(args[0]) if args.size() else (11 if mode == "confirm" else 1)
	var last := int(args[1]) if args.size() > 1 else (20 if mode == "confirm" else 10)
	# Each configuration is [filename suffix, mutation denominator, step cap, SBX index].
	var settings := []
	match mode:
		"confirm":
			for eta in [10, 2]:
				for cap in [10, 20]:
					settings.append(["%d-%d" % [eta, cap], 12, cap, eta])
		"eta":
			for eta in [10, 2, 5, 20, 50]:
				settings.append([str(eta), 12, 10, eta])
		"magnitude":
			for cap in [10, 1, 5, 15, 20]:
				settings.append([str(cap), 12, cap, 10])
		_:
			for denominator in [12, 0, 24, 6]:
				settings.append([str(denominator), denominator, 10, 10])
	for i in range(first, last + 1):
		var seed_name := "ga-%02d" % i
		var founders := []
		for setting in settings:
			var path := "res://.godot/%s-%s-%s.log" % [mode, setting[0], seed_name]
			var summary := _measure(path, seed_name, setting[1], founders, setting[2], setting[3])
			if summary.is_empty():
				push_error("Missing or inconsistent mutation records: " + path)
				quit(1)
				return
			print("Summary ", JSON.stringify(summary, "", true, true))
	quit()


func _measure(path: String, seed_name: String, denominator: int, founders: Array, maximum: int, eta: int) -> Dictionary:
	var file := FileAccess.open(path, FileAccess.READ)
	if not file:
		return {}
	var year := 0
	var checks := 0
	var births := 0
	var deaths := 0
	var late := 0.0
	var samples := 0
	var extinct := 0
	var initial := false
	var pedigree := false
	var annual: Dictionary
	var checkpoint: Dictionary
	var sizes := []
	var diversity := []
	while not file.eof_reached():
		var line := file.get_line()
		if line.begins_with("Initial "):
			var header: Dictionary = JSON.parse_string(line.substr(8))
			if initial or header.seed != seed_name or header.denominator != denominator \
					or header.get("maxStep", 10) != maximum or header.get("eta", 10) != eta \
					or header.founders.size() != 22 or header.traits.size() != 64:
				return {}
			initial = true
			if founders.is_empty():
				founders.append_array(header.founders)
			if founders != header.founders:
				return {}
		elif line.begins_with("Year "):
			annual = JSON.parse_string(line.substr(5))
			year += 1
			if annual.year != year or annual.alive != 22 + annual.births - annual.deaths \
					or annual.births < births or annual.deaths < deaths or annual.carriers.size() != 64:
				return {}
			births = int(annual.births)
			deaths = int(annual.deaths)
			for count in annual.carriers:
				if count < 0 or count > annual.alive:
					return {}
			if annual.alive == 0:
				if not extinct:
					extinct = year
			elif extinct or annual.fitness == null or annual.fitness < 0 or annual.fitness > 1:
				return {}
			elif year >= 150:
				late += annual.fitness
				samples += 1
		elif line.begins_with("Checkpoint "):
			checkpoint = JSON.parse_string(line.substr(11))
			checks += 1
			var counts: Dictionary = checkpoint.counts
			if counts.has("AbsoluteStep") and (counts.AbsoluteStep < counts.Attempts \
					or counts.AbsoluteStep > maximum * counts.Attempts \
					or counts.AbsoluteAfterClip > counts.AbsoluteStep):
				return {}
			if checkpoint.year != year or year != 25 * checks or counts.Attempts > 12 * births \
					or counts.Changed > counts.Attempts or counts.Clipped > counts.Attempts \
					or (denominator == 0 and counts.Attempts != 0):
				return {}
			sizes.clear()
			diversity.clear()
			var total := 0
			for cohort in checkpoint.cohorts:
				if cohort.generation != sizes.size() + 1 or cohort.size <= 0:
					return {}
				total += int(cohort.size)
				sizes.append(cohort.size)
				diversity.append(cohort.diversity)
			if total != 22 + births:
				return {}
		elif line.begins_with("Parents "):
			var links: Array = JSON.parse_string(line.substr(8))
			if pedigree or year != 150 or links.size() != births:
				return {}
			for j in links.size():
				var link: Array = links[j]
				if link[0] != 22 + j or link[1] >= link[0] or link[2] >= link[0] or link[1] == link[2]:
					return {}
			pedigree = true
	if not initial or not pedigree or year != 250 or checks != 10:
		return {}
	return {
		"seed": seed_name, "denom": denominator, "maximum": maximum, "eta": eta, "extinct": extinct,
		"alive": annual.alive, "births": births, "fitness": annual.fitness,
		"late": late / samples if samples else null, "net": checkpoint.net,
		"novel": checkpoint.novel, "counts": checkpoint.counts, "carriers": annual.carriers,
		"sizes": sizes, "diversity": diversity
	}
