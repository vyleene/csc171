extends "res://world/scene.gd"

const StressProbe = preload("res://tests/SimulationStressProbe.cs")
const WARMUP_USEC := 5_000_000
const FRAME_BUDGET_USEC := 1_000_000.0 / 60.0
const HUMAN_PHASES := ["perception", "action", "social", "families"]

class FrameWork:
	var frames := 0
	var physics_ticks := 0
	var multiple_tick_frames := 0
	var physics_us := 0
	var stream_us := 0
	var render_cpu_ms := 0.0

	func record(ticks: int, physics: int, streaming: int, render_cpu: float) -> void:
		frames += 1
		physics_ticks += ticks
		multiple_tick_frames += int(ticks > 1)
		physics_us += physics
		stream_us += streaming
		render_cpu_ms += render_cpu

	func summarize() -> Dictionary:
		if frames == 0:
			return {"frames": 0}
		return {
			"frames": frames, "multiple_tick_frames": multiple_tick_frames,
			"ticks_mean": float(physics_ticks) / frames,
			"physics_ms_mean": physics_us / (1000.0 * frames),
			"stream_ms_mean": stream_us / (1000.0 * frames),
			"viewport_cpu_ms_mean": render_cpu_ms / frames,
		}

var _probe := StressProbe.new()
var _options: Dictionary[String, String] = {}
var _results := {}
var _frame_us := PackedFloat64Array()
var _tick_us := PackedFloat64Array()
var _human_us := PackedFloat64Array()
var _animal_us := PackedFloat64Array()
var _human_sync_us := PackedFloat64Array()
var _animal_sync_us := PackedFloat64Array()
var _render_cpu_us := PackedFloat64Array()
var _render_gpu_us := PackedFloat64Array()
var _draw_calls := PackedFloat64Array()
var _stream_started := 0
var _warmup_started := 0
var _sample_started := 0
var _sample_duration := 0
var _last_frame := 0
var _cpu_started := 0.0
var _view := "map"
var _foliage := "animated"
var _cull_foliage := true
var _pan := false
var _pan_origin := Vector2.ZERO
var _profile_agents := false
var _trace_path := ""
var _trace: Array[PackedInt64Array] = []
var _within_budget := FrameWork.new()
var _over_budget := FrameWork.new()
var _ticks_this_frame := 0
var _physics_this_frame_us := 0
var _stream_this_frame_us := 0
var _decision_us := PackedFloat64Array()
var _human_phase_us: Array[PackedFloat64Array] = []
var _decisions := 0
var _wildlife_snapshot_us := PackedFloat64Array()
var _wildlife_sprite_us := PackedFloat64Array()


