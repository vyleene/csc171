extends SceneTree

# After dotnet build: godot --headless --script tests/founders.gd
const World = preload("res://world/chunks/WorldChunks.cs")
const Catalog = preload("res://world/regions/region_catalog.gd")


func _initialize() -> void:
	var path := ProjectSettings.globalize_path("res://.godot/founders-%d.save" % OS.get_process_id())
	var catalog := Catalog.new()
	var world := World.new()
	world.ConfigureRegions(catalog.profiles, catalog.props.configuration())
	var passed := _check_party(world, path, 8) and _check_party(world, path, 22)
	if FileAccess.file_exists(path):
		DirAccess.remove_absolute(path)
	if passed:
		print("Starting party and snapshot checks passed.")
	else:
		push_error("Starting party, generation tracking or save snapshot failed.")
	quit(0 if passed else 1)


func _check_party(world: World, path: String, founders: int) -> bool:
	var bounds := world.Generate("kinfield", Vector2i(128, 128), founders)
	if world.GetHumans().FamilySummary().alive != founders:
		return false
	for tick in 600:
		world.AdvanceSimulation(1.0 / 30)
	var family: Dictionary = world.GetHumans().FamilySummary()
	if family.depth != 0:
		return false
	if not world.SaveGame(path, Vector2.ZERO, 1.0, 1, true, -1) or world.ReadSave(path).is_empty():
		return false
	return world.RestoreGame() == bounds and world.GetHumans().FamilySummary() == family
