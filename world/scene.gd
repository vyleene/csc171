extends Node2D

signal time_updated(year: int, seconds: int)

const RegionCatalog = preload("res://world/regions/region_catalog.gd")
const ChunkStream = preload("res://world/chunks/chunks.gd")
const ChunkRenderer = preload("res://world/rendering/chunk_renderer.gd")
const WorldChunks = preload("res://world/chunks/WorldChunks.cs")
const WorldAnimals = preload("res://world/entities/WorldAnimals.cs")
const AnimalRenderer = preload("res://world/entities/rendering/animal_renderer.gd")
const WorldHumans = preload("res://world/entities/WorldHumans.cs")
const HumanRenderer = preload("res://world/entities/rendering/human_renderer.gd")
const VillageRenderer = preload("res://world/structures/village_renderer.gd")
const FarmRenderer = preload("res://world/structures/farm_renderer.gd")
const PastureRenderer = preload("res://world/structures/pasture_renderer.gd")
const PathRenderer = preload("res://world/structures/path_renderer.gd")
const TILE_SIZE := ChunkRenderer.TILE_SIZE
const ZOOM_STEP := 1.25
const MAX_ZOOM := 2.0

@onready var _renderer: ChunkRenderer = $WorldRender
@onready var _animal_renderer: AnimalRenderer = $WorldRender/WorldObjects/Wildlife
@onready var _human_renderer: HumanRenderer = $WorldRender/WorldObjects/Humans
@onready var _village_renderer: VillageRenderer = $WorldRender/WorldObjects/Villages
@onready var _farm_renderer: FarmRenderer = $WorldRender/WorldObjects/Farms
@onready var _pasture_renderer: PastureRenderer = $WorldRender/WorldObjects/Pastures
@onready var _path_renderer: PathRenderer = $WorldRender/WorldObjects/Paths
@onready var _camera: Camera2D = $WorldCamera

var _chunks: ChunkStream
# Live data belongs to the worker until joined. UI callbacks must acquire
# it through the scene, not retain a reference across frames.
var _world := WorldChunks.new():
	get:
		_finish_simulation()
		return _world
var _animals: WorldAnimals:
	get:
		_finish_simulation()
		return _animals
var _humans: WorldHumans:
	get:
		_finish_simulation()
		return _humans
var _map := Rect2()
var _view_dirty := false
var _simulation_speed := 1
var _simulation_task := -1
var _queued_steps := 0
var _step_delta := 0.0
var _snapshot_pending := false
var _draw_snapshot: Callable
var _displayed_second := -1


func _ready() -> void:
	# Run after navigation, pointer and HUD updates so they can read the
	# presented frame before handing the live world to the worker.
	process_priority = 100
	set_process(false)
	set_physics_process(false)
	var catalog := RegionCatalog.new()
	_renderer.configure(catalog)
	_world.ConfigureRegions(catalog.profiles, catalog.props.configuration())
	_chunks = ChunkStream.new(_world, _renderer)
	get_viewport().size_changed.connect(_constrain_camera)


func _present_world(bounds: Rect2i) -> void:
	_chunks.reset(bounds)
	_animals = _world.GetAnimals()
	_humans = _world.GetHumans()
	_human_renderer.clear()
	_village_renderer.clear()
	_farm_renderer.clear()
	_pasture_renderer.clear()
	_path_renderer.clear()
	_sync_entities()
	_map = Rect2(Vector2(bounds.position * TILE_SIZE), Vector2(bounds.size * TILE_SIZE))
	_camera.zoom = Vector2.ONE * _fit_zoom()
	_camera.position = _map.get_center()
	_constrain_camera()


func _process(_delta: float) -> void:
	if _view_dirty:
		_view_dirty = false
		_update_chunk_view()
	# View changes only touch cached graphics. Building chunks, however,
	# reads the live world, so defer it along with the next batch.
	if simulation_busy():
		return
	_finish_simulation()
	# The worker may have finished between physics and idle. Capture that
	# batch before handing the world back, even if a UI read already joined it.
	if _snapshot_pending:
		_capture_entities()
	set_process(_chunks.advance())
	_start_simulation()
	# Only packed render data is needed now. Overlap sprite updates with
	# the next batch, without handing any live world reads to the renderer.
	_present_snapshot()


