extends RefCounted

const Forest = preload("res://world/regions/profiles/forest.gd")
const ChunkLayout = preload("res://world/chunks/chunk_layout.gd")
const BOUNDARY_SHADER := preload("res://world/rendering/terrain_boundary.gdshader")
const ROUNDED_EDGE_SHEET := Forest.EDGE
const TILE_SIZE := 64
const SHEET_COLUMNS := 4
const SHEET_FRAME_COUNT := SHEET_COLUMNS * SHEET_COLUMNS
const FRAME_SIZE := 16
const ATLAS_GUTTER := 1
const ATLAS_FRAME_STRIDE := FRAME_SIZE + ATLAS_GUTTER * 2
const CHUNK_PIXELS := ChunkLayout.SIDE * TILE_SIZE
# Decode the C# draw plan's boundary and backing data.
const INLAND_EDGE_FLAG := 32
const NO_BACKING := 255
const TERRACE_LAYERS := ["NormalGround", "HighGround", "SnowLowGround", "SnowNormalGround", "SnowHighGround"]


var _tiles := TileSet.new()
var _profiles: Array[Dictionary] = []
var _edge_sources: Dictionary[int, int] = {}
var _terrace_ground_sources: Dictionary[int, Array] = {}
var _terrace_edge_sources: Dictionary[int, Array] = {}
var _shore_border_sources: Dictionary[int, int] = {}
var _deep_ocean_pattern: TileMapPattern
var _ripple_sources: Dictionary[int, int] = {}
var _world_transform: Transform2D


func _init(definitions: Array[Dictionary]) -> void:
	_tiles.tile_size = Vector2i.ONE * FRAME_SIZE
	_profiles = definitions
	for region_type in range(_profiles.size()):
		var settings := _profiles[region_type]
		var source := TileSetAtlasSource.new()
		source.use_texture_padding = false
		source.texture = settings.TEXTURE
		source.texture_region_size = _tiles.tile_size
		var tint: Color = settings.TINT
		if _is_water(region_type):
			source.create_tile(Vector2i.ZERO)
			source.get_tile_data(Vector2i.ZERO, 0).modulate = tint
		else:
			_add_variation_tiles(source, tint)
		_tiles.add_source(source, region_type)
	for region_type in range(_profiles.size()):
		if _profiles[region_type].EDGE != null:
			var base := _tiles.get_source(region_type) as TileSetAtlasSource
			_edge_sources[region_type] = _add_ground_sheet(_profiles[region_type].EDGE, base.get_tile_data(Vector2i.ZERO, 0).modulate)
	for region_type in range(_profiles.size()):
		var settings := _profiles[region_type]
		if settings.LOW_GROUND == null:
			continue
		var tint: Color = settings.TINT
		var ground := [_add_ground_sheet(settings.LOW_GROUND, tint), region_type]
		var edges := [_add_ground_sheet(settings.LOW_EDGE, tint), _edge_sources[region_type]]
		ground.append(_add_ground_sheet(settings.HIGH_GROUND, tint))
		edges.append(_add_ground_sheet(settings.HIGH_EDGE, tint))
		for texture: Texture2D in settings.get("SNOW_GROUND", []):
			ground.append(_add_ground_sheet(texture, tint))
		for texture: Texture2D in settings.get("SNOW_EDGE", []):
			edges.append(_add_ground_sheet(texture, tint))
		_terrace_ground_sources[region_type] = ground
		_terrace_edge_sources[region_type] = edges
		if settings.LOW_TERRACE != null:
			_shore_border_sources[region_type] = _add_ground_sheet(settings.LOW_TERRACE, tint, 3)
	var ripples: Array[int] = []
	for region_type in range(_profiles.size()):
		if _profiles[region_type].RIPPLE_SHEET != null:
			ripples.append(region_type)
	ripples.sort_custom(func(a: int, b: int) -> bool:
		return _profiles[a].RIPPLE_ORDER < _profiles[b].RIPPLE_ORDER)
	for region_type in ripples:
		var settings := _profiles[region_type]
		var ripple := TileSetAtlasSource.new()
		ripple.texture = settings.RIPPLE_SHEET
		ripple.texture_region_size = _tiles.tile_size
		ripple.use_texture_padding = false
		ripple.create_tile(Vector2i.ZERO)
		ripple.set_tile_animation_columns(Vector2i.ZERO, SHEET_COLUMNS)
		ripple.set_tile_animation_frames_count(Vector2i.ZERO, SHEET_FRAME_COUNT)
		ripple.set_tile_animation_mode(Vector2i.ZERO, TileSetAtlasSource.TILE_ANIMATION_MODE_RANDOM_START_TIMES)
		for frame in range(SHEET_FRAME_COUNT):
			ripple.set_tile_animation_frame_duration(Vector2i.ZERO, frame, settings.RIPPLE_FRAME_SECONDS)
		_ripple_sources[region_type] = _tiles.add_source(ripple)
	if DisplayServer.get_name() != "headless":
		_share_tile_texture()


