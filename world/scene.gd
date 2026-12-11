extends Node2D

const RegionCatalog = preload("res://world/regions/region_catalog.gd")
const ChunkStream = preload("res://world/chunks/chunks.gd")
const ChunkRenderer = preload("res://world/rendering/chunk_renderer.gd")
const WorldChunks = preload("res://world/chunks/WorldChunks.cs")
const WorldAnimals = preload("res://world/entities/WorldAnimals.cs")
const AnimalRenderer = preload("res://world/entities/rendering/animal_renderer.gd")
const WorldHumans = preload("res://world/entities/WorldHumans.cs")
const HumanRenderer = preload("res://world/entities/rendering/human_renderer.gd")
const TILE_SIZE := ChunkRenderer.TILE_SIZE
const ZOOM_STEP := 1.25
const MAX_ZOOM := 2.0

@onready var _renderer: ChunkRenderer = $WorldRender
@onready var _animal_renderer: AnimalRenderer = $WorldRender/WorldObjects/Wildlife
@onready var _human_renderer: HumanRenderer = $WorldRender/WorldObjects/Humans
@onready var _camera: Camera2D = $WorldCamera
@onready var _toolbar: PanelContainer = $Interface/Toolbar
@onready var _seed: LineEdit = $Interface/Toolbar/Row/Seed
@onready var _seed_error: Label = $Interface/Toolbar/Row/SeedError
@onready var _width: SpinBox = $Interface/Toolbar/Row/Width
@onready var _height: SpinBox = $Interface/Toolbar/Row/Height

var _chunks: ChunkStream
var _world := WorldChunks.new()
var _animals: WorldAnimals
var _humans: WorldHumans
var _map := Rect2()
var _view_dirty := false


func _ready() -> void:
	set_process(false)
	set_physics_process(false)
	var catalog := RegionCatalog.new()
	_renderer.configure(catalog)
	_world.ConfigureRegions(catalog.profiles, catalog.props.configuration())
	_chunks = ChunkStream.new(_world, _renderer)
	$Interface/Toolbar/Row/Generate.pressed.connect(_generate)
	$Interface/Toolbar/Row/Randomize.pressed.connect(_randomize)
	_seed.text_submitted.connect(func(_value: String) -> void: _generate())
	_seed.text_changed.connect(func(_value: String) -> void: _seed_error.hide())
	# The toolbar's minimum height is finalized during the first layout pass.
	call_deferred("_start")


func _start() -> void:
	get_viewport().size_changed.connect(_constrain_camera)
	_toolbar.resized.connect(_constrain_camera)
	_randomize()


func _randomize() -> void:
	_seed.text = str(randi())
	_generate()


func _generate() -> void:
	var seed_text := _seed.text.strip_edges()
	if seed_text.is_empty():
		_seed_error.show()
		_seed.grab_focus()
		return
	_seed_error.hide()
	_width.apply()
	_height.apply()
	var size := Vector2i(int(_width.value), int(_height.value))
	var bounds := _world.Generate(seed_text, size)
	_chunks.reset(bounds)
	_animals = _world.GetAnimals()
	_animal_renderer.sync(_animals, TILE_SIZE)
	_humans = _world.GetHumans()
	_human_renderer.clear()
	_human_renderer.sync(_humans.GetRenderState(), TILE_SIZE)
	_map = Rect2(Vector2(bounds.position * TILE_SIZE), Vector2(bounds.size * TILE_SIZE))
	_camera.zoom = Vector2.ONE * _fit_zoom()
	_camera.position = _map.get_center()
	_constrain_camera()
	set_physics_process(true)


func _process(_delta: float) -> void:
	# Coalesce camera and resize changes into one render update per frame.
	if _view_dirty:
		_view_dirty = false
		_update_chunk_view()
	set_process(_chunks.advance())


func _physics_process(delta: float) -> void:
	# Entities keep moving even when the camera and chunk streamer are idle.
	_humans.Advance(delta)
	_animals.Advance(delta)
	_animal_renderer.sync(_animals, TILE_SIZE)
	_human_renderer.sync(_humans.GetRenderState(), TILE_SIZE)


func _update_chunk_view() -> void:
	var viewport := get_viewport()
	var canvas := viewport.get_canvas_transform()
	var inverse := canvas.affine_inverse()
	var viewport_world := inverse * get_viewport_rect()
	_renderer.update_backdrop(viewport_world)
	var visible_map := (inverse * _map_viewport()).intersection(_map)
	# LOD is based on displayed pixels, not the logical viewport used for culling.
	var screen_canvas := viewport.get_stretch_transform() * canvas
	_chunks.update(visible_map, TILE_SIZE * screen_canvas.x.length(), viewport_world)


func _map_viewport() -> Rect2:
	var area := get_viewport_rect()
	var toolbar_height := minf(_toolbar.size.y, area.size.y - 1.0)
	area.position.y += toolbar_height
	area.size.y -= toolbar_height
	return area


func _fit_zoom() -> float:
	var ratios := _map_viewport().size / _map.size
	return minf(minf(ratios.x, ratios.y), MAX_ZOOM)


func _constrain_camera() -> void:
	if not _map.has_area():
		return
	_camera.zoom = Vector2.ONE * clampf(_camera.zoom.x, _fit_zoom(), MAX_ZOOM)
	var half_view := (_map_viewport().size / _camera.zoom / 2.0).min(_map.size / 2.0)
	_camera.position = _camera.position.clamp(_map.position + half_view, _map.end - half_view)
	_camera.offset = Vector2(0, -_map_viewport().position.y / (2.0 * _camera.zoom.y))
	_camera.force_update_scroll()
	_view_dirty = true
	set_process(true)


func _unhandled_input(event: InputEvent) -> void:
	if not _map.has_area():
		return
	if event is InputEventMouseMotion and event.button_mask & (MOUSE_BUTTON_MASK_LEFT | MOUSE_BUTTON_MASK_MIDDLE):
		_camera.position -= event.relative / _camera.zoom
		_constrain_camera()
		get_viewport().set_input_as_handled()
	elif event is InputEventMouseButton and event.pressed:
		if event.button_index != MOUSE_BUTTON_WHEEL_UP and event.button_index != MOUSE_BUTTON_WHEEL_DOWN:
			return
		var anchor := get_global_mouse_position()
		var multiplier := ZOOM_STEP if event.button_index == MOUSE_BUTTON_WHEEL_UP else 1.0 / ZOOM_STEP
		_camera.zoom = Vector2.ONE * clampf(_camera.zoom.x * multiplier, _fit_zoom(), MAX_ZOOM)
		_camera.offset = Vector2(0, -_map_viewport().position.y / (2.0 * _camera.zoom.y))
		_camera.force_update_scroll()
		_camera.position += anchor - get_global_mouse_position()
		_constrain_camera()
		get_viewport().set_input_as_handled()