func _start() -> void:
	for argument in OS.get_cmdline_user_args():
		var pair := argument.split("=", true, 1)
		if pair.size() == 2:
			_options[pair[0]] = pair[1]
	var side := int(_options.get("size", "128"))
	var humans := int(_options.get("humans", "0"))
	var rounds := int(_options.get("wildlife_rounds", "0"))
	var bird_rounds := int(_options.get("bird_rounds", "0"))
	var zoom_tile_pixels := float(_options.get("zoom_tile_pixels", "0"))
	_view = _options.get("view", "map")
	_foliage = _options.get("foliage", "animated")
	_cull_foliage = _options.get("cull", "1") != "0"
	_pan = _options.get("pan", "0") == "1"
	_profile_agents = _options.get("profile_agents", "0") == "1"
	if _profile_agents:
		for phase in HUMAN_PHASES:
			_human_phase_us.append(PackedFloat64Array())
	_trace_path = _options.get("trace", "")
	_sample_duration = int(_options.get("seconds", "20")) * 1_000_000
	if (DisplayServer.get_name() == "headless" or _sample_duration <= 0
			or side < 32 or side > 512 or humans < 0 or rounds < 0 or bird_rounds < 0 or zoom_tile_pixels < 0
			or _view not in ["map", "zoom"] or _foliage not in ["animated", "frozen", "hidden"]
			or (_pan and (_view != "zoom" or _foliage != "animated"))):
		_fail("Use a rendered window and valid stress-test options.")
		return

	_seed.text = _options.get("seed", "kinfield")
	if _seed.text.strip_edges().is_empty():
		_fail("Provide a non-empty world seed.")
		return
	# _generate() applies the SpinBox editor text before reading its value.
	_width.get_line_edit().text = str(side)
	_height.get_line_edit().text = str(side)
	var started := Time.get_ticks_usec()
	_generate()
	set_physics_process(false)
	var generation_ms := (Time.get_ticks_usec() - started) / 1000.0
	var bounds := Rect2i(Vector2i(_map.position / TILE_SIZE), Vector2i(_map.size / TILE_SIZE))
	if bounds.size != Vector2i(side, side):
		_fail("Generated dimensions do not match the requested dimensions: %s." % bounds.size)
		return
	started = Time.get_ticks_usec()
	if not _probe.Populate(_world, bounds, humans, rounds, bird_rounds):
		_fail("Could not spawn the requested human population.")
		return
	_animal_renderer.sync(_animals, TILE_SIZE)
	_human_renderer.sync(_humans.GetRenderState(), TILE_SIZE)
	var spawn_ms := (Time.get_ticks_usec() - started) / 1000.0
	if _view == "zoom":
		var zoom := MAX_ZOOM
		if zoom_tile_pixels > 0:
			zoom = zoom_tile_pixels / (TILE_SIZE * get_viewport().get_stretch_transform().x.length())
		_camera.zoom = Vector2.ONE * zoom
		_camera.position = Vector2(_probe.HumanCenter(_world)) * TILE_SIZE
		_constrain_camera()
		_pan_origin = _camera.position
	var population := _probe.Population(_world)
	if rounds > 0 and population.ground + population.birds < 200:
		_fail("Stress run did not spawn at least 200 animals.")
		return
	_results = {
		"seed": _seed.text, "size": side, "view": _view, "foliage_mode": _foliage,
		"resolution": str(DisplayServer.window_get_size()), "camera_zoom": _camera.zoom.x,
		"foliage_culling": _cull_foliage, "panning": _pan,
		"gpu": RenderingServer.get_video_adapter_name(), "driver": RenderingServer.get_video_adapter_api_version(),
		"vsync": DisplayServer.window_get_vsync_mode(), "logical_cpus": OS.get_processor_count(),
		"map_setup_ms": generation_ms, "spawn_and_initial_sync_ms": spawn_ms, "spawned": population,
	}
	RenderingServer.viewport_set_measure_render_time(get_viewport().get_viewport_rid(), true)
	_stream_started = Time.get_ticks_usec()
	RenderingServer.frame_post_draw.connect(_sample_frame)


func _update_chunk_view() -> void:
	if _view == "zoom" and _cull_foliage:
		super._update_chunk_view()
		return
	var viewport := get_viewport()
	var canvas := viewport.get_canvas_transform()
	var inverse := canvas.affine_inverse()
	var viewport_world := inverse * get_viewport_rect()
	_renderer.update_backdrop(viewport_world)
	if _view == "zoom":
		# Control: production view and LOD, but no coarse foliage culling.
		var area := (inverse * _map_viewport()).intersection(_map)
		var screen_canvas := viewport.get_stretch_transform() * canvas
		_chunks.update(area, TILE_SIZE * screen_canvas.x.length())
	else:
		# Fit the whole world but request the same art as the normal FULL LOD.
		_chunks.update(_map, ChunkStream.FULL_DETAIL_PIXELS, viewport_world if _cull_foliage else Rect2())


func _process(delta: float) -> void:
	var started := Time.get_ticks_usec()
	super._process(delta)
	if _sample_started != 0:
		_stream_this_frame_us += Time.get_ticks_usec() - started


func _physics_process(delta: float) -> void:
	if _sample_started == 0:
		super._physics_process(delta)
		return
	# Keep the production tick order; measure simulation and sprite commits separately.
	var started := Time.get_ticks_usec()
	_humans.Advance(delta)
	var humans_done := Time.get_ticks_usec()
	_animals.Advance(delta)
	var animals_done := Time.get_ticks_usec()
	if _profile_agents:
		_profile_wildlife_sync()
	else:
		_animal_renderer.sync(_animals, TILE_SIZE)
	var animals_synced := Time.get_ticks_usec()
	_human_renderer.sync(_humans.GetRenderState(), TILE_SIZE)
	var finished := Time.get_ticks_usec()
	_ticks_this_frame += 1
	_physics_this_frame_us += finished - started
	_tick_us.append(finished - started)
	_human_us.append(humans_done - started)
	_animal_us.append(animals_done - humans_done)
	_animal_sync_us.append(animals_synced - animals_done)
	_human_sync_us.append(finished - animals_synced)
	if _profile_agents:
		var timing := _probe.TakeDecisionTiming()
		_decisions += timing.x
		_decision_us.append(timing.y)
		var phases := _probe.TakeHumanPhaseTiming()
		for phase in HUMAN_PHASES.size():
			_human_phase_us[phase].append(phases[phase])


