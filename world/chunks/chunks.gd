extends RefCounted

const WorldChunks = preload("res://world/chunks/WorldChunks.cs")
const ChunkRenderer = preload("res://world/rendering/chunk_renderer.gd")
const ChunkLayout = preload("res://world/chunks/chunk_layout.gd")
const PropCatalog = preload("res://world/regions/prop_catalog.gd")
const MAX_WARM_CHUNKS := 128
const MAX_WARM_PLANTS := 1800
const STREAM_BUDGET_USEC := 3500
# TileMapLayer also does deferred rendering work after a chunk is built.
const MAX_OPERATIONS_PER_FRAME := 4
# As soon as trees and terrain shading are readable, replace the one-color-per-tile overview.
const OVERVIEW_PIXELS := 4.5
const OVERVIEW_HYSTERESIS := 0.75
const FULL_DETAIL_PIXELS := 10.0
const FULL_DETAIL_HYSTERESIS := 1.5

enum Lod { NONE, OVERVIEW, SIMPLIFIED, FULL }

var _source: WorldChunks
var _renderer: ChunkRenderer
var _loaded: Dictionary[Vector2i, ChunkRenderer.RenderedChunk] = {}
var _warm_chunks: Dictionary[Vector3i, ChunkRenderer.RenderedChunk] = {}
var _warm_plant_count := 0
var _active_area := Rect2i()
var _active_lod := Lod.NONE
var _foliage_view := Rect2()
var _pending: Array[Vector2i] = []
var _retiring: Array[Vector2i] = []
var _tree_animations: Dictionary[Vector2i, Dictionary] = {}


func _init(source: WorldChunks, renderer: ChunkRenderer) -> void:
	_source = source
	_renderer = renderer


func reset(bounds: Rect2i) -> void:
	for rendered in _loaded.values():
		rendered.release()
	for cached in _warm_chunks.values():
		cached.release()
	_loaded.clear()
	_warm_chunks.clear()
	_warm_plant_count = 0
	_active_area = Rect2i()
	_active_lod = Lod.NONE
	_foliage_view = Rect2()
	_pending.clear()
	_retiring.clear()
	_tree_animations.clear()
	_renderer.set_overview(_source.BuildOverview(_renderer.overview_colors()), bounds.position)
	_renderer.set_overview_active(true)


func update(area: Rect2, tile_pixels: float, foliage_view := Rect2()) -> void:
	var lod := _choose_lod(tile_pixels)
	if lod == Lod.OVERVIEW:
		if _active_lod != lod:
			_pending.clear()
			_retiring.clear()
			_active_lod = lod
			# Keep the last detailed view ready if the scroll direction reverses.
			_renderer.set_overview_active(true)
		return

	# Culling is independent of streaming and applies even if the camera
	# moved within the same set of chunks. Keep their animation clocks running.
	if foliage_view != _foliage_view:
		_foliage_view = foliage_view
		for rendered in _loaded.values():
			rendered.update_foliage_view(_foliage_view)

	var first := Vector2i((area.position / ChunkRenderer.CHUNK_PIXELS).floor())
	var end := Vector2i((area.end / ChunkRenderer.CHUNK_PIXELS).ceil())
	var visible := Rect2i(first, end - first)
	var required := visible.grow(1)
	if lod == _active_lod and required == _active_area:
		return

	_pending.clear()
	_retiring.clear()
	_active_area = required
	_active_lod = lod
	for chunk in _loaded.keys():
		if not required.has_point(chunk):
			_retiring.append(chunk)

	var full_detail := lod == Lod.FULL
	var missing := false
	for y in range(required.position.y, required.end.y):
		for x in range(required.position.x, required.end.x):
			var chunk := Vector2i(x, y)
			var current := _loaded.get(chunk) as ChunkRenderer.RenderedChunk
			if current == null or current.full_detail != full_detail:
				_pending.append(chunk)
			missing = missing or (current == null and visible.has_point(chunk))
	var center := Vector2(area.get_center() / ChunkRenderer.CHUNK_PIXELS)
	_pending.sort_custom(func(a: Vector2i, b: Vector2i) -> bool:
		# Pop from the end: visible chunks first, starting near the center.
		if visible.has_point(a) != visible.has_point(b):
			return visible.has_point(b)
		return (Vector2(a) + Vector2(0.5, 0.5)).distance_squared_to(center) > \
			(Vector2(b) + Vector2(0.5, 0.5)).distance_squared_to(center))
	_renderer.set_overview_active(false, missing)


func advance() -> bool:
	var deadline := Time.get_ticks_usec() + STREAM_BUDGET_USEC
	var operations := 0
	while _has_work() and operations < MAX_OPERATIONS_PER_FRAME and Time.get_ticks_usec() < deadline:
		if _cache_over_limit():
			_evict_oldest()
		elif not _retiring.is_empty() and (operations == 0 or _pending.is_empty()):
			_park_chunk(_retiring.pop_back())
		else:
			_load_chunk(_pending.pop_back())
		operations += 1

	var more_work := _has_work()
	if not more_work and operations > 0 and _active_lod != Lod.OVERVIEW:
		_renderer.set_overview_active(false)
	return more_work


