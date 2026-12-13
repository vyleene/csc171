extends SceneTree

var _path := ProjectSettings.globalize_path("res://.godot/test-world-%d.kinfield" % Time.get_ticks_usec())
var _preview := "--preview" in OS.get_cmdline_user_args()


func _initialize() -> void:
	# Also isolate the reload triggered by Main menu.
	node_added.connect(func(node: Node) -> void:
		if node.get_script() == preload("res://ui/main.gd"):
			node.save_path = _path)
	_run.call_deferred()


func _shot(label: String) -> void:
	if not _preview:
		return
	await create_timer(0.35).timeout
	await RenderingServer.frame_post_draw
	assert(root.mode == Window.MODE_MAXIMIZED and not root.borderless)
	var frame := root.get_texture().get_image()
	print("Maximized window ", frame.get_size(), " / ", label)
	frame.save_png("res://.godot/menu-%s.png" % label)


func _key(code: Key) -> void:
	for down in [true, false]:
		var event := InputEventKey.new()
		event.keycode = code
		event.pressed = down
		root.push_input(event, true)


func _wait_for_world() -> void:
	var deadline := Time.get_ticks_msec() + 60000
	while not current_scene.get_node("Interface/WorldHUD").visible:
		assert(Time.get_ticks_msec() < deadline)
		assert(not current_scene.get_node("Interface/WorldSetup/MainMenu").visible, "Load returned to title")
		await process_frame


func _run() -> void:
	var main := preload("res://Main.tscn").instantiate()
	root.add_child(main)
	current_scene = main
	assert(main.save_path == _path)
	var setup := main.get_node("Interface/WorldSetup")
	assert(not setup.get_node("MainMenu/%Continue").visible)
	setup.get_node("MainMenu/%Play").pressed.emit()
	var settings := setup.get_node("WorldSettings")
	settings.get_node("%Seed").text = "42"
	settings.get_node("%GA").button_pressed = true
	settings.get_node("%LoadWorld").pressed.emit()
	await _wait_for_world()
	var hud := main.get_node("Interface/WorldHUD")
	var menu := hud.get_node("GameMenu")
	_key(KEY_4)
	_key(KEY_ESCAPE)
	assert(menu.visible and main._simulation_speed == 0)
	menu.get_node("%Controls").pressed.emit()
	assert(hud.get_node("Help").visible)
	_key(KEY_ESCAPE)
	assert(menu.visible and not hud.get_node("Help").visible)
	_key(KEY_ESCAPE)
	assert(main._simulation_speed == 4 and not menu.visible)
	_key(KEY_SPACE)
	assert(main._simulation_speed == 0)
	var world = main._world
	var people = world.GetHumans()
	var center := Vector2i(people.HumanPosition(0))
	var options: Array = world.GetPlacementOptions()
	for i in [0, 1]:
		var id: int = options[i].id
		var target: Dictionary = world.PlacementTarget(id, center)
		assert(world.TryPlaceEntity(id, target.tile))
		assert(not world.TryPlaceEntity(id, target.tile))
		for tick in 10800:
			world.AdvanceSimulation(1.0 / 60)
	# Include a final placement at the exact save tick and exercise re-saving.
	var end: Dictionary = world.PlacementTarget(-1, Vector2i(people.HumanPosition(1)))
	assert(world.TryPlaceEntity(-1, end.tile))
	main._sync_entities()
	_key(KEY_G)
	_key(KEY_PLUS)
	var camera: Vector2 = main._camera.position
	var zoom: Vector2 = main._camera.zoom
	var expected: Dictionary = people.FamilySummary()
	var census: Array = world.GetPopulationCensus()
	var elapsed: float = people.SimulationSeconds()
	var vitals: Dictionary = people.InspectVitals(0)
	var position: Vector2 = people.HumanPosition(0)
	hud.get_node("MenuButton").pressed.emit()
	await _shot("pause")
	menu.get_node("%Save").pressed.emit()
	assert(menu.get_node("%Message").text == "Game saved" and FileAccess.file_exists(_path))
	await _shot("saved")
	menu.get_node("%Title").pressed.emit()
	await _shot("leave")
	menu.get_node("%Discard").pressed.emit()
	await scene_changed
	assert(current_scene.save_path == _path)
	setup = current_scene.get_node("Interface/WorldSetup")
	assert(setup.get_node("MainMenu/%Continue").visible)
	await _shot("continue")
	setup.get_node("MainMenu/%Continue").pressed.emit()
	setup.get_node("Loading/Card/Content/Cancel").pressed.emit()
	while not setup.get_node("MainMenu").visible:
		await process_frame
	assert(setup.get_node("MainMenu/%Continue").visible)
	setup.get_node("MainMenu/%Continue").pressed.emit()
	await _shot("loading")
	await _wait_for_world()
	main = current_scene
	hud = main.get_node("Interface/WorldHUD")
	menu = hud.get_node("GameMenu")
	assert(main._simulation_speed == 0 and hud._running_speed == 4)
	assert(main._camera.position.is_equal_approx(camera) and main._camera.zoom.is_equal_approx(zoom))
	assert(hud.navigation.following_index == 0)
	world = main._world
	people = world.GetHumans()
	assert(people.IsGeneticAlgorithmEnabled() and people.SimulationSeconds() == elapsed)
	assert(people.FamilySummary() == expected and world.GetPopulationCensus() == census)
	assert(people.HumanPosition(0) == position and people.InspectVitals(0) == vitals)
	await _shot("restored")
	_key(KEY_SPACE)
	assert(main._simulation_speed == 4)
	await physics_frame
	await physics_frame
	hud.get_node("MenuButton").pressed.emit()
	menu.get_node("%Title").pressed.emit()
	menu.get_node("%Confirm").pressed.emit()
	await scene_changed
	setup = current_scene.get_node("Interface/WorldSetup")
	assert(current_scene._save.speed == 4 and not current_scene._save.paused)
	setup.get_node("MainMenu/%Continue").pressed.emit()
	await _wait_for_world()
	assert(current_scene._simulation_speed == 4)
	hud = current_scene.get_node("Interface/WorldHUD")
	hud.get_node("MenuButton").pressed.emit()
	hud.get_node("GameMenu/%Title").pressed.emit()
	hud.get_node("GameMenu/%Discard").pressed.emit()
	await scene_changed
	setup = current_scene.get_node("Interface/WorldSetup")
	setup.get_node("MainMenu/%Play").pressed.emit()
	settings = setup.get_node("WorldSettings")
	settings.get_node("%Seed").text = "another world"
	settings.get_node("%Small").button_pressed = true
	settings.get_node("%LoadWorld").pressed.emit()
	await _wait_for_world()
	hud = current_scene.get_node("Interface/WorldHUD")
	hud.get_node("MenuButton").pressed.emit()
	menu = hud.get_node("GameMenu")
	menu.get_node("%Save").pressed.emit()
	assert(menu.get_node("%Confirm").visible)
	menu.get_node("%Back").pressed.emit()
	assert(current_scene._world.ReadSave(_path).seed == "42")
	assert(not current_scene._world.SaveGame(_path + "/missing/file", camera, 1.0, 1, false, -1))
	assert(current_scene._world.ReadSave(_path).seed == "42")
	var broken := FileAccess.open(_path, FileAccess.WRITE)
	broken.store_string("incomplete")
	broken.close()
	assert(current_scene._world.ReadSave(_path).is_empty())
	DirAccess.remove_absolute(_path)
	print("Save and menu checks passed.")
	quit()
