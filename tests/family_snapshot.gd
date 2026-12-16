extends SceneTree

# Read-only exercise of the actual HUD against a saved world. Pass an optional
# snapshot path after --, years to advance in memory, and optional root indices.
var people: Array[Dictionary] = []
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
func _relatives(index: int) -> Dictionary:
	var expected := {index: ""}
	for parent in people[index].parents:
		expected[parent.index] = ""
		var side := "Maternal" if parent.female else "Paternal"
		for grandparent in people[parent.index].parents:
			expected[grandparent.index] = side
			for relative in people[grandparent.index].children:
				if relative.index == parent.index:
					continue
				if expected.get(relative.index, side) != side:
					expected[relative.index] = "Both sides"
				else:
					expected[relative.index] = side
				for cousin in people[relative.index].children:
					expected[cousin.index] = side if expected.get(cousin.index, side) == side else "Both sides"
		for sibling in people[parent.index].children:
			expected[sibling.index] = ""
	for child in people[index].children:
		expected[child.index] = ""
		for parent in people[child.index].parents:
			if not expected.has(parent.index):
				expected[parent.index] = ""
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
	var roots := range(people.size()) if args.size() <= 2 else Array(args.slice(2)).map(func(s): return s.to_int())
	for i in roots:
		var expected := _relatives(i)
		if expected.size() > largest:
			largest = expected.size()
			largest_index = i
		hud.show_traits(humans.InspectFamilyMember(i))
		await process_frame
		var who: String = people[i].full_name
		_check(canvas.get_child_count() == expected.size(), who + ": wrong card count")
		var area: Rect2 = tree.get_node("Branch").get_global_rect().grow(1)
		for j in expected:
			if expected[j] == "":
				var member := canvas.get_node("Person%d" % j) as Control
				_check(area.encloses(member.get_global_rect()), who + ": immediate family clipped")
		var initial_zoom := canvas.scale.x
		for step in 30:
			if area.encloses(canvas.get_global_rect()):
				break
			_click(tree.get_node("ZoomOut"))
		if tree._fit < 0.5 and tree._immediate_family.size.x < canvas.size.x - 40:
			_check(initial_zoom > canvas.scale.x, who + ": did not focus on immediate family")
		_check(area.encloses(canvas.get_global_rect()), who + ": tree not fitted")
		var occupied: Array[Rect2] = []
		for card in canvas.get_children():
			var rect: Rect2 = card.get_rect()
			for other in occupied:
				_check(not rect.intersects(other), who + ": overlapping family cards")
			occupied.append(rect)
		var children: Array = people[i].children
		if not children.is_empty():
			var coparents := {}
			var span: Rect2 = tree._boxes[children[0].index]
			for child in children:
				span = span.merge(tree._boxes[child.index])
				for parent in people[child.index].parents:
					coparents[parent.index] = true
			if coparents.size() == 2:
				var pair: Rect2 = tree._boxes[coparents.keys()[0]].merge(tree._boxes[coparents.keys()[1]])
				_check(is_equal_approx(pair.get_center().x, span.get_center().x), who + ": children off center")
		for j in expected:
			var card := canvas.get_node_or_null("Person%d" % j) as Control
			var context: String = who + " -> " + people[j].full_name
			_check(card != null, context + ": missing card")
			if not card:
				continue
			if expected[j] != "":
				_check(expected[j] in card.accessibility_name, context + ": wrong family side")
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
			_click(card)
			clicks += 1
			_check(profile.inspected_index == j and tree._person.index == j, context + ": wrong profile or tree root")
			var relatives := _relatives(j)
			_check(tree._boxes.size() == relatives.size() and tree._boxes.has_all(relatives.keys()), context + ": wrong relatives after click")
			_check(profile.get_node("Contents/Identity/Details/Vitals").visible != people[j].dead, context + ": vitals")
			_check(profile.get_node("%Follow").visible != people[j].dead, context + ": Follow")
			_check(profile._info.get_node("Generation").text == profile.generation_label(tree._person.generation + 1), context + ": generation")
			if people[j].dead:
				deceased += 1
			if i != j:
				switches += 1
				_click(hud.get_node("%ProfileBack"))
				_check(tree._person.index == i and profile.inspected_index == i, context + ": back failed")
			_check(hud.get_node("%ProfileBack").disabled, context + ": unexpected history")
		_click(hud.get_node("%ProfileClose"))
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
	print("Trees: ", roots.size(), " / clicks: ", clicks, " / switches: ", switches,
		" / deceased clicks: ", deceased, " / sibling clicks: ", siblings, " / half-siblings: ", half_siblings)
	print("Largest: ", largest_index, " / ", largest, " cards; zoom overlaps: ", overlaps, "; failures: ", failures)
	layer.free()
	scene.free()
	quit(0 if failures == 0 else 1)