func _share_tile_texture() -> void:
	# A shared texture lets adjacent tiles batch without changing TileSet source IDs,
	# local frame coordinates, draw order, animation, or the boundary shader.
	var sheet_size := Vector2i.ONE * (SHEET_COLUMNS * FRAME_SIZE)
	var sources: Array[TileSetAtlasSource] = []
	var images: Dictionary[Texture2D, Image] = {}
	for index in _tiles.get_source_count():
		var source := _tiles.get_source(_tiles.get_source_id(index)) as TileSetAtlasSource
		sources.append(source)
		if images.has(source.texture):
			continue
		var image := source.texture.get_image()
		# Keep the original sources if a region uses a different kind of sheet.
		if image == null or image.is_compressed() or image.has_mipmaps() or image.get_size() != sheet_size:
			return
		image.convert(Image.FORMAT_RGBA8)
		images[source.texture] = image
	var columns := ceili(sqrt(float(images.size())))
	var rows := ceili(float(images.size()) / columns)
	var sheet_stride := SHEET_COLUMNS * ATLAS_FRAME_STRIDE
	var atlas := Image.create_empty(nearest_po2(columns * sheet_stride), nearest_po2(rows * sheet_stride),
		false, Image.FORMAT_RGBA8)
	var offsets: Dictionary[Texture2D, Vector2i] = {}
	for texture in images:
		var slot := offsets.size()
		@warning_ignore("integer_division")
		var offset := Vector2i(slot % columns, slot / columns) * sheet_stride + Vector2i.ONE * ATLAS_GUTTER
		_copy_padded_sheet(images[texture], atlas, offset)
		offsets[texture] = offset
	var shared := ImageTexture.create_from_image(atlas)
	for source in sources:
		var offset := offsets[source.texture]
		source.texture = shared
		source.margins = offset
		source.separation = Vector2i.ONE * (ATLAS_GUTTER * 2)


func _copy_padded_sheet(sheet: Image, atlas: Image, offset: Vector2i) -> void:
	# Fractional camera transforms can sample just outside a tile's UVs. Extend
	# its edge texels so the sampler never picks up a neighboring terrain frame.
	for row in SHEET_COLUMNS:
		for column in SHEET_COLUMNS:
			var frame := Vector2i(column, row)
			var source := frame * FRAME_SIZE
			var destination := offset + frame * ATLAS_FRAME_STRIDE
			atlas.blit_rect(sheet, Rect2i(source, Vector2i.ONE * FRAME_SIZE), destination)
			for x in range(-1, FRAME_SIZE + 1):
				var sample_x := source.x + clampi(x, 0, FRAME_SIZE - 1)
				atlas.set_pixel(destination.x + x, destination.y - 1, sheet.get_pixel(sample_x, source.y))
				atlas.set_pixel(destination.x + x, destination.y + FRAME_SIZE,
					sheet.get_pixel(sample_x, source.y + FRAME_SIZE - 1))
			for y in FRAME_SIZE:
				atlas.set_pixel(destination.x - 1, destination.y + y, sheet.get_pixel(source.x, source.y + y))
				atlas.set_pixel(destination.x + FRAME_SIZE, destination.y + y,
					sheet.get_pixel(source.x + FRAME_SIZE - 1, source.y + y))


