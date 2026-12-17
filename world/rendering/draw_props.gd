extends RefCounted

const ChunkLayout = preload("res://world/chunks/chunk_layout.gd")
const PropCatalog = preload("res://world/regions/prop_catalog.gd")
const DETAIL_SIZE_MULTIPLIER := 0.75
const TREE_SIZE_MULTIPLIER := 1.75
const GRASS_OPACITY := 0.86
const SWAY_PERIOD := 1.0 / PropCatalog.SWAY_FPS
# In the wider fall frames the trunk starts two pixels left and four pixels down.
const FALL_ORIGIN := Vector2(-2, 4)
# Keep the packed record layout aligned with VegetationDrawPlan.cs.
enum Field { CELL, KIND, PALETTE, PROP, FRAME, HEIGHT, PROGRESS, JITTER_X, JITTER_Y, STRIDE }
const ANCHORS: Array[Vector2] = [
	Vector2(0.43, 0.35), Vector2(0.5, 0.61), Vector2(0.5, 0.625),
	Vector2(0.57, 0.65), Vector2(0.55, 0.72), Vector2(0.24, 0.51), Vector2(0.5, 0.66),
	Vector2(0.5, 0.78),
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
		redraw()

	func redraw() -> void:
		RenderingServer.canvas_item_clear(item)
		draw_frame(item, rect, frames[frame], tint)

	static func draw_frame(canvas_item: RID, destination: Rect2, texture: AtlasTexture, modulate_color: Color) -> void:
		# Put alpha on the draw command, not the item: Compatibility otherwise
		# splits batches at transitions between grass and other props.
		RenderingServer.canvas_item_add_texture_rect_region(canvas_item, destination, texture.atlas.get_rid(),
			texture.region, modulate_color, false, texture.filter_clip)


class TreeSprite extends Sway:
	var prop: PropCatalog.Prop
	var effect_frame := -1

	func animation_rect(texture: AtlasTexture, falling: bool) -> Rect2:
		var origin := rect.position - prop.tree_crop_origin
		return Rect2(origin - FALL_ORIGIN if falling else origin, texture.get_size())

	func show_effect(value: int) -> void:
		if value == effect_frame:
			return
		effect_frame = value
		if value < 0:
			redraw()
			return
		var falling := value >= PropCatalog.TREE_CLIP_FRAMES
		var texture := prop.fall_frames[value - PropCatalog.TREE_CLIP_FRAMES] if falling else prop.hit_frames[value]
		RenderingServer.canvas_item_clear(item)
		draw_frame(item, animation_rect(texture, falling), texture, tint)

	func redraw() -> void:
		if effect_frame < 0:
			super.redraw()


class FoliageChunk extends Node2D:
	var draw_bounds := Rect2()
	var sway_time := 0.0
	var _items: Array[RID] = []
	var _sway: Array[Sway] = []
	var _trees: Dictionary[Vector2i, TreeSprite] = {}
	var _tree_effects: Dictionary = {}
	var _elapsed := 0.0
	var _next := 0

	func add_plant(plant_transform: Transform2D, rect: Rect2, tint: Color, prop: PropCatalog.Prop, frame: int,
			progress: float, animate: bool, cell: Vector2i) -> void:
		var item := RenderingServer.canvas_item_create()
		RenderingServer.canvas_item_set_parent(item, get_canvas_item())
		# Raw canvas items don't inherit the scene's per-node texture filter.
		RenderingServer.canvas_item_set_default_texture_filter(item, RenderingServer.CANVAS_ITEM_TEXTURE_FILTER_NEAREST)
		RenderingServer.canvas_item_set_transform(item, plant_transform)
		RenderingServer.canvas_item_set_draw_index(item, _items.size())
		# All sway frames share this rectangle. Include canopy overhang and
		# seed jitter rather than assuming the art fits the chunk's tiles.
		var bounds := plant_transform * rect
		var sways := animate and prop.animated
		if sways:
			# Reconstruct both the frame and the next deadline from the seeded
			# phase, so changing one prop doesn't restart the whole chunk.
			progress += sway_time / SWAY_PERIOD
			var advances := floori(progress)
			frame = (frame + advances) % prop.textures.size()
			progress -= advances
		Sway.draw_frame(item, rect, prop.textures[frame], tint)
		var sway: Sway
		if not prop.fall_frames.is_empty():
			var tree := TreeSprite.new()
			tree.prop = prop
			tree.rect = rect
			var effect_bounds := tree.animation_rect(prop.hit_frames[0], false).merge(
				tree.animation_rect(prop.fall_frames[0], true))
			bounds = bounds.merge(plant_transform * effect_bounds)
			_trees[cell] = tree
			sway = tree
		elif sways:
			sway = Sway.new()
		if sway != null:
			sway.item = item
			sway.rect = rect
			sway.tint = tint
			sway.frames = prop.textures
			sway.frame = frame
			sway.due = (1.0 - progress) * SWAY_PERIOD
			if sways:
				_sway.append(sway)
		draw_bounds = bounds if _items.is_empty() else draw_bounds.merge(bounds)
		_items.append(item)

	func add_stump(anchor: Vector2, tile_size: float) -> void:
		var item := RenderingServer.canvas_item_create()
		RenderingServer.canvas_item_set_parent(item, get_canvas_item())
		var pose := Transform2D(0.0, Vector2.ONE * (tile_size / 16.0), 0.0, anchor)
		RenderingServer.canvas_item_set_transform(item, pose)
		RenderingServer.canvas_item_set_draw_index(item, _items.size())
		RenderingServer.canvas_item_add_rect(item, Rect2(-5, -2, 10, 2), Color("503526"))
		RenderingServer.canvas_item_add_rect(item, Rect2(-4, -6, 8, 5), Color("71442b"))
		RenderingServer.canvas_item_add_rect(item, Rect2(-3, -4, 2, 3), Color("a06637"))
		RenderingServer.canvas_item_add_rect(item, Rect2(-3, -6, 6, 2), Color("e3b76e"))
		RenderingServer.canvas_item_add_rect(item, Rect2(-1, -6, 2, 1), Color("b97b42"))
		var bounds := pose * Rect2(-5, -6, 10, 6)
		draw_bounds = bounds if _items.is_empty() else draw_bounds.merge(bounds)
		_items.append(item)

	func sync_tree_animations(effects: Dictionary) -> void:
		for cell in _tree_effects:
			if not effects.has(cell) and _trees.has(cell):
				_trees[cell].show_effect(-1)
		for cell in effects:
			if _trees.has(cell):
				_trees[cell].show_effect(effects[cell])
		_tree_effects = effects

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
		sway_time += delta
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


func build_chunk(plan: PackedFloat32Array, tile_size: float, animate: bool, sway_time := 0.0) -> FoliageChunk:
	if plan.is_empty():
		return null
	var foliage := FoliageChunk.new()
	foliage.sway_time = sway_time
	foliage.name = "Vegetation"
	foliage.y_sort_enabled = true
	for index in range(0, plan.size(), Field.STRIDE):
		var cell := ChunkLayout.cell_at(int(plan[index + Field.CELL]))
		var kind := int(plan[index + Field.KIND])
		var palette := int(plan[index + Field.PALETTE])
		var prop := _catalog.get_prop(kind, palette, int(plan[index + Field.PROP]))
		var frame := int(plan[index + Field.FRAME])
		var jitter := Vector2(plan[index + Field.JITTER_X], plan[index + Field.JITTER_Y])
		var position := (Vector2(cell) + ANCHORS[kind] + jitter) * tile_size
		if kind == PropCatalog.Kind.TREE and frame == -1:
			foliage.add_stump(position, tile_size)
			continue
		var size := prop.textures[frame].get_size()
		var scale_reference := prop.reference_extent if prop.reference_extent > 0.0 else size.y
		var size_multiplier := TREE_SIZE_MULTIPLIER if kind == PropCatalog.Kind.TREE else DETAIL_SIZE_MULTIPLIER
		var scale := plan[index + Field.HEIGHT] * tile_size * size_multiplier / scale_reference
		var rect := Rect2(Vector2(-size.x * 0.5, -size.y), size)
		var tint := Color(1.0, 1.0, 1.0, GRASS_OPACITY) if kind == PropCatalog.Kind.GRASS else Color.WHITE
		foliage.add_plant(Transform2D(0.0, Vector2.ONE * scale, 0.0, position),
			rect, tint, prop, frame, plan[index + Field.PROGRESS], animate, cell)
	return foliage
