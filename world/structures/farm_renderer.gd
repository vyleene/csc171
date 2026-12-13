extends Node2D

const WorldHumans = preload("res://world/entities/WorldHumans.cs")
const SOIL := preload("res://assets/terrain/tilled/terrain_tilled_soil.svg")
const TILLED_EDGES := preload("res://assets/terrain/tilled/terrain_edges_tilled_4x4.svg")
const WHEAT := preload("res://assets/crops/crop_wheat_4x4.svg")
const FRAME_SIZE := 16
const EDGE_INSET := 2
const RIPE_SIZE_IN_TILES := 0.50
const GROWING_SCALE := 0.64
const SOIL_WARMTH := Color("#a57951")

# Matches FarmStage in HumanFarms.cs.
enum { TILLED, GROWING, RIPE }

var _revision := -1
var _plots: Dictionary[Vector2i, Sprite2D] = {}
var _soil_atlas: ImageTexture


func clear() -> void:
	for crop in _plots.values():
		var plot: Node2D = crop.get_parent()
		remove_child(plot)
		plot.queue_free()
	_plots.clear()
	_revision = -1


func sync(world: WorldHumans, tile_size: float) -> void:
	var revision: int = world.GetFarmRevision()
	if revision == _revision:
		return
	_revision = revision
	var plots: Dictionary[Vector2i, int] = world.GetFarmRenderState()
	for tile in plots:
		var crop: Sprite2D = _plots.get(tile)
		if crop == null:
			crop = _add_plot(tile, tile_size)
		var packed := plots[tile]
		var soil := crop.get_parent().get_child(0) as Sprite2D
		soil.region_rect = _frame(packed >> 2)
		var stage := packed & 3
		var growing := stage == GROWING
		# Keep the soil visible independently of the crop sprite.
		crop.self_modulate = Color(0.72, 1, 0.60) if growing else Color.WHITE
		crop.texture = null if stage == TILLED else WHEAT
		var size_in_tiles := RIPE_SIZE_IN_TILES * (GROWING_SCALE if growing else 1.0)
		crop.scale = Vector2.ONE * (size_in_tiles * tile_size / FRAME_SIZE)


func _add_plot(tile: Vector2i, tile_size: float) -> Sprite2D:
	var plot := Node2D.new()
	plot.position = (Vector2(tile) + Vector2(0.5, 0.625)) * tile_size
	var crop := Sprite2D.new()
	crop.region_enabled = true
	crop.region_filter_clip_enabled = true
	crop.region_rect = _frame(posmod(tile.y, 4) * 4 + posmod(tile.x, 4))
	# Grow upward from the same ground anchor instead of scaling around the center.
	crop.offset.y = -FRAME_SIZE * 0.5
	var soil := Sprite2D.new()
	soil.z_index = -1 # Below Y-sorted world objects, above the streamed terrain.
	if _soil_atlas == null:
		_soil_atlas = _build_soil_atlas()
	soil.texture = _soil_atlas
	soil.region_enabled = true
	soil.region_filter_clip_enabled = true
	soil.scale = Vector2.ONE * (tile_size / FRAME_SIZE)
	soil.position.y = -tile_size * 0.125
	plot.add_child(soil)
	plot.add_child(crop)
	_plots[tile] = crop
	add_child(plot)
	return crop


func _frame(index: int) -> Rect2:
	return Rect2(Vector2(index % 4, index >> 2) * FRAME_SIZE, Vector2.ONE * FRAME_SIZE)


func _build_soil_atlas() -> ImageTexture:
	var atlas := Image.create_empty(FRAME_SIZE * 4, FRAME_SIZE * 4, false, Image.FORMAT_RGBA8)
	var soil := SOIL.get_image()
	var edges := TILLED_EDGES.get_image()
	# Mirror the upper-left corner of the isolated tile. Only exposed sides
	# use the inset edge; connected sides extend to the neighboring tile.
	for mask in 16:
		var origin := Vector2i(_frame(mask).position)
		for y in FRAME_SIZE:
			var edge_y := _edge_sample(y, mask & 1, mask & 4)
			for x in FRAME_SIZE:
				var edge_x := _edge_sample(x, mask & 8, mask & 2)
				if edge_x < 0 or edge_y < 0:
					continue
				var edge := edges.get_pixel(edge_x, edge_y)
				var color := edge if edge_x < 3 or edge_y < 3 else soil.get_pixel(x, y)
				if edge.a > 0:
					atlas.set_pixel(origin.x + x, origin.y + y, color.lerp(SOIL_WARMTH, 0.16))
	return ImageTexture.create_from_image(atlas)


func _edge_sample(pixel: int, near_connected: int, far_connected: int) -> int:
	if pixel < FRAME_SIZE / 2.0:
		return 7 if near_connected else pixel - EDGE_INSET
	return 7 if far_connected else FRAME_SIZE - 1 - EDGE_INSET - pixel
