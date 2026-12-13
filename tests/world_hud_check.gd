extends SceneTree


func _initialize() -> void:
	_run.call_deferred()


func _key(code: Key) -> void:
	for down in [true, false]:
		var event := InputEventKey.new()
		event.keycode = code
		event.pressed = down
		root.push_input(event, true)


func _click(at: Vector2, button := MOUSE_BUTTON_LEFT) -> void:
	var motion := InputEventMouseMotion.new()
	motion.position = at
	root.push_input(motion, true)
	for down in [true, false]:
		var event := InputEventMouseButton.new()
		event.button_index = button
		event.pressed = down
		event.position = at
		root.push_input(event, true)


func _run() -> void:
	var main := preload("res://Main.tscn").instantiate()
	root.add_child(main)
	var hud := main.get_node("Interface/WorldHUD")
	_key(KEY_SPACE)
	assert(main._simulation_speed == 1)
	main.get_node("Interface/WorldSetup").hide()
	main.generate_world("42", Vector2i(128, 128))
	hud.populate(main._world.GetPlacementOptions())
	hud.bind_population(main._world)
	var nav := hud.get_node("Navigation")
	nav.bind(main, "42")
	hud.show()
	await process_frame
	await process_frame
	assert(nav.get_node("WorldInfo/Mode").text == "Non-GA")
	assert(not nav.get_node("Map").visible)
	var speeds := hud.get_node("SpeedDock/Speeds")
	assert(speeds.get_global_rect().size.x < speeds.size.x)
	assert(hud.get_node("WorldPointer").get_global_transform().is_equal_approx(Transform2D.IDENTITY))
	_click(speeds.get_child(3).get_global_rect().get_center())
	assert(main._simulation_speed == 4)
	_key(KEY_SPACE)
	assert(main._simulation_speed == 0 and speeds.get_child(0).button_pressed)
	var time: float = main._humans.SimulationSeconds()
	await physics_frame
	await physics_frame
	assert(main._humans.SimulationSeconds() == time)
	_click(speeds.get_child(0).get_global_rect().get_center())
	assert(main._simulation_speed == 4 and speeds.get_child(3).button_pressed)
	_key(KEY_2)
	assert(main._simulation_speed == 2 and speeds.get_child(2).button_pressed)
	_key(KEY_SPACE)
	_key(KEY_G)
	await process_frame
	await process_frame
	assert(nav.is_following() and nav.get_node("Map").visible)
	assert(main._camera.position.is_equal_approx(main._humans.HumanPosition(0) * main.TILE_SIZE))
	_key(KEY_BRACKETLEFT)
	assert(nav.following_index == 7)
	_key(KEY_BRACKETRIGHT)
	assert(nav.following_index == 0)
	_key(KEY_I)
	assert(hud.get_node("Traits").inspected_index == 0 and not nav.get_node("Follow").visible)
	await process_frame
	await process_frame
	var profile := hud.get_node("Traits") as PanelContainer
	var bounds := profile.get_global_rect()
	assert(bounds.size.x >= 660 and bounds.size.y >= 420)
	assert(bounds.get_center().distance_to(hud.get_global_rect().get_center()) < 1.0)
	for tab in ["Stats", "Skills", "Traits"]:
		_click(profile.get_node("Contents/Tabs/" + tab).get_global_rect().get_center())
		await process_frame
		await process_frame
		assert(profile.get_global_rect().is_equal_approx(bounds))
	hud.get_node("Traits/Contents/Header/Info/Line/Follow").pressed.emit()
	assert(nav.get_node("Follow").visible and not hud.get_node("Traits").visible)
	var map := nav.get_node("Map/Terrain") as TextureRect
	_click(map.global_position + map.get_global_rect().size * 0.25)
	assert(not nav.is_following())
	assert(main._camera.position.is_equal_approx(main._map.position + main._map.size * 0.25))
	_key(KEY_HOME)
	await process_frame
	await process_frame
	assert(main._camera.position == main._map.get_center())
	assert(is_equal_approx(main._camera.zoom.x, main._fit_zoom()))
	assert(not nav.get_node("Map").visible)
	_key(KEY_M)
	assert(nav.get_node("Map").visible)
	_key(KEY_M)
	_key(KEY_EQUAL)
	await process_frame
	assert(main._camera.zoom.x > main._fit_zoom() and not nav.get_node("Map").visible)
	_key(KEY_MINUS)
	assert(is_equal_approx(main._camera.zoom.x, main._fit_zoom()))
	_key(KEY_P)
	await process_frame
	await process_frame
	var grid := hud.get_node("Guide/Contents/Species") as GridContainer
	assert(grid.is_visible_in_tree() and grid.get_child_count() == 18)
	assert(grid.get_child(0).text == "Human")
	_click(grid.get_child(0).get_global_rect().get_center())
	await process_frame
	await process_frame
	assert(hud.has_selection() and not grid.visible)
	assert(hud.get_node("Guide").size.y < 130)
	var target: Dictionary = main._world.PlacementTarget(hud.selected_entity(), Vector2i(main._humans.HumanPosition(0)))
	assert(target.has("tile"))
	var point: Vector2 = main.get_canvas_transform() * ((Vector2(target.tile) + Vector2.ONE * 0.5) * main.TILE_SIZE)
	_click(point)
	assert(hud._placed == 1 and main._humans.FamilySummary().alive == 9)
	_click(point)
	assert(hud._placed == 1)
	_key(KEY_ESCAPE)
	assert(not hud.has_selection() and grid.visible)
	await process_frame
	await process_frame
	_click(grid.get_child(0).get_global_rect().get_center())
	assert(hud.has_selection())
	_click(point, MOUSE_BUTTON_RIGHT)
	assert(not hud.has_selection() and grid.visible)
	_key(KEY_C)
	assert(not hud.get_node("Guide").visible and hud.get_node("PopulationPanel").visible)
	_key(KEY_F1)
	assert(hud.get_node("Help").visible and not hud.get_node("PopulationPanel").visible)
	_key(KEY_F)
	assert(hud.get_node("FamilyTree").visible and not hud.get_node("Help").visible)
	hud.get_node("FamilyTree/More").button_pressed = true
	assert(not nav.visible and not hud.get_node("Census").visible)
	assert(not hud.get_node("FamilyTree").get_global_rect().intersects(
		hud.get_node("SpeedDock/Valley").get_global_rect()))
	_key(KEY_ESCAPE)
	assert(not hud.get_node("FamilyTree").visible and nav.visible and hud.get_node("Census").visible)
	_click(point, MOUSE_BUTTON_RIGHT)
	assert(hud.get_node("Traits").visible)
	_key(KEY_H)
	assert(not hud.visible)
	_key(KEY_ESCAPE)
	assert(hud.visible and not hud.get_node("Traits").visible)
	print("World HUD checks passed.")
	quit()
