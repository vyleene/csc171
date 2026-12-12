extends Node2D

const WorldHumans = preload("res://world/entities/WorldHumans.cs")
const PATH := preload("res://assets/terrain/forest/path/terrain_path_forest_4x4.svg")
const FRAME_SIZE := 16
const HALF_WIDTH := 4.0
const DIRT := Color("#9b7452")
const PATH_EDGE := Color("#795b40")
# North, east, south, west connection bits mapped to the path sheet.
const FRAME_FOR_MASK := [0, 2, 3, 10, 1, 6, 8, 14, 4, 11, 5, 13, 9, 15, 12, 7]

var _revision := -1
var _tiles: Dictionary[Vector2i, Sprite2D] = {}
var _trail_atlas: ImageTexture


func clear() -> void:
	for sprite in _tiles.values():
		remove_child(sprite)
		sprite.queue_free()
	_tiles.clear()
	_revision = -1


func sync(world: WorldHumans, tile_size: float) -> void:
	var revision := world.GetPathRevision()
	if revision == _revision:
		return
	_revision = revision
	var paths: Dictionary[Vector2i, int] = world.GetPathRenderState()
	if not paths.is_empty() and _trail_atlas == null:
		_trail_atlas = _build_trail_atlas()
	for tile in paths:
		var sprite: Sprite2D = _tiles.get(tile)
		if sprite == null:
			sprite = Sprite2D.new()
			sprite.texture = _trail_atlas
			sprite.region_enabled = true
			sprite.region_filter_clip_enabled = true
			sprite.position = (Vector2(tile) + Vector2(0.5, 0.5)) * tile_size
			sprite.scale = Vector2.ONE * (tile_size / FRAME_SIZE)
			_tiles[tile] = sprite
			add_child(sprite)
		sprite.region_rect = _frame(paths[tile])


func _frame(index: int) -> Rect2:
	return Rect2(Vector2(index % 4, index >> 2) * FRAME_SIZE, Vector2.ONE * FRAME_SIZE)


func _build_trail_atlas() -> ImageTexture:
	var source := PATH.get_image()
	var atlas := Image.create_empty(FRAME_SIZE * 4, FRAME_SIZE * 4, false, Image.FORMAT_RGBA8)
	for mask in FRAME_FOR_MASK.size():
		var source_origin := Vector2i(_frame(FRAME_FOR_MASK[mask]).position)
		var origin := Vector2i(_frame(mask).position)
		for y in FRAME_SIZE:
			for x in FRAME_SIZE:
				var point := Vector2(x + 0.5, y + 0.5) - Vector2.ONE * (FRAME_SIZE * 0.5)
				var distance := _distance_to_trail(point, mask)
				if distance > HALF_WIDTH:
					continue
				var color := source.get_pixel(source_origin.x + x, source_origin.y + y)
				if color.a < 1.0:
					color = DIRT
				elif color.b > color.r:
					# Keep gravel detail, but mute the cool stones against the dirt.
					color = color.lerp(DIRT, 0.65)
				var edging := clampf(distance - (HALF_WIDTH - 1.0), 0.0, 1.0)
				atlas.set_pixel(origin.x + x, origin.y + y, color.lerp(PATH_EDGE, edging))
	return ImageTexture.create_from_image(atlas)


func _distance_to_trail(point: Vector2, mask: int) -> float:
	# Each connected arm reaches the tile edge at the same width. The
	# round center closes dead ends and keeps corners from becoming squares.
	var distance := point.length()
	if (point.y < 0 and mask & 1) or (point.y > 0 and mask & 4):
		distance = absf(point.x)
	if (point.x < 0 and mask & 8) or (point.x > 0 and mask & 2):
		distance = minf(distance, absf(point.y))
	return distance