func _profile_wildlife_sync() -> void:
	# Follow the normal renderer's ordering while separating each snapshot from its sprite updates.
	var snapshot_us := 0
	var sprite_us := 0
	var started := Time.get_ticks_usec()
	var batch := _animals.GetGroundRenderState()
	var packed := Time.get_ticks_usec()
	_animal_renderer._ground.sync(batch, TILE_SIZE)
	var synced := Time.get_ticks_usec()
	snapshot_us += packed - started
	sprite_us += synced - packed

	batch = _animals.GetFlyingRenderState()
	packed = Time.get_ticks_usec()
	_animal_renderer._flying.sync(batch, TILE_SIZE)
	var flying_synced := Time.get_ticks_usec()
	snapshot_us += packed - synced
	sprite_us += flying_synced - packed

	batch = _animals.GetEggRenderState()
	packed = Time.get_ticks_usec()
	_animal_renderer._eggs.sync(batch, TILE_SIZE)
	snapshot_us += packed - flying_synced
	sprite_us += Time.get_ticks_usec() - packed
	_wildlife_snapshot_us.append(snapshot_us)
	_wildlife_sprite_us.append(sprite_us)


func _sample_frame() -> void:
	var now := Time.get_ticks_usec()
	if _warmup_started == 0:
		if _view_dirty or _chunks._has_work():
			return
		if not _prepare_foliage():
			return
		_results["full_detail_stream_wall_ms"] = (now - _stream_started) / 1000.0
		_warmup_started = Time.get_ticks_usec()
		set_physics_process(true)
		return
	if _sample_started == 0:
		if now - _warmup_started < WARMUP_USEC:
			return
		_results["sample_start_population"] = _probe.Population(_world)
		if _profile_agents:
			_probe.BeginAgentProfiling(_world)
		_cpu_started = _probe.CpuMilliseconds()
		_sample_started = Time.get_ticks_usec()
		_last_frame = _sample_started
		return

	var frame_us := now - _last_frame
	_frame_us.append(frame_us)
	_last_frame = now
	var viewport := get_viewport().get_viewport_rid()
	var render_cpu := RenderingServer.viewport_get_measured_render_time_cpu(viewport)
	var render_gpu := RenderingServer.viewport_get_measured_render_time_gpu(viewport)
	if render_cpu > 0.0:
		_render_cpu_us.append(render_cpu * 1000.0)
	if render_gpu > 0.0:
		_render_gpu_us.append(render_gpu * 1000.0)
	_draw_calls.append(RenderingServer.get_rendering_info(RenderingServer.RENDERING_INFO_TOTAL_DRAW_CALLS_IN_FRAME))
	var group := _over_budget if frame_us > FRAME_BUDGET_USEC else _within_budget
	group.record(_ticks_this_frame, _physics_this_frame_us, _stream_this_frame_us, render_cpu)
	if not _trace_path.is_empty():
		_trace.append(PackedInt64Array([frame_us, _ticks_this_frame, _physics_this_frame_us,
			_stream_this_frame_us, roundi(render_cpu * 1000.0), roundi(render_gpu * 1000.0)]))
	_ticks_this_frame = 0
	_physics_this_frame_us = 0
	_stream_this_frame_us = 0
	if now - _sample_started >= _sample_duration:
		_finish(now - _sample_started)
	elif _pan:
		# A repeatable camera sweep across chunk boundaries, independent of FPS.
		var phase := (now - _sample_started) * (TAU / 10_000_000.0)
		_camera.position = _pan_origin + Vector2(sin(phase) * 48.0, sin(phase * 2.0) * 12.0) * TILE_SIZE
		_constrain_camera()


func _prepare_foliage() -> bool:
	if _chunks._active_lod != ChunkStream.Lod.FULL or _chunks._loaded.is_empty():
		_fail("The chunk streamer did not reach full detail.")
		return false
	var plants := 0
	var animated := 0
	var visible_plants := 0
	for chunk in _chunks._loaded.values():
		plants += chunk.plant_count()
		if chunk.foliage == null:
			continue
		if chunk.foliage.visible:
			visible_plants += chunk.plant_count()
		animated += chunk.foliage.animated_count()
		if _foliage == "frozen":
			chunk.foliage.set_process(false)
		if _foliage == "hidden":
			chunk.foliage.hide()
			chunk.foliage.process_mode = Node.PROCESS_MODE_DISABLED
	if animated == 0:
		_fail("No animated vegetation was loaded.")
		return false
	_results["chunks"] = _chunks._loaded.size()
	_results["plants"] = plants
	_results["initial_visible_chunk_plants"] = visible_plants
	_results["playing_plants"] = animated if _foliage == "animated" else 0
	return true