func _add_ground_sheet(texture: Texture2D, tint: Color, rows: int = SHEET_COLUMNS) -> int:
	var source := TileSetAtlasSource.new()
	source.texture = texture
	source.texture_region_size = _tiles.tile_size
	source.use_texture_padding = false
	_add_variation_tiles(source, tint, rows)
	return _tiles.add_source(source)


func _add_variation_tiles(source: TileSetAtlasSource, tint: Color, rows: int = SHEET_COLUMNS) -> void:
	for y in range(rows):
		for x in range(SHEET_COLUMNS):
			var atlas := Vector2i(x, y)
			source.create_tile(atlas)
			source.get_tile_data(atlas, 0).modulate = tint


func _is_water(region_type: int) -> bool:
	return _profiles[region_type].WATER


func build(chunk: Vector2i, cells: PackedByteArray, plan: Dictionary, world_transform: Transform2D) -> TileMapLayer:
	_world_transform = world_transform
	var layer := TileMapLayer.new()
	layer.tile_set = _tiles
	layer.position = Vector2(chunk * CHUNK_PIXELS)
	# Keep world coordinates and the camera scale unchanged while drawing 16 px frames.
	layer.scale = Vector2.ONE * (float(TILE_SIZE) / FRAME_SIZE)
	if plan.deep_ocean:
		if _deep_ocean_pattern == null:
			_deep_ocean_pattern = TileMapPattern.new()
			for index in cells.size():
				_deep_ocean_pattern.set_cell(ChunkLayout.cell_at(index), cells[index], Vector2i.ZERO)
		layer.set_pattern(Vector2i.ZERO, _deep_ocean_pattern)
		_draw_ripples(layer, cells, plan.ripples)
		return layer

	_draw_boundaries(layer, plan)
	if not plan.has_land:
		for index in cells.size():
			layer.set_cell(ChunkLayout.cell_at(index), cells[index], Vector2i.ZERO)
		_draw_ripples(layer, cells, plan.ripples)
		return layer

	var shore_borders := _overlay("ShoreBorders", 0)
	var terrace_masks: Array = plan.terrace_masks
	var terraces: Array[TileMapLayer] = []
	for band in terrace_masks.size():
		terraces.append(_overlay(TERRACE_LAYERS[band], band + 1))
	for index in cells.size():
		var region_type := cells[index]
		var local := ChunkLayout.cell_at(index)
		var atlas := _atlas_frame(plan.ground_frames[index])
		var source_id := region_type
		if not _is_water(region_type):
			var boundary: int = plan.boundary_frames[index]
			var at_shore := boundary != 0 and (boundary & INLAND_EDGE_FLAG) == 0
			var level: int = plan.levels[index]
			if at_shore:
				source_id = _edge_sources[region_type]
			if _profiles[region_type].LAYERED_GROUND:
				var uses_edge_art: bool = _profiles[region_type].get("LAYERED_EDGE_ART", false)
				var ground: Array = _terrace_ground_sources[region_type]
				var edges: Array = _terrace_edge_sources[region_type]
				var base_edge := at_shore or (uses_edge_art and boundary != 0)
				source_id = edges[0] if base_edge else ground[0]
				for band in level:
					_set_terrace_cell(terraces[band], local, atlas, terrace_masks[band][index], uses_edge_art,
						edges[band + 1], ground[band + 1], at_shore)
				if base_edge:
					atlas = _atlas_frame((boundary % INLAND_EDGE_FLAG) - 1)
			var shore_frame: int = plan.coastal_faces[index] - 1
			if shore_frame >= 0 and _shore_border_sources.has(region_type):
				shore_borders.set_cell(local, _shore_border_sources[region_type], _atlas_frame(shore_frame))
		layer.set_cell(local, source_id, atlas)
	_draw_ripples(layer, cells, plan.ripples)
	_add_masked_layer(layer, shore_borders, plan.boundary_frames)
	for band in terraces.size():
		_add_masked_layer(layer, terraces[band], terrace_masks[band])
	return layer


