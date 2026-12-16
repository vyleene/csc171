extends SceneTree

# Exercise the HUD against a real world while paused and across speed changes.
const Scene = preload("res://world/world.tscn")
const HUD = preload("res://ui/world_hud.tscn")


func _initialize() -> void:
	_run.call_deferred()


func _click(control: Control, drag := Vector2.ZERO) -> void:
	var point := control.get_global_rect().get_center()
	var hover := InputEventMouseMotion.new()
	hover.position = point
	hover.global_position = point
	root.push_input(hover, true)
	for down in [true, false]:
		if not down and drag != Vector2.ZERO:
			point += drag
			var motion := InputEventMouseMotion.new()
			motion.position = point
			motion.relative = drag
			motion.button_mask = MOUSE_BUTTON_MASK_LEFT
			root.push_input(motion, true)
		var click := InputEventMouseButton.new()
		click.button_index = MOUSE_BUTTON_LEFT
		click.pressed = down
		click.position = point
		click.global_position = point
		root.push_input(click, true)


func _run() -> void:
	var scene := Scene.instantiate()
	root.add_child(scene)
	var world = scene._world
	scene._present_world(world.Generate("kinfield", Vector2i(128, 128), 22))
	var hud := HUD.instantiate()
	var interface_layer := CanvasLayer.new()
	root.add_child(interface_layer)
	interface_layer.add_child(hud)
	hud.navigation.bind(scene)
	hud.bind_population(scene)
	scene._set_simulation_speed(0)
	var panel := preload("res://ui/evolution.tscn").instantiate()
	hud.add_child(panel)
	var table: Tree = panel.get_node("Contents/Table")
	panel.open(scene)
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
	panel.hide()
	panel.open(scene)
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
	panel.hide()
	hud._show_profile(0)
	var profile := hud.get_node("%Traits")
	profile.refresh(scene._humans)
	passed = passed and profile.get_node("Contents/Rows").get_child_count() == 3
	for group in profile.get_node("Contents/Rows").get_children():
		passed = passed and group.get_child(1).get_child_count() == 4
	var traits: Dictionary = scene._humans.InspectHuman(0).traits
	var badges := profile.get_node("%Badges")
	passed = passed and badges.get_child_count() == maxi(1, traits.size())
	for badge in badges.get_children():
		if not traits.is_empty():
			passed = passed and traits.has(badge.accessibility_name) and not badge.tooltip_text.is_empty()
	passed = passed and hud.get_node("%FamilyTree").is_visible_in_tree()
	passed = passed and hud.get_node("%FamilyTree")._person.index == 0
	world.AdvanceSteps(1.0 / 30, 20 * 1080 - 1260)
	var latest: int = scene._humans.FamilySummary().latest
	passed = passed and latest >= 0
	panel.open(scene)
	panel._select(3)
	var first := table.get_root().get_first_child()
	passed = passed and "effective" in panel._summary.text and "%" in first.get_text(4)
	var origin_index: int = first.get_metadata(0)
	var requested := []
	panel.family_requested.connect(func(index: int) -> void: requested.append(index))
	first.select(0)
	table.item_activated.emit()
	passed = passed and requested == [origin_index]
	panel.hide()
	hud._show_profile(latest)
	await process_frame
	var tree := hud.get_node("%FamilyTree")
	var canvas: Control = tree.get_node("Branch/Canvas")
	passed = passed and tree.is_visible_in_tree() and tree._person.index == latest
	passed = passed and canvas.get_child_count() == scene._humans.FamilyLineage(latest).size() + 1
	passed = passed and tree.get_node("Branch").get_global_rect().grow(1).encloses(canvas.get_global_rect())
	var fitted := canvas.scale.x
	passed = passed and fitted <= 1.0
	_click(tree.get_node("ZoomIn"))
	passed = passed and canvas.scale.x > fitted
	var parent_index: int = tree._person.parents[0].index
	var partner_index: int = tree._person.parents[1].index
	var parent_card: Control = canvas.get_node("Person%d" % parent_index)
	_click(parent_card, Vector2(18, 10))
	passed = passed and profile.inspected_index == latest
	var view := canvas.get_transform()
	var original_cards := canvas.get_children()
	_click(parent_card)
	passed = passed and profile.inspected_index == parent_index and tree._person.index == latest
	passed = passed and tree._selected_index == parent_index and canvas.get_transform() == view
	passed = passed and canvas.get_children() == original_cards
	_click(tree.get_node("ZoomOut"))
	passed = passed and is_equal_approx(canvas.scale.x, fitted)

	# Both parents are related to the child, but not to each other. Switching
	# profiles must compare against the tree root rather than the last selection.
	hud._show_profile(parent_index)
	await process_frame
	original_cards = canvas.get_children()
	view = canvas.get_transform()
	var partner_card: Control = canvas.get_node("Person%d" % partner_index)
	passed = passed and "Partner" in partner_card.accessibility_name
	var child_card: Control = canvas.get_node("Person%d" % latest)
	for parent in scene._humans.InspectFamily(latest).parents:
		passed = passed and parent.full_name in child_card.tooltip_text
	_click(child_card)
	passed = passed and profile.inspected_index == latest and tree._person.index == parent_index
	passed = passed and canvas.get_children() == original_cards and canvas.get_transform() == view
	_click(partner_card)
	passed = passed and profile.inspected_index == partner_index and tree._person.index == partner_index
	passed = passed and tree._selected_index == partner_index
	passed = passed and "Partner" in canvas.get_node("Person%d" % parent_index).accessibility_name
	_click(canvas.get_node("Person%d" % latest))
	passed = passed and profile.inspected_index == latest and tree._person.index == partner_index
	# Opening a child's tree directly must retain their siblings, once per person.
	var checked_siblings := false
	for i in 22:
		var children: Array = scene._humans.InspectFamily(i).children
		if children.size() < 2:
			continue
		var first_child: int = children[0].index
		var sibling: Dictionary = children[1]
		hud._show_profile(first_child)
		await process_frame
		var sibling_card: Control = canvas.get_node("Person%d" % sibling.index)
		var role := "Sister" if sibling.female else "Brother"
		passed = passed and sibling_card.accessibility_name.begins_with(role)
		passed = passed and sibling_card.position.y == canvas.get_node("Person%d" % first_child).position.y
		passed = passed and canvas.get_child_count() == tree._boxes.size()
		original_cards = canvas.get_children()
		_click(sibling_card)
		passed = passed and profile.inspected_index == sibling.index and tree._person.index == first_child
		passed = passed and canvas.get_children() == original_cards
		checked_siblings = true
		break
	passed = passed and checked_siblings
	tree.get_node("Close").pressed.emit()
	passed = passed and not profile.is_visible_in_tree() and not hud.get_node("%FamilyTree").is_visible_in_tree()
	interface_layer.free()
	scene.free()
	if passed:
		print("Evolution HUD and yearly sampling checks passed.")
	else:
		push_error("Evolution HUD check failed.")
	quit(0 if passed else 1)
