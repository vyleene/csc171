extends SceneTree

const World = preload("res://world/chunks/WorldChunks.cs")
const Catalog = preload("res://world/regions/region_catalog.gd")
const Checks = preload("res://tests/GeneticsChecks.cs")
const Profile = preload("res://ui/human_profile.tscn")


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	var path := ProjectSettings.globalize_path("res://.godot/illness-%d.save" % OS.get_process_id())
	var world := World.new()
	var catalog := Catalog.new()
	world.ConfigureRegions(catalog.profiles, catalog.props.configuration())
	world.Generate("kinfield", Vector2i(128, 128), 22)
	Checks.new().SeedIllness(world.GetHumans())
	var person: Dictionary = world.GetHumans().InspectHuman(0)
	var profile := Profile.instantiate()
	root.add_child(profile)
	profile.display(person)
	var label: Label = profile.get_node("%HealthStatus")
	var passed: bool = label.is_visible_in_tree() and "Fever" in label.text and "Infected wound" in label.text \
			and "Cancer" in label.text and "6.00 years remaining" in label.tooltip_text \
			and "Hypothermia 75%" in label.text \
			and "Immune: Cold 103s" in label.text and "Contagious" in label.tooltip_text \
			and world.SaveGame(path, Vector2.ZERO, 1.0, 1, false, -1) \
			and not world.ReadSave(path).is_empty() and world.RestoreGame().has_area() \
			and world.GetHumans().InspectVitals(0) == person.vitals
	if FileAccess.file_exists(path):
		DirAccess.remove_absolute(path)
	if passed:
		print("Illness profile and snapshot checks passed.")
	else:
		push_error("Illness profile or snapshot failed: " + label.text)
	quit(0 if passed else 1)
