extends SceneTree

# Exercise the HUD against a real world while paused and across speed changes.
const Scene = preload("res://world/world.tscn")
const HUD = preload("res://ui/world_hud.tscn")


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	var scene := Scene.instantiate()
	root.add_child(scene)
	var world = scene._world
	scene._present_world(world.Generate("kinfield", Vector2i(128, 128), 22))
	var hud := HUD.instantiate()
	root.add_child(hud)
	hud.navigation.bind(scene, "kinfield")
	hud.bind_population(scene)
	scene._set_simulation_speed(0)
	var panel := hud.get_node("Evolution")
	var table: Tree = panel.get_node("Contents/Table")
	hud._toggle_evolution()
	var passed := table.get_root().get_child_count() == 32
	for order in [1, 2, 3, 0]:
		panel._sort.select(order)
		panel._select(0)
		var previous := 0 if order == 1 else 22
		for row: TreeItem in table.get_root().get_children():
			var count := row.get_text(1).get_slice(" ", 0).to_int()
			if order == 0:
				passed = passed and count <= previous
			elif order == 1:
				passed = passed and count > 0 and count >= previous
			elif order == 2:
				passed = passed and count == 0
			previous = count
	panel._select(1)
	await process_frame
	hud._toggle_evolution()
	hud._toggle_evolution()
	passed = passed and panel._samples.size() == 1
	for speed in [1, 4, 0, 2]:
		scene._set_simulation_speed(speed)
		for frame in 180:
			scene._physics_process(1.0 / 30)
			scene._process(1.0 / 30)
		scene._set_simulation_speed(0)
		panel.refresh()
		passed = passed and panel._samples.size() == scene._humans.WorldYear()
	await process_frame
	passed = passed and panel._samples.size() == 2
	panel._select(2)
	passed = passed and table.get_root().get_child_count() == 14
	panel._select(3)
	passed = passed and table.get_root().get_child_count() == 22 and "No births" in panel._summary.text
	panel._select(1)
	passed = passed and "Start of each year" in panel._summary.text
	hud._show_profile(0)
	var profile := hud.get_node("Traits")
	profile._select_tab(2)
	profile.refresh(scene._humans)
	passed = passed and "Original founders:" in profile.get_node("Contents/Detail").text
	world.AdvanceSteps(1.0 / 30, 20 * 1080 - 1260)
	var latest: int = scene._humans.FamilySummary().latest
	passed = passed and latest >= 0
	hud._toggle_evolution()
	panel._select(3)
	var first := table.get_root().get_first_child()
	passed = passed and "effective" in panel._summary.text and "%" in first.get_text(4)
	var origin_index: int = first.get_metadata(0)
	first.select(0)
	table.item_activated.emit()
	passed = passed and not panel.visible and hud.get_node("FamilyTree")._person.index == origin_index
	hud._open_family(latest)
	hud.get_node("FamilyTree/More").button_pressed = true
	await process_frame
	var rows := hud.get_node("FamilyTree/Traits/Rows")
	passed = passed and rows.get_child_count() > 0
	hud.free()
	scene.free()
	if passed:
		print("Evolution HUD and yearly sampling checks passed.")
	else:
		push_error("Evolution HUD check failed.")
	quit(0 if passed else 1)
