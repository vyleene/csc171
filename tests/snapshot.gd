extends SceneTree

const World = preload("res://world/chunks/WorldChunks.cs")
const Catalog = preload("res://world/regions/region_catalog.gd")
const STEP := 1.0 / 60
var catalog := Catalog.new()


func _initialize() -> void:
	var path := ProjectSettings.globalize_path("res://.godot/snapshot-%d.save" % OS.get_process_id())
	var passed := _check(path)
	if FileAccess.file_exists(path):
		DirAccess.remove_absolute(path)
	if passed:
		print("Snapshot and continuation checks passed.")
	else:
		push_error("Snapshot check failed.")
	quit(0 if passed else 1)


func _world() -> World:
	var world := World.new()
	world.ConfigureRegions(catalog.profiles, catalog.props.configuration())
	return world


func _check(path: String) -> bool:
	var original := _world()
	var bounds := original.Generate("kinfield", Vector2i(128, 128), 22)
	# A save before the first tick must not initialize or advance the simulation.
	if not original.SaveGame(path, Vector2.ZERO, 1.0, 1, false, -1):
		return false
	var fresh := _world()
	if fresh.ReadSave(path).is_empty() or fresh.RestoreGame() != bounds:
		return false
	if fresh.GetHumans().SimulationSeconds() != 0.0 or not _same_state(original, fresh):
		return false
	original.SendSupplies()
	original.AdvanceSteps(STEP, 12000)
	# Mining is not a placement or a supply delivery. The actual edited map must survive.
	var ore := _find_ore(original, bounds)
	if not bounds.has_point(ore) or original.TakeOre(ore).is_empty():
		return false
	var camera := Vector2(45.5, -88.25)
	if not original.SaveGame(path, camera, 1.25, 4, true, 3):
		return false
	var loaded := _world()
	var info := loaded.ReadSave(path)
	if info.is_empty() or info.camera != camera or info.zoom != 1.25 or info.speed != 4 \
			or not info.paused or info.following != 3:
		return false
	loaded.CancelRestore()
	if loaded.RestoreGame().has_area() or loaded.ReadSave(path).is_empty():
		return false
	if loaded.RestoreGame() != bounds or loaded.RestoreProgress() != 100 or not loaded.GetOreAt(ore).is_empty():
		return false
	var target := original.PlacementTarget(-1, Vector2i.ZERO)
	if not target.has("tile") or not original.TryPlaceEntity(-1, target.tile) or not loaded.TryPlaceEntity(-1, target.tile):
		return false
	for ticks in [0, 1, 120, 2400]:
		original.AdvanceSteps(STEP, ticks)
		loaded.AdvanceSteps(STEP, ticks)
		if not _same_state(original, loaded):
			push_error("Diverged after %d additional ticks" % ticks)
			return false
	if not loaded.SaveGame(path, camera, 1.25, 2, false, -1):
		return false
	var other := _world()
	if other.ReadSave(path).is_empty() or other.RestoreGame() != bounds or not _same_state(original, other):
		return false
	var file := FileAccess.open(path, FileAccess.READ_WRITE)
	file.seek_end(-1)
	var last := file.get_8()
	file.seek_end(-1)
	file.store_8(last ^ 1)
	file.close()
	return other.ReadSave(path).is_empty() and not other.RestoreGame().has_area()


func _find_ore(world: World, bounds: Rect2i) -> Vector2i:
	for y in range(bounds.position.y, bounds.end.y):
		for x in range(bounds.position.x, bounds.end.x):
			if not world.GetOreAt(Vector2i(x, y)).is_empty():
				return Vector2i(x, y)
	return bounds.end


# Render buffers grow geometrically; unused slots are not simulation state.
func _positions(batch: Dictionary) -> PackedVector2Array:
	return batch.positions.slice(0, batch.count)


func _same_state(a: World, b: World) -> bool:
	var first := a.GetHumans()
	var second := b.GetHumans()
	return first.SimulationSeconds() == second.SimulationSeconds() \
			and _positions(first.GetRenderState()) == _positions(second.GetRenderState()) \
			and first.InspectVitals(0) == second.InspectVitals(0) \
			and first.FamilySummary() == second.FamilySummary() \
			and first.GetVillageRenderState() == second.GetVillageRenderState() \
			and first.GetFarmRenderState() == second.GetFarmRenderState() \
			and first.GetPathRenderState() == second.GetPathRenderState() \
			and _positions(a.GetAnimals().GetGroundRenderState()) == _positions(b.GetAnimals().GetGroundRenderState()) \
			and _positions(a.GetAnimals().GetFlyingRenderState()) == _positions(b.GetAnimals().GetFlyingRenderState()) \
			and a.GetPopulationCensus() == b.GetPopulationCensus() and a.JourneyProgress() == b.JourneyProgress()
