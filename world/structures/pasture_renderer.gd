extends Node2D

const WorldHumans = preload("res://world/entities/WorldHumans.cs")
const FENCE := preload("res://assets/structures/fences/fence_wood_4x4.svg")
const GATE := preload("res://assets/structures/fences/fence_gate_4x4.svg")
const FRAME_SIZE := 16

# Frames on the wood fence sheet, named by their position on the enclosure.
const HORIZONTAL := 5
const VERTICAL := 6
const TOP_LEFT := 8
const TOP_RIGHT := 9
const BOTTOM_LEFT := 10
const BOTTOM_RIGHT := 11
const CLOSED_GATE := 0

var _revision := -1
var _tile_size := 0.0


func clear() -> void:
	for piece in get_children():
		remove_child(piece)
		piece.queue_free()
	_revision = -1


func sync(world: WorldHumans, tile_size: float) -> void:
	var revision: int = world.GetPastureRevision()
	if revision == _revision and tile_size == _tile_size:
		return
	clear()
	_revision = revision
	_tile_size = tile_size
	for bounds in world.GetPastureRenderState():
		_add_pasture(bounds)


func _add_pasture(bounds: Rect2i) -> void:
	var left := bounds.position.x
	var top := bounds.position.y
	var right := bounds.end.x
	var bottom := bounds.end.y
	_add_piece(Vector2i(left, top), FENCE, TOP_LEFT)
	_add_piece(Vector2i(right, top), FENCE, TOP_RIGHT)
	_add_piece(Vector2i(left, bottom), FENCE, BOTTOM_LEFT)
	_add_piece(Vector2i(right, bottom), FENCE, BOTTOM_RIGHT)

	var gate_x := left + (bounds.size.x >> 1)
	for x in range(left + 1, right):
		_add_piece(Vector2i(x, top), FENCE, HORIZONTAL)
		if x == gate_x:
			_add_piece(Vector2i(x, bottom), GATE, CLOSED_GATE)
		else:
			_add_piece(Vector2i(x, bottom), FENCE, HORIZONTAL)
	for y in range(top + 1, bottom):
		_add_piece(Vector2i(left, y), FENCE, VERTICAL)
		_add_piece(Vector2i(right, y), FENCE, VERTICAL)


func _add_piece(point: Vector2i, sheet: Texture2D, frame: int) -> void:
	var piece := Sprite2D.new()
	piece.texture = sheet
	piece.region_enabled = true
	piece.region_filter_clip_enabled = true
	piece.region_rect = Rect2(Vector2(frame % 4, frame >> 2) * FRAME_SIZE, Vector2.ONE * FRAME_SIZE)
	piece.position = Vector2(point) * _tile_size
	piece.scale = Vector2.ONE * (_tile_size / FRAME_SIZE)
	piece.offset.y = -5.0 # Sort at the foot of the fence, not at the middle of the rails.
	add_child(piece)