func _has_work() -> bool:
	return _cache_over_limit() or not _pending.is_empty() or not _retiring.is_empty()


func refresh_props(chunk: Vector2i) -> void:
	for lod in [Lod.SIMPLIFIED, Lod.FULL]:
		var key := Vector3i(chunk.x, chunk.y, lod)
		var cached: ChunkRenderer.RenderedChunk = _warm_chunks.get(key)
		if cached != null:
			_warm_chunks.erase(key)
			_warm_plant_count -= cached.plant_count()
			cached.release()
	var rendered: ChunkRenderer.RenderedChunk = _loaded.get(chunk)
	if rendered != null:
		_renderer.replace_props(rendered, _source.BuildChunkProps(chunk, rendered.full_detail))
		rendered.update_foliage_view(_foliage_view)


func sync_tree_animations(hits: Dictionary, falls: Dictionary) -> void:
	if hits.is_empty() and falls.is_empty() and _tree_animations.is_empty():
		return
	var next: Dictionary[Vector2i, Dictionary] = {}
	_group_tree_frames(next, hits, 0)
	_group_tree_frames(next, falls, PropCatalog.TREE_CLIP_FRAMES)
	for chunk in _tree_animations:
		if not next.has(chunk):
			_apply_tree_animations(chunk, {})
	_tree_animations = next
	for chunk in _tree_animations:
		_apply_tree_animations(chunk, _tree_animations[chunk])


func _group_tree_frames(groups: Dictionary[Vector2i, Dictionary], frames: Dictionary, offset: int) -> void:
	for cell: Vector2i in frames:
		var chunk := Vector2i((Vector2(cell) / ChunkLayout.SIDE).floor())
		var local := cell - chunk * ChunkLayout.SIDE
		var effects: Dictionary = groups.get_or_add(chunk, {})
		effects[local] = frames[cell] + offset


func _apply_tree_animations(chunk: Vector2i, effects: Dictionary) -> void:
	var rendered: ChunkRenderer.RenderedChunk = _loaded.get(chunk)
	if rendered != null and rendered.foliage != null:
		rendered.foliage.sync_tree_animations(effects)


func _load_chunk(chunk: Vector2i) -> void:
	var key := Vector3i(chunk.x, chunk.y, _active_lod)
	var cached := _warm_chunks.get(key) as ChunkRenderer.RenderedChunk
	if cached != null:
		_warm_chunks.erase(key)
		_warm_plant_count -= cached.plant_count()
	else:
		var full_detail := _active_lod == Lod.FULL
		var plan: Dictionary = _source.BuildChunk(chunk) if full_detail else _source.BuildSimplifiedChunk(chunk)
		cached = _renderer.build(chunk, plan, full_detail)
	# Leave the previous LOD visible until the replacement exists.
	if _loaded.has(chunk):
		_park_chunk(chunk)
	_loaded[chunk] = cached
	_apply_tree_animations(chunk, _tree_animations.get(chunk, {}))
	cached.set_active(true)
	cached.update_foliage_view(_foliage_view)


func _choose_lod(tile_pixels: float) -> Lod:
	# Don't rebuild the visible chunks on every small resize near a threshold.
	var overview_limit := OVERVIEW_PIXELS + OVERVIEW_HYSTERESIS if _active_lod == Lod.OVERVIEW else OVERVIEW_PIXELS
	if tile_pixels < overview_limit:
		return Lod.OVERVIEW
	var detail_limit := FULL_DETAIL_PIXELS - FULL_DETAIL_HYSTERESIS if _active_lod == Lod.FULL else FULL_DETAIL_PIXELS
	return Lod.FULL if tile_pixels >= detail_limit else Lod.SIMPLIFIED


func _cache_over_limit() -> bool:
	return _warm_chunks.size() > MAX_WARM_CHUNKS or _warm_plant_count > MAX_WARM_PLANTS


func _evict_oldest() -> void:
	var oldest: Vector3i = _warm_chunks.keys()[0]
	var cached := _warm_chunks[oldest]
	_warm_plant_count -= cached.plant_count()
	cached.release()
	_warm_chunks.erase(oldest)


func _park_chunk(chunk: Vector2i) -> void:
	var cached := _loaded[chunk]
	cached.set_active(false)
	_warm_plant_count += cached.plant_count()
	var lod := Lod.FULL if cached.full_detail else Lod.SIMPLIFIED
	_warm_chunks[Vector3i(chunk.x, chunk.y, lod)] = cached
	_loaded.erase(chunk)
