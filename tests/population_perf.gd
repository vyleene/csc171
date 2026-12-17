extends SceneTree

# Headless 4x simulation benchmark. Does not read or replace the player's save.
const World = preload("res://world/chunks/WorldChunks.cs")
const Catalog = preload("res://world/regions/region_catalog.gd")


func _initialize() -> void:
	var world := World.new()
	var catalog := Catalog.new()
	world.ConfigureRegions(catalog.profiles, catalog.props.configuration())
	world.Generate("kinfield", Vector2i(128, 128), 22)
	var count := 22
	for y in range(-16, 17):
		for x in range(-16, 17):
			if count < 350 and world.TryPlaceEntity(-1, Vector2i(x, y)):
				count += 1
	if count != 350:
		push_error("Could not place the benchmark population.")
		quit(1)
		return
	var frames := PackedInt64Array()
	var total := 0
	for frame in 750:
		var start := Time.get_ticks_usec()
		world.AdvanceSteps(1.0 / 60, 4)
		var elapsed := Time.get_ticks_usec() - start
		total += elapsed
		frames.append(elapsed)
	frames.sort()
	print("350 humans, 4x simulation ms/frame: mean %.2f, p95 %.2f, p99 %.2f, max %.2f" % [
		total / 750000.0, frames[712] / 1000.0, frames[742] / 1000.0, frames[-1] / 1000.0])
	var humans := world.GetHumans()
	var positions := hash(humans.GetRenderState().positions)
	print(humans.FamilySummary(), " positions: ", positions)
	# Serial genetics baseline (DOTNET_PROCESSOR_COUNT=1), same seed and placements.
	if positions != 4026959013:
		push_error("Population positions differ from the serial baseline.")
		quit(1)
		return
	# The first roads appear in the batch ending at tick 8104.
	# Time its four-step batch separately from the original 750-frame sample.
	world.AdvanceSteps(1.0 / 60, 8100 - 750 * 4)
	var hub_start := Time.get_ticks_usec()
	world.AdvanceSteps(1.0 / 60, 4)
	print("Town hall opening ms/batch: %.2f" % ((Time.get_ticks_usec() - hub_start) / 1000.0))
	# Check both masks against the same serial run.
	if hash(humans.GetPathRenderState()) != 4038751730 or hash(humans.GetFarmRenderState()) != 4085353698:
		push_error("Town hall roads or farm gates differ from the serial layout.")
		quit(1)
		return
	quit()
