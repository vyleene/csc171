extends RefCounted

const WorldChunks = preload("res://world/chunks/WorldChunks.cs")
const RegionCatalog = preload("res://world/regions/region_catalog.gd")
const ChunkRenderer = preload("res://world/rendering/chunk_renderer.gd")
const MAX_WARM_CHUNKS := 128
const MAX_WARM_PLANTS := 1800
# As soon as trees and terrain shading are readable, replace the one-color-per-tile overview.
const OVERVIEW_PIXELS := 4.5
const OVERVIEW_HYSTERESIS := 0.75
const FULL_DETAIL_PIXELS := 10.0
const FULL_DETAIL_HYSTERESIS := 1.5

enum Lod { NONE, OVERVIEW, SIMPLIFIED, FULL }

var _source := WorldChunks.new()
var _renderer: ChunkRenderer
var _loaded: Dictionary[Vector2i, ChunkRenderer.RenderedChunk] = {}
var _warm_chunks: Dictionary[Vector3i, ChunkRenderer.RenderedChunk] = {}
var _warm_plant_count := 0
var _active_area := Rect2i()
var _active_lod := Lod.NONE
var _map_bounds := Rect2i()
var _overview_ready := false


func _init(catalog: RegionCatalog, renderer: ChunkRenderer) -> void:
	_renderer = renderer
	_source.ConfigureRegions(catalog.profiles, catalog.props.configuration())


func generate(seed_text: String, size: Vector2i) -> Rect2i:
	for rendered in _loaded.values():
		rendered.release()
	for cached in _warm_chunks.values():
		cached.release()
	_loaded.clear()
	_warm_chunks.clear()
	_warm_plant_count = 0
	_active_area = Rect2i()
	_active_lod = Lod.NONE
	_overview_ready = false
	_renderer.clear_overview()
	_map_bounds = _source.Generate(seed_text, size)
	return _map_bounds


func update(area: Rect2, tile_pixels: float) -> void:
	var lod := _choose_lod(tile_pixels)
	if lod == Lod.OVERVIEW:
		if _active_lod == lod:
			return
		for chunk in _loaded.keys():
			_park_chunk(chunk)
		if not _overview_ready:
			_renderer.set_overview(_source.BuildOverview(_renderer.overview_colors()), _map_bounds.position)
			_overview_ready = true
		_renderer.set_overview_active(true)
		_active_area = Rect2i()
		_active_lod = lod
		_trim_cache()
		return

	var first := Vector2i((area.position / ChunkRenderer.CHUNK_PIXELS).floor())
	var end := Vector2i((area.end / ChunkRenderer.CHUNK_PIXELS).ceil())
	var required := Rect2i(first, end - first).grow(1)
	var lod_changed := lod != _active_lod
	if not lod_changed and required == _active_area:
		return

	for chunk in _loaded.keys():
		if lod_changed or not required.has_point(chunk):
			_park_chunk(chunk)
	var full_detail := lod == Lod.FULL
	for y in range(required.position.y, required.end.y):
		for x in range(required.position.x, required.end.x):
			var chunk := Vector2i(x, y)
			if _loaded.has(chunk):
				continue
			var key := Vector3i(x, y, lod)
			if _warm_chunks.has(key):
				_restore_chunk(chunk, key)
			else:
				var plan: Dictionary = _source.BuildChunk(chunk) if full_detail else _source.BuildSimplifiedChunk(chunk)
				_loaded[chunk] = _renderer.build(chunk, plan, full_detail)
	if _active_lod == Lod.OVERVIEW:
		_renderer.set_overview_active(false)
	_active_area = required
	_active_lod = lod
	_trim_cache()


func _choose_lod(tile_pixels: float) -> Lod:
	# Don't rebuild the visible chunks on every small resize near a threshold.
	var overview_limit := OVERVIEW_PIXELS + OVERVIEW_HYSTERESIS if _active_lod == Lod.OVERVIEW else OVERVIEW_PIXELS
	if tile_pixels < overview_limit:
		return Lod.OVERVIEW
	var detail_limit := FULL_DETAIL_PIXELS - FULL_DETAIL_HYSTERESIS if _active_lod == Lod.FULL else FULL_DETAIL_PIXELS
	return Lod.FULL if tile_pixels >= detail_limit else Lod.SIMPLIFIED


func _trim_cache() -> void:
	# Restore incoming chunks before eviction so reversing direction can reuse them.
	while _warm_chunks.size() > MAX_WARM_CHUNKS or _warm_plant_count > MAX_WARM_PLANTS:
		var oldest: Vector3i = _warm_chunks.keys()[0]
		var cached := _warm_chunks[oldest]
		_warm_plant_count -= cached.plant_count()
		cached.release()
		_warm_chunks.erase(oldest)


func _park_chunk(chunk: Vector2i) -> void:
	var cached := _loaded[chunk]
	cached.set_active(false)
	_warm_plant_count += cached.plant_count()
	_warm_chunks[Vector3i(chunk.x, chunk.y, _active_lod)] = cached
	_loaded.erase(chunk)


func _restore_chunk(chunk: Vector2i, key: Vector3i) -> void:
	var cached := _warm_chunks[key]
	_warm_chunks.erase(key)
	_loaded[chunk] = cached
	_warm_plant_count -= cached.plant_count()
	cached.set_active(true)
