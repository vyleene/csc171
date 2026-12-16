extends Node2D

const RegionCatalog = preload("res://world/regions/region_catalog.gd")
const GroundRenderer = preload("res://world/rendering/draw_chunk.gd")
const PropRenderer = preload("res://world/rendering/draw_props.gd")
const TILE_SIZE := GroundRenderer.TILE_SIZE
const CHUNK_PIXELS := GroundRenderer.CHUNK_PIXELS

class RenderedChunk:
	var ground: TileMapLayer
	var foliage: PropRenderer.FoliageChunk
	var full_detail: bool

	func set_active(active: bool) -> void:
		ground.visible = active
		if foliage != null:
			foliage.visible = active
			foliage.process_mode = Node.PROCESS_MODE_INHERIT if active else Node.PROCESS_MODE_DISABLED

	func plant_count() -> int:
		return 0 if foliage == null else foliage.plant_count()

	func update_foliage_view(view: Rect2) -> void:
		if foliage != null:
			foliage.visible = not view.has_area() or view.intersects(foliage.global_transform * foliage.draw_bounds, true)

	func release() -> void:
		ground.get_parent().remove_child(ground)
		ground.queue_free()
		if foliage != null:
			foliage.get_parent().remove_child(foliage)
			foliage.queue_free()

@onready var _ocean: Sprite2D = $Backdrop
@onready var _overview: Sprite2D = $Overview
@onready var _ground: Node2D = $GroundLayers
@onready var _foliage: Node2D = $WorldObjects/PropLayers
var _profiles: Array[Dictionary]
var _overview_colors := PackedColorArray()
var _overview_ocean: ImageTexture
var _ground_renderer: GroundRenderer
var _prop_renderer: PropRenderer


func configure(catalog: RegionCatalog) -> void:
	_profiles = catalog.profiles
	_ground_renderer = GroundRenderer.new(_profiles)
	_prop_renderer = PropRenderer.new(catalog.props)
	_ocean.texture = RegionCatalog.DeepOcean.TEXTURE
	_ocean.scale = Vector2.ONE * (float(TILE_SIZE) / GroundRenderer.FRAME_SIZE)
	_overview.scale = Vector2.ONE * TILE_SIZE


func overview_colors() -> PackedColorArray:
	if _overview_colors.is_empty():
		for profile in _profiles:
			var texture: Texture2D = profile.TEXTURE
			var sample := texture.get_image()
			sample.resize(1, 1, Image.INTERPOLATE_TRILINEAR)
			var tint: Color = profile.TINT
			var color := sample.get_pixel(0, 0) * tint
			color.a = 1.0
			_overview_colors.append(color)
			if texture == RegionCatalog.DeepOcean.TEXTURE:
				var pixel := Image.create_empty(1, 1, false, Image.FORMAT_RGBA8)
				pixel.fill(color)
				_overview_ocean = ImageTexture.create_from_image(pixel)
	return _overview_colors


func set_overview(image: Image, origin: Vector2i) -> void:
	_overview.texture = ImageTexture.create_from_image(image)
	_overview.position = Vector2(origin * TILE_SIZE)


func set_overview_active(active: bool, show_underlay := false) -> void:
	# The overview can fill uncovered areas while detailed chunks stream in.
	_overview.visible = active or show_underlay
	_ocean.texture = _overview_ocean if active else RegionCatalog.DeepOcean.TEXTURE
	# Hide the render groups without sending visibility changes to every
	# TileMapLayer, which would tear down and rebuild their rendering quadrants.
	RenderingServer.canvas_item_set_visible(_ground.get_canvas_item(), not active)
	RenderingServer.canvas_item_set_visible(_foliage.get_canvas_item(), not active)
	_foliage.process_mode = Node.PROCESS_MODE_DISABLED if active else Node.PROCESS_MODE_INHERIT


func update_backdrop(viewport_world: Rect2) -> void:
	var sheet_pixels := GroundRenderer.SHEET_COLUMNS * TILE_SIZE
	_ocean.position = (viewport_world.position / sheet_pixels).floor() * sheet_pixels
	_ocean.region_rect = Rect2(Vector2.ZERO, (viewport_world.end - _ocean.position) / _ocean.scale)


func build(chunk: Vector2i, plan: Dictionary, full_detail: bool) -> RenderedChunk:
	var rendered := RenderedChunk.new()
	rendered.full_detail = full_detail
	rendered.ground = _ground_renderer.build(chunk, plan.region_types, plan.tiles, _ground.global_transform)
	_ground.add_child(rendered.ground)
	replace_props(rendered, plan.props)
	return rendered


func replace_props(rendered: RenderedChunk, props: PackedFloat32Array) -> void:
	var sway_time := 0.0
	if rendered.foliage != null:
		sway_time = rendered.foliage.sway_time
		_foliage.remove_child(rendered.foliage)
		rendered.foliage.queue_free()
	rendered.foliage = _prop_renderer.build_chunk(props, TILE_SIZE, rendered.full_detail, sway_time)
	if rendered.foliage != null:
		rendered.foliage.position = rendered.ground.position
		_foliage.add_child(rendered.foliage)