func _finish(elapsed_us: int) -> void:
	RenderingServer.frame_post_draw.disconnect(_sample_frame)
	var cpu_ms := _probe.CpuMilliseconds() - _cpu_started
	var seconds := elapsed_us / 1_000_000.0
	var cpu_core_pct := cpu_ms / (seconds * 10.0)
	if _profile_agents and not _human_us.is_empty():
		_results["agent_profile"] = _agent_profile()
	_results.merge({
		"seconds": seconds, "frames": _frame_us.size(), "fps": _frame_us.size() / seconds,
		"ticks": _tick_us.size(), "ticks_per_second": _tick_us.size() / seconds,
		"cpu_ms": cpu_ms, "cpu_one_logical_core_pct": cpu_core_pct,
		"cpu_machine_capacity_pct": cpu_core_pct / OS.get_processor_count(),
		"sample_end_population": _probe.Population(_world),
		"frame_ms": _timing(_frame_us),
		"tick_ms": _timing(_tick_us),
		"human_sim_ms": _timing(_human_us),
		"wildlife_sim_ms": _timing(_animal_us),
		"human_sync_ms": _timing(_human_sync_us),
		"wildlife_sync_ms": _timing(_animal_sync_us),
		"viewport_cpu_ms": _timing(_render_cpu_us),
		"viewport_gpu_ms": _timing(_render_gpu_us),
		"draw_calls_mean": _mean(_draw_calls),
		"slow_frames_16_7_ms": _over_budget.frames,
		"within_frame_budget": _within_budget.summarize(),
		"over_frame_budget": _over_budget.summarize(),
	})
	if not _trace_path.is_empty() and not _write_trace():
		return
	print("STRESS_RESULT ", JSON.stringify(_results))
	get_tree().quit()


func _agent_profile() -> Dictionary:
	var human_costs := _human_us.duplicate()
	human_costs.sort()
	var cutoff := human_costs[ceili(human_costs.size() * 0.95) - 1]
	var tail_human_us := 0.0
	var tail_decision_us := 0.0
	var tail_phase_us := PackedFloat64Array()
	tail_phase_us.resize(HUMAN_PHASES.size())
	for index in _human_us.size():
		if _human_us[index] >= cutoff:
			tail_human_us += _human_us[index]
			tail_decision_us += _decision_us[index]
			for phase in HUMAN_PHASES.size():
				tail_phase_us[phase] += _human_phase_us[phase][index]
	var phases := {}
	for phase in HUMAN_PHASES.size():
		phases[HUMAN_PHASES[phase]] = {
			"ms_per_tick": _timing(_human_phase_us[phase]),
			"share_of_slowest_human_ticks": tail_phase_us[phase] / tail_human_us,
		}
	return {
		"decisions": _decisions, "decision_ms_per_tick": _timing(_decision_us),
		"decision_share_of_slowest_human_ticks": tail_decision_us / tail_human_us,
		"human_phases": phases,
		"wildlife_snapshot_ms": _timing(_wildlife_snapshot_us),
		"wildlife_sprite_ms": _timing(_wildlife_sprite_us),
	}


func _write_trace() -> bool:
	var output := FileAccess.open(_trace_path, FileAccess.WRITE)
	if output == null:
		_fail("Could not write frame trace to %s." % _trace_path)
		return false
	output.store_line("frame_us,physics_ticks,physics_us,stream_us,viewport_cpu_us,viewport_gpu_us")
	for row in _trace:
		var columns := PackedStringArray()
		for value in row:
			columns.append(str(value))
		output.store_csv_line(columns)
	return true


func _timing(values: PackedFloat64Array) -> Variant:
	if values.is_empty():
		return null
	values.sort()
	return {
		"mean": _mean(values) / 1000.0,
		"p50": values[ceili(values.size() * 0.5) - 1] / 1000.0,
		"p95": values[ceili(values.size() * 0.95) - 1] / 1000.0,
		"p99": values[ceili(values.size() * 0.99) - 1] / 1000.0,
		"max": values[-1] / 1000.0,
	}


func _mean(values: PackedFloat64Array) -> float:
	var total := 0.0
	for value in values:
		total += value
	return total / values.size()


func _fail(message: String) -> void:
	if RenderingServer.frame_post_draw.is_connected(_sample_frame):
		RenderingServer.frame_post_draw.disconnect(_sample_frame)
	push_error(message)
	get_tree().quit(1)
