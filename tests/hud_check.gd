extends SceneTree

# Run with godot --headless -s tests/hud_check.gd
var failed := false


func _initialize() -> void:
	run.call_deferred()


func check(condition: bool, message: String) -> void:
	if not condition:
		push_error(message)
		failed = true


func run() -> void:
	var main = load("res://Main.tscn").instantiate()
	root.add_child(main)
	await main._load_world("kinfield", Vector2i(128, 128))
	main._set_simulation_speed(0)
	var world = main._world
	var hud = main.get_node("Interface/WorldHUD")
	var profile: Control = hud.get_node("Traits")
	var info: Dictionary = main._humans.InspectTraits(main._humans.GetRenderState().positions[0])
	info.traits.clear()
	for key in profile.TRAIT_ICONS:
		info.traits[key] = {"rarity":"Common", "effect":"Test effect"}
	hud.show_traits(info)
	await process_frame
	await process_frame
	var scroll: ScrollContainer = profile.get_node("Contents/TraitScroll")
	check(scroll.get_v_scroll_bar().max_value > scroll.size.y, "Long lists must scroll")
	check(profile.get_global_rect().get_center().distance_to(hud.size / 2) < 2, "Profile is off center")
	var badges := scroll.get_node("Named").get_children()
	check(badges.size() == 36, "Missing traits")
	var icons := {}
	for badge in badges:
		icons[[badge.icon.atlas.resource_path, badge.icon.region]] = true
	check(icons.size() == badges.size(), "Traits must have distinct icons")
	badges.back().pressed.emit()
	check(profile.get_node("Contents/Detail").text.contains("Scatterbrain"), "Last badge is unreachable")
	hud.show_traits({})
	var placed := 0
	var founders: Dictionary = main._humans.GetRenderState()
	var pointer = hud.get_node("WorldPointer")
	var mouse: Vector2 = main.get_canvas_transform() * (founders.positions[0] * main.TILE_SIZE)
	pointer._update_target(mouse)
	check(pointer._hand and pointer._point.is_finite(), "Missing human hover indicator")
	var tool = hud.get_node("Guide/Meadows").get_child(0)
	tool.button_pressed = true
	tool.pressed.emit()
	pointer._update_target(mouse)
	check(not pointer._hand and pointer._caption.is_empty(), "Missing placement preview")
	pointer._update_target(Vector2(-10000, -10000))
	check(not pointer._caption.is_empty(), "No placement rejection feedback")
	hud.clear_selection()
	for option in world.GetPlacementOptions():
		var origin := Vector2i(founders.positions[placed % founders.count].floor())
		var outside: Dictionary = world.PlacementTarget(option.id, Vector2i(-1000, -1000))
		check(not outside.has("tile"), "Map bounds bypassed")
		var target: Dictionary = world.PlacementTarget(option.id, origin)
		if option.tree:
			for y in range(-56, 57, 4):
				if target.has("tile"):
					break
				for x in range(-56, 57, 4):
					target = world.PlacementTarget(option.id, Vector2i(x, y))
					if target.has("tile"):
						break
		check(target.has("tile"), "No target for " + option.name)
		if not target.has("tile"):
			continue
		if not option.tree:
			check(target.tile != origin and origin.distance_squared_to(target.tile) <= 9, "Blocked tile did not snap nearby")
		check(world.PlacementTarget(option.id, target.tile).tile == target.tile, "Valid tile was moved")
		check(world.TryPlaceEntity(option.id, target.tile), "Preview failed for " + option.name)
		check(not world.TryPlaceEntity(option.id, target.tile), "Overlapping placement")
		placed += 1
	main._sync_entities()
	await process_frame
	await process_frame
	var effects := []
	for layer in [main._human_renderer, main._animal_renderer.get_node("GroundAnimals"), main._animal_renderer.get_node("FlyingAnimals")]:
		for entity in layer.get_children():
			for child in entity.get_children():
				if child is Sprite2D and child.hframes == 4 and child.vframes == 4:
					effects.append(entity)
	if not DisplayServer.accessibility_should_reduce_animation():
		check(effects.size() == placed, "Expected %d spawn effects, found %d" % [placed, effects.size()])
	await create_timer(0.65).timeout
	for entity in effects:
		check(entity.self_modulate.a == 1.0, "Entity remained hidden after spawn")
	# Repeated presses on occupied ground must not walk across the free neighbors.
	tool.button_pressed = true
	tool.pressed.emit()
	var origin_tile := Vector2i(founders.positions[0].floor())
	var expected: Dictionary = world.PlacementTarget(hud.selected_entity(), origin_tile)
	check(expected.has("tile"), "Missing nearby tile for stationary pointer test")
	pointer._update_target(mouse)
	var marker: Vector2 = pointer._point
	var before: int = main._humans.GetRenderState().count
	var click := InputEventMouseButton.new()
	click.position = mouse
	click.button_index = MOUSE_BUTTON_LEFT
	for press in 3:
		click.pressed = true
		root.push_input(click, true)
		click.pressed = false
		root.push_input(click, true)
		pointer._update_target(mouse)
		check(pointer._point == marker and not pointer._caption.is_empty(), "Occupied marker moved")
	var after: Dictionary = main._humans.GetRenderState()
	check(after.count == before + 1, "Repeated click placed an extra human")
	if after.count > before:
		check(Vector2i(after.positions[before].floor()) == expected.tile, "Click missed preview tile")
	for step in 90:
		world.AdvanceSimulation(1.0 / 60.0)
		pointer._update_target(mouse)
		check(pointer._point == marker, "Simulation moved the stationary marker")
	pointer._update_target(Vector2(-10000, -10000))
	check(pointer._point != marker, "Pointer did not follow a new tile")
	hud.clear_selection()
	print("HUD checked %d icons, %d placements and %d effects" % [icons.size(), placed, effects.size()])
	quit(int(failed))
