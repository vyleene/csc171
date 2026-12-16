extends SceneTree

# Read-only exercise of the actual HUD against a saved world. Pass an optional
# snapshot path after -- and a number of years to advance in memory.
var people: Array[Dictionary] = []
var ancestors: Array[Dictionary] = []
var failures := 0
var clicks := 0
var switches := 0
var deceased := 0
var siblings := 0
var half_siblings := 0
var largest := 0
var largest_index := -1
var overlaps := 0


func _initialize() -> void:
	_run.call_deferred()


func _check(ok: bool, message: String) -> void:
	if not ok:
		failures += 1
		if failures <= 12:
			push_error(message)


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
			motion.global_position = point
			motion.relative = drag
			motion.button_mask = MOUSE_BUTTON_MASK_LEFT
			root.push_input(motion, true)
		var event := InputEventMouseButton.new()
		event.button_index = MOUSE_BUTTON_LEFT
		event.pressed = down
		event.position = point
		event.global_position = point
		root.push_input(event, true)


# Build an independent reference from the saved parent links, not FamilyLineage.
func _walk(index: int, direction: String) -> Dictionary:
	var seen := {}
	var pending := [index]
	while not pending.is_empty():
		var current: int = pending.pop_back()
		if seen.has(current):
			continue
		seen[current] = true
		for relative in people[current][direction]:
			pending.append(relative.index)
	return seen


func _relatives(index: int) -> Dictionary:
	var expected := ancestors[index].duplicate()
	var descendants := _walk(index, "children")
	for parent in people[index].parents:
		for sibling in people[parent.index].children:
			descendants[sibling.index] = true
	for member in descendants:
		expected[member] = true
		for parent in people[member].parents:
			expected[parent.index] = true
	return expected


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	var path := ProjectSettings.globalize_path(args[0] if args.size() else "user://world.kinfield")
	var scene := preload("res://world/world.tscn").instantiate()
	root.add_child(scene)
	var world = scene._world
	var info: Dictionary = world.ReadSave(path)
	var bounds: Rect2i = world.RestoreGame()
	if info.is_empty() or not bounds.has_area():
		push_error("Could not restore snapshot: " + path)
		scene.free()
		quit(1)
		return
	scene._present_world(bounds)
	scene._set_simulation_speed(0)
	if args.size() > 1:
		world.AdvanceSteps(1.0 / 30, args[1].to_int() * 1080)
	var layer := CanvasLayer.new()
	root.add_child(layer)
	var hud = preload("res://ui/world_hud.tscn").instantiate()
	layer.add_child(hud)
	hud.navigation.bind(scene)
	hud.bind_population(scene)
	var tree = hud.get_node("%FamilyTree")
	var canvas: Control = tree.get_node("Branch/Canvas")
	var profile = hud.get_node("%Traits")
	var humans = scene._humans
	var summary: Dictionary = humans.FamilySummary()
	print("Year ", humans.WorldYear(), " / ", summary)
	for i in summary.count:
		people.append(humans.InspectFamily(i))
	for i in people.size():
		ancestors.append(_walk(i, "parents"))
	for i in people.size():
		var expected := _relatives(i)
		if expected.size() > largest:
			largest = expected.size()
			largest_index = i
		hud.show_traits(humans.InspectFamilyMember(i))
		await process_frame
		var who: String = people[i].full_name
		_check(canvas.get_child_count() == expected.size(), who + ": wrong card count")
		var area: Rect2 = tree.get_node("Branch").get_global_rect().grow(1)
		_check(area.encloses(canvas.get_global_rect()), who + ": tree not fitted")
		for j in expected:
			var card := canvas.get_node_or_null("Person%d" % j) as Control
			var context: String = who + " -> " + people[j].full_name
			_check(card != null, context + ": missing card")
			if not card:
				continue
			var shared := 0
			for parent in people[j].parents:
				if people[i].parents.any(func(p): return p.index == parent.index):
					shared += 1
			if i != j and shared > 0:
				siblings += 1
				var role := "Sister" if people[j].female else "Brother"
				if shared == 1:
					half_siblings += 1
					role = "Half-" + role.to_lower()
				_check(card.accessibility_name.begins_with(role), context + ": incorrect sibling role")
			if not card.accessibility_name.begins_with("Partner"):
				for parent in people[j].parents:
					_check(parent.full_name in card.tooltip_text, context + ": missing parent name")
			for button in [tree.get_node("ZoomIn"), tree.get_node("ZoomOut")]:
				var overlap := card.get_global_rect().intersection(button.get_global_rect())
				if overlap.has_area():
					overlaps += 1
					print(context, " ", button.name, " covers %.1f%%" % (100 * overlap.get_area() / card.get_global_rect().get_area()))
			var related := ancestors[i].keys().any(func(a): return ancestors[j].has(a))
			var before := canvas.get_transform()
			var cards := canvas.get_children()
			_click(card)
			clicks += 1
			_check(profile.inspected_index == j and tree._selected_index == j, context + ": selection failed")
			_check(tree._person.index == (i if related else j), context + ": wrong tree root")
			_check(profile.get_node("Contents/Vitals").visible != people[j].dead, context + ": vitals")
			_check(profile.get_node("Contents/Header/Info/Line/Follow").visible != people[j].dead, context + ": Follow")
			if people[j].dead:
				deceased += 1
			if related:
				_check(canvas.get_children() == cards and canvas.get_transform() == before, context + ": tree moved")
			else:
				switches += 1
				hud.show_traits(humans.InspectFamilyMember(i))
		_click(tree.get_node("Close"))
		_check(not tree.is_visible_in_tree(), who + ": failed to close")
	if largest_index >= 0:
		hud.show_traits(humans.InspectFamilyMember(largest_index))
		await process_frame
		var fit := canvas.scale.x
		for step in 30:
			_click(tree.get_node("ZoomIn"))
		_check(is_equal_approx(canvas.scale.x, tree.MAX_ZOOM), "Zoom-in limit")
		var origin := canvas.position
		_click(tree.get_node("Branch"), Vector2(70, 32))
		if (canvas.size * canvas.scale - tree._view.size).maxf(0) != Vector2.ZERO:
			_check(canvas.position != origin, "Pan did not move the enlarged tree")
		_check(profile.inspected_index == largest_index, "Drag selected another profile")
		for step in 30:
			_click(tree.get_node("ZoomOut"))
		_check(canvas.scale.x <= fit + 0.001, "Zoom-out limit")
	print("Trees: ", people.size(), " / clicks: ", clicks, " / switches: ", switches,
		" / deceased clicks: ", deceased, " / sibling clicks: ", siblings, " / half-siblings: ", half_siblings)
	print("Largest: ", largest_index, " / ", largest, " cards; zoom overlaps: ", overlaps, "; failures: ", failures)
	layer.free()
	scene.free()
	quit(0 if failures == 0 else 1)
