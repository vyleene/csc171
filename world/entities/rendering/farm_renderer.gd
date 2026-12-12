extends Node2D

const WorldHumans = preload("res://world/entities/WorldHumans.cs")
const SOIL := preload("res://assets/terrain/tilled/terrain_tilled_soil.svg")
const WHEAT := preload("res://assets/crops/crop_wheat_4x4.svg")
const FRAME_SIZE := 16

# Matches FarmStage in HumanFarms.cs.
enum { TILLED, GROWING, RIPE }

var _revision := -1
var _plots: Dictionary[Vector2i, Sprite2D] = {}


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
	var stages: Dictionary[Vector2i, int] = world.GetFarmRenderState()
	for tile in stages:
		var crop: Sprite2D = _plots.get(tile)
		if crop == null:
			crop = _add_plot(tile, tile_size)
		var stage := stages[tile]
		var growing := stage == GROWING
		# Keep the soil visible independently of the crop sprite.
		crop.self_modulate = Color(0.58, 1, 0.50) if growing else Color.WHITE
		crop.texture = null if stage == TILLED else WHEAT
		crop.scale = Vector2.ONE * (tile_size / FRAME_SIZE) * (0.55 if growing else 1.0)


func _add_plot(tile: Vector2i, tile_size: float) -> Sprite2D:
	var frame := Vector2(posmod(tile.x, 4), posmod(tile.y, 4)) * FRAME_SIZE
	var plot := Node2D.new()
	plot.position = (Vector2(tile) + Vector2(0.5, 0.625)) * tile_size
	var crop := Sprite2D.new()
	crop.region_enabled = true
	crop.region_rect = Rect2(frame, Vector2.ONE * FRAME_SIZE)
	crop.offset.y = -3.0
	var soil := Sprite2D.new()
	soil.z_index = -1 # Below Y-sorted world objects, above the streamed terrain.
	soil.texture = SOIL
	soil.region_enabled = true
	soil.region_rect = crop.region_rect
	soil.scale = Vector2.ONE * (tile_size / FRAME_SIZE)
	soil.position.y = -tile_size * 0.125
	plot.add_child(soil)
	plot.add_child(crop)
	_plots[tile] = crop
	add_child(plot)
	return crop