func _physics_process(delta: float) -> void:
	# Only the first callback needs a snapshot, unless the previous batch
	# was still running when we queued it. Retry that presentation on overrun.
	if _queued_steps == 0:
		_snapshot_pending = true
		_step_delta = delta
		set_process(true)
	# Don't let an overloaded worker accumulate unlimited simulation debt.
	var at_limit := _queued_steps >= Engine.max_physics_steps_per_frame * _simulation_speed
	if _snapshot_pending and (at_limit or not simulation_busy()):
		_capture_entities()
	_queued_steps += _simulation_speed


func simulation_busy() -> bool:
	return _simulation_task != -1 and not WorkerThreadPool.is_task_completed(_simulation_task)


func _start_simulation() -> void:
	if _queued_steps == 0:
		return
	_simulation_task = WorkerThreadPool.add_task(
		_world.AdvanceSteps.bind(_step_delta, _queued_steps), true, "Simulation")
	_queued_steps = 0


func _finish_simulation() -> void:
	if _simulation_task != -1:
		WorkerThreadPool.wait_for_task_completion(_simulation_task)
		_simulation_task = -1


func _flush_simulation() -> void:
	# A pause or teardown can occur between physics and idle processing.
	_finish_simulation()
	_start_simulation()
	_finish_simulation()


func _exit_tree() -> void:
	_flush_simulation()


func _set_simulation_speed(speed: int) -> void:
	_flush_simulation()
	_simulation_speed = speed
	if not _map.has_area():
		return
	set_physics_process(speed > 0)
	_sync_entities()


func _sync_entities() -> void:
	# Placement, loading and speed changes must be visible immediately.
	_capture_entities()
	_present_snapshot()


func _capture_entities() -> void:
	for chunk in _world.TakeChangedPropChunks():
		_chunks.refresh_props(chunk)
	_farm_renderer.sync(_humans, TILE_SIZE)
	_pasture_renderer.sync(_humans, TILE_SIZE)
	_path_renderer.sync(_humans, TILE_SIZE)
	var ground := _animals.GetGroundRenderState()
	var flying := _animals.GetFlyingRenderState()
	var eggs := _animals.GetEggRenderState()
	var humans := _humans.GetRenderState()
	var falls := _world.GetFallingTreeFrames()
	var villages := _humans.GetVillageRenderState()

	_draw_snapshot = _draw_entities.bind(ground, flying, eggs, humans, falls, villages)
	_snapshot_pending = false
	# Use the same tick-boundary tolerance as WorldYear. Pausing also
	# presents a snapshot, so the HUD never has to poll or join a worker.
	var seconds := floori(_humans.SimulationSeconds() + 1e-7)
	if seconds != _displayed_second:
		_displayed_second = seconds
		time_updated.emit(_humans.WorldYear(), seconds)


func _present_snapshot() -> void:
	if _draw_snapshot.is_valid():
		var draw := _draw_snapshot
		_draw_snapshot = Callable()
		draw.call()


func _draw_entities(ground: Dictionary, flying: Dictionary, eggs: Dictionary, humans: Dictionary,
		falls: Dictionary, villages: Dictionary[Vector2i, int]) -> void:
	_animal_renderer.sync(ground, flying, eggs, TILE_SIZE, float(_simulation_speed))
	_human_renderer.sync(humans, TILE_SIZE, float(_simulation_speed))
	_chunks.sync_tree_animations(humans.tree_hits, falls)
	_village_renderer.sync(villages, TILE_SIZE)


func _update_chunk_view() -> void:
	var viewport := get_viewport()
	var canvas := viewport.get_canvas_transform()
	var inverse := canvas.affine_inverse()
	var viewport_world := inverse * get_viewport_rect()
	_renderer.update_backdrop(viewport_world)
	var visible_map := viewport_world.intersection(_map)
	# LOD is based on displayed pixels, not the logical viewport used for culling.
	var screen_canvas := viewport.get_stretch_transform() * canvas
	_chunks.update(visible_map, TILE_SIZE * screen_canvas.x.length(), viewport_world)


func _fit_zoom() -> float:
	var ratios := get_viewport_rect().size / _map.size
	return minf(minf(ratios.x, ratios.y), MAX_ZOOM)


func _constrain_camera() -> void:
	if not _map.has_area():
		return
	_camera.zoom = Vector2.ONE * clampf(_camera.zoom.x, _fit_zoom(), MAX_ZOOM)
	var half_view := (get_viewport_rect().size / _camera.zoom / 2.0).min(_map.size / 2.0)
	_camera.position = _camera.position.clamp(_map.position + half_view, _map.end - half_view)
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
		_camera.force_update_scroll()
		_camera.position += anchor - get_global_mouse_position()
		_constrain_camera()
		get_viewport().set_input_as_handled()