func _set_terrace_cell(layer: TileMapLayer, cell: Vector2i, atlas: Vector2i, mask: int, uses_edge_art: bool,
		edge_source: int, ground_source: int, at_shore: bool) -> void:
	var frame := (mask % INLAND_EDGE_FLAG) - 1
	if uses_edge_art and frame >= 0:
		layer.set_cell(cell, edge_source, _atlas_frame(frame))
	else:
		layer.set_cell(cell, edge_source if at_shore else ground_source, atlas)


func _overlay(layer_name: String, depth: int) -> TileMapLayer:
	var layer := TileMapLayer.new()
	layer.name = layer_name
	layer.tile_set = _tiles
	layer.z_index = depth
	return layer


func _add_masked_layer(ground: TileMapLayer, overlay: TileMapLayer, masks: PackedByteArray) -> void:
	if overlay.get_used_cells().is_empty():
		overlay.free()
		return
	overlay.material = _boundary_material(ground.position, masks)
	ground.add_child(overlay)


func _draw_ripples(layer: TileMapLayer, cells: PackedByteArray, indices: PackedInt32Array) -> void:
	for index in indices:
		layer.set_cell(ChunkLayout.cell_at(index), _ripple_sources[cells[index]], Vector2i.ZERO)


func _atlas_frame(frame: int) -> Vector2i:
	@warning_ignore("integer_division")
	return Vector2i(frame % SHEET_COLUMNS, frame / SHEET_COLUMNS)


func _draw_boundaries(layer: TileMapLayer, plan: Dictionary) -> void:
	var underlay := _overlay("BoundaryUnderlay", 0)
	underlay.show_behind_parent = true
	var backing_region_types: PackedByteArray = plan.backing_region_types
	for index in backing_region_types.size():
		var region_type := backing_region_types[index]
		if region_type == NO_BACKING:
			continue
		var source := int(region_type)
		if _terrace_ground_sources.has(region_type):
			source = _terrace_ground_sources[region_type][plan.backing_levels[index]]
		underlay.set_cell(ChunkLayout.cell_at(index), source, _atlas_frame(plan.backing_frames[index]))
	if underlay.get_used_cells().is_empty():
		underlay.free()
		return
	layer.add_child(underlay)
	if not plan.clip_frames.is_empty():
		layer.material = _boundary_material(layer.position, plan.clip_frames)


func _boundary_material(chunk_position: Vector2, frames: PackedByteArray) -> ShaderMaterial:
	var side := ChunkLayout.SIDE
	var image := Image.create_from_data(side, side, false, Image.FORMAT_R8, frames)
	var boundary_shader_material := ShaderMaterial.new()
	boundary_shader_material.shader = BOUNDARY_SHADER
	boundary_shader_material.set_shader_parameter("boundary_cells", ImageTexture.create_from_image(image))
	boundary_shader_material.set_shader_parameter("rounded_sheet", ROUNDED_EDGE_SHEET)
	boundary_shader_material.set_shader_parameter("chunk_origin", _world_transform * chunk_position)
	boundary_shader_material.set_shader_parameter("tile_size", float(TILE_SIZE))
	boundary_shader_material.set_shader_parameter("frame_size", FRAME_SIZE)
	return boundary_shader_material
