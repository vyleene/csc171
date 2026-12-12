extends SceneTree

const Catalog = preload("res://world/regions/region_catalog.gd")
const Chunks = preload("res://world/chunks/WorldChunks.cs")
const Props = preload("res://world/regions/prop_catalog.gd")
const MINERALS := ["Iron", "Copper", "Gold", "Diamond"]


func _initialize() -> void:
	var catalog := Catalog.new()
	var world := Chunks.new()
	world.ConfigureRegions(catalog.profiles, catalog.props.configuration())
	var near := 0
	var far := 0
	var near_ore := 0
	var far_ore := 0
	var kinds := {}
	for seed_text in ["kinfield", "uplands", "meadow"]:
		world.Generate(seed_text, Vector2i(256, 256))
		var foothills := {}
		var land := {}
		var deposits := {}
		for y in range(-8, 8):
			for x in range(-8, 8):
				var chunk := Vector2i(x, y)
				var data: Dictionary = world.BuildSimplifiedChunk(chunk)
				var types: PackedByteArray = data.region_types
				for i in types.size():
					var cell := chunk * 16 + Vector2i(i % 16, i / 16)
					if types[i] == 8:
						for dy in range(-7, 8):
							for dx in range(-7, 8):
								foothills[cell + Vector2i(dx, dy)] = true
					elif types[i] < 4:
						land[cell] = true
				var simple := ore_frames(data.props)
				assert(simple == ore_frames(world.BuildChunkProps(chunk, true)))
				for i: int in simple:
					var cell := chunk * 16 + Vector2i(i % 16, i / 16)
					var mineral: String = world.GetOreAt(cell)
					assert(land.has(cell) and mineral == MINERALS[int(simple[i]) >> 2])
					deposits[cell] = mineral
					kinds[mineral] = true
		for cell in land:
			if foothills.has(cell):
				near += 1
				near_ore += int(deposits.has(cell))
			else:
				far += 1
				far_ore += int(deposits.has(cell))
		assert(not deposits.is_empty())
		var site: Vector2i = deposits.keys()[0]
		var mined: String = world.TakeOre(site)
		assert(mined == deposits[site])
		assert(world.TakeOre(site).is_empty() and world.GetOreAt(site).is_empty())
		var changed := Vector2i((Vector2(site) / 16).floor())
		assert(world.TakeChangedPropChunks().has(changed))
		var local := site - changed * 16
		assert(not ore_frames(world.BuildChunkProps(changed, true)).has(local.y * 16 + local.x))
		world.Generate(seed_text, Vector2i(256, 256))
		for cell in deposits:
			assert(world.GetOreAt(cell) == deposits[cell])
	print("Foothill ore ", near_ore, "/", near, "   Other ore ", far_ore, "/", far, "   ", kinds)
	assert(kinds.size() == 4 and far_ore > 0 and near_ore * far > far_ore * near)
	quit()


func ore_frames(plan: PackedFloat32Array) -> Dictionary:
	var frames := {}
	for i in range(0, plan.size(), 9):
		if int(plan[i + 1]) == Props.Kind.ORE:
			frames[int(plan[i])] = int(plan[i + 4])
	return frames
