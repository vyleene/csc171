extends RefCounted

const ChunkLayout = preload("res://world/chunks/chunk_layout.gd")
const PropCatalog = preload("res://world/regions/prop_catalog.gd")
const DETAIL_SIZE_MULTIPLIER := 0.75
const TREE_SIZE_MULTIPLIER := 1.75
const GRASS_OPACITY := 0.86
const SWAY_PERIOD := 1.0 / PropCatalog.SWAY_FPS
# Keep the packed record layout aligned with VegetationDrawPlan.cs.
enum Field { CELL, KIND, PALETTE, PROP, FRAME, HEIGHT, PROGRESS, JITTER_X, JITTER_Y, STRIDE }
const ANCHORS: Array[Vector2] = [
	Vector2(0.43, 0.35), Vector2(0.5, 0.61), Vector2(0.5, 0.625),
	Vector2(0.57, 0.65), Vector2(0.55, 0.72), Vector2(0.24, 0.51), Vector2(0.5, 0.66),
]

var _catalog: PropCatalog


class Sway:
	var item: RID
	var rect: Rect2
	var tint: Color
	var frames: Array[AtlasTexture]
	var frame: int
	var due: float

	func advance() -> void:
		frame = (frame + 1) % frames.size()
		RenderingServer.canvas_item_clear(item)
		draw_frame(item, rect, frames[frame], tint)

	static func draw_frame(item: RID, rect: Rect2, texture: AtlasTexture, tint: Color) -> void:
		# Put alpha on the draw command, not the item: Compatibility otherwise
		# splits batches at transitions between grass and other props.
		RenderingServer.canvas_item_add_texture_rect_region(item, rect, texture.atlas.get_rid(),
			texture.region, tint, false, texture.filter_clip)


class FoliageChunk extends Node2D:
	var draw_bounds := Rect2()
	var _items: Array[RID] = []
	var _sway: Array[Sway] = []
	var _elapsed := 0.0
	var _next := 0

	func add_plant(transform: Transform2D, rect: Rect2, tint: Color, prop: PropCatalog.Prop, frame: int,
			progress: float, animate: bool) -> void:
		var item := RenderingServer.canvas_item_create()
		RenderingServer.canvas_item_set_parent(item, get_canvas_item())
		# Raw canvas items don't inherit the scene's per-node texture filter.
		RenderingServer.canvas_item_set_default_texture_filter(item, RenderingServer.CANVAS_ITEM_TEXTURE_FILTER_NEAREST)
		RenderingServer.canvas_item_set_transform(item, transform)
		RenderingServer.canvas_item_set_draw_index(item, _items.size())
		# All sway frames share this rectangle. Include canopy overhang and
		# seed jitter rather than assuming the art fits the chunk's tiles.
		var bounds := transform * rect
		draw_bounds = bounds if _items.is_empty() else draw_bounds.merge(bounds)
		_items.append(item)
		Sway.draw_frame(item, rect, prop.textures[frame], tint)
		if animate and prop.animated:
			var sway := Sway.new()
			sway.item = item
			sway.rect = rect
			sway.tint = tint
			sway.frames = prop.textures
			sway.frame = frame
			sway.due = (1.0 - progress) * SWAY_PERIOD
			_sway.append(sway)

	func plant_count() -> int:
		return _items.size()

	func animated_count() -> int:
		return _sway.size()

	func _ready() -> void:
		_sway.sort_custom(func(a: Sway, b: Sway) -> bool: return a.due < b.due)
		set_process(not _sway.is_empty())

	func _process(delta: float) -> void:
		# Once sorted by seed phase, frame deadlines repeat in the same order.
		# Idle plants do no work; hidden and cached chunks pause via process_mode.
		_elapsed += delta
		while _sway[_next].due <= _elapsed:
			_sway[_next].advance()
			_next += 1
			if _next == _sway.size():
				_next = 0
				_elapsed -= SWAY_PERIOD

	func _notification(what: int) -> void:
		if what == NOTIFICATION_PREDELETE:
			for item in _items:
				RenderingServer.free_rid(item)


func _init(catalog: PropCatalog) -> void:
	_catalog = catalog


func build_chunk(plan: PackedFloat32Array, tile_size: float, animate: bool) -> FoliageChunk:
	if plan.is_empty():
		return null
	var foliage := FoliageChunk.new()
	foliage.name = "Vegetation"
	foliage.y_sort_enabled = true
	for index in range(0, plan.size(), Field.STRIDE):
		var cell := ChunkLayout.cell_at(int(plan[index + Field.CELL]))
		var kind := int(plan[index + Field.KIND])
		var palette := int(plan[index + Field.PALETTE])
		var prop := _catalog.get_prop(kind, palette, int(plan[index + Field.PROP]))
		var frame := int(plan[index + Field.FRAME])
		var size := prop.textures[frame].get_size()
		var scale_reference := prop.reference_extent if prop.reference_extent > 0.0 else size.y
		var size_multiplier := TREE_SIZE_MULTIPLIER if kind == PropCatalog.Kind.TREE else DETAIL_SIZE_MULTIPLIER
		var scale := plan[index + Field.HEIGHT] * tile_size * size_multiplier / scale_reference
		var jitter := Vector2(plan[index + Field.JITTER_X], plan[index + Field.JITTER_Y])
		var position := (Vector2(cell) + ANCHORS[kind] + jitter) * tile_size
		var rect := Rect2(Vector2(-size.x * 0.5, -size.y), size)
		var tint := Color(1.0, 1.0, 1.0, GRASS_OPACITY) if kind == PropCatalog.Kind.GRASS else Color.WHITE
		foliage.add_plant(Transform2D(0.0, Vector2.ONE * scale, 0.0, position),
			rect, tint, prop, frame, plan[index + Field.PROGRESS], animate)
	return foliage
