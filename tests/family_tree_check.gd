extends SceneTree


func _initialize() -> void:
	_run.call_deferred()


func _check_catalog(profile, humans) -> void:
	var person: Dictionary = humans.InspectHuman(0)
	var family: Dictionary = humans.InspectFamily(0)
	profile.display(person)
	var grid: GridContainer = profile.get_node("Contents/TraitScroll/Named")
	var tabs := profile.get_node("Contents/Tabs") as HBoxContainer
	tabs.get_node("Catalog").pressed.emit()
	await process_frame
	assert(grid.get_child_count() == 48 and person.catalog.size() == 48)
	assert(grid.size.y > grid.get_parent().size.y and grid.size.x <= grid.get_parent().size.x)
	var seen := {}
	for badge: Button in grid.get_children():
		var key := badge.text.trim_suffix(" *")
		var info: Dictionary = person.catalog[key]
		assert(badge.text.ends_with(" *") == person.traits.has(key))
		assert(badge.tooltip_text.contains(info.effect) and badge.tooltip_text.contains("Roll "))
		if info.opposite:
			assert(badge.tooltip_text.contains(info.opposite) and person.catalog[info.opposite].opposite == key)
		if person.traits.has(key):
			assert(family.trait_icons[key] == info.icon)
		var icon := badge.icon as AtlasTexture
		assert(icon.atlas.get_size() == Vector2(96, 96) and icon.region.size == Vector2(24, 24))
		var image := icon.atlas.get_image().get_region(Rect2i(icon.region))
		assert(Rect2i(1, 1, 22, 22).encloses(image.get_used_rect()) and image.get_used_rect().has_area())
		var digest := image.get_data().hex_encode()
		assert(not seen.has(digest))
		seen[digest] = true
	grid.get_child(47).pressed.emit()
	assert(profile.get_node("Contents/Detail").text.contains("Late Bloomer"))
	tabs.get_node("Traits").pressed.emit()
	assert(grid.get_child_count() == maxi(1, person.traits.size()))
	profile.display({})


# Keep the layout check independent of birth timing.
class DeepFamily:
	var focus: Dictionary
	var relatives := []

	func FamilySummary() -> Dictionary:
		return {"count": 12, "latest": 11}

	func InspectFamily(_index: int) -> Dictionary:
		return focus

	func FamilyLineage(_index: int) -> Array:
		return relatives


func _check_deep_tree(tree, sample: Dictionary) -> void:
	var family := DeepFamily.new()
	family.focus = sample.duplicate(true)
	family.focus.generation = 3
	family.focus.index = 4
	family.focus.parents = [{"index": 2}, {"index": 3}]
	family.focus.children = [{"index": 5}]
	# Parents from G2 and G0, with five grandchildren in G5.
	for i in 12:
		if i == 4:
			continue
		var card := sample.duplicate()
		card.index = i
		card.generation = [0, 1, 2, 0, 3, 4, 5, 5, 5, 5, 5, 6][i]
		card.distance = -1 if i == 3 else card.generation - 3
		card.parent_ids = [[], [0], [1], [], [], [4], [5], [5], [5], [5], [5], [10]][i]
		family.relatives.append(card)
	tree.open(family, 4)
	await process_frame
	await process_frame
	var scroll := tree.get_node("Branch/Scroll") as ScrollContainer
	assert(scroll.get_node("Canvas").get_child_count() == 13)
	assert(scroll.scroll_vertical > 0 and scroll.scroll_horizontal > 0)
	assert(scroll.get_global_rect().encloses(scroll.get_node("Canvas/Person4").get_global_rect()))
	assert(tree._edges.has(Vector2i(3, 4)) and tree._edges.has(Vector2i(10, 11)))
	assert(tree._boxes[0].position.y < tree._boxes[2].position.y)
	assert(tree._boxes[11].position.y > tree._boxes[5].position.y)
	tree.hide()


func _run() -> void:
	var main := preload("res://Main.tscn").instantiate()
	root.add_child(main)
	main.get_node("Interface/WorldSetup").hide()
	var hud := main.get_node("Interface/WorldHUD")
	hud.get_node("WorldPointer").set_process(false)
	var tree := hud.get_node("FamilyTree")
	hud.show()
	var world = main._world
	var bounds: Rect2i = world.GenerateWithGenetics("42", Vector2i(256, 256), true)
	var humans = world.GetHumans()
	var names := ["Kenji Gloria", "Lex Cabasag", "Francis Gerondio", "Calvyn Adeva"]
	for i in names.size():
		assert(humans.InspectFamily(2 * i + 1).full_name == names[i])
	hud.bind_population(world)
	await _check_catalog(hud.get_node("Traits"), humans)
	hud.get_node("FamilyButton").pressed.emit()
	assert(tree.visible and tree._person.origin == "Founder")
	var founder_name: String = tree._person.full_name
	var more := tree.get_node("More") as Button
	assert(not more.button_pressed and not tree.get_node("Summary").visible)
	assert(tree.size.x == 492 and not tree.get_node("Numbers").visible)
	assert(tree.get_node("Latest").disabled)
	# Long inherited surnames must stay inside the narrowest card.
	var sample: Dictionary = tree._person.duplicate()
	sample.index = 999
	sample.given_name = "Sammy"
	sample.family_name = "Ditanongun"
	sample.full_name = "Sammy Ditanongun"
	tree._card(sample, Rect2(0, 0, 140, 86), "Son", Color.WHITE)
	var card := tree.get_node("Branch/Scroll/Canvas/Person999") as Button
	for label in card.get_children():
		if label is Label:
			assert(label.position.x + label.size.x * label.scale.x <= card.size.x)
	tree._branch()
	# Keep the tree open across births. Only the latest-birth button should move focus.
	for tick in 360 * 60:
		world.AdvanceSimulation(1.0 / 60)
	hud._refresh_population()
	assert(tree._person.index == 0 and not tree.get_node("Latest").disabled)
	tree.get_node("Latest").pressed.emit()
	var child: Dictionary = tree._person
	assert(child.origin == "Birth" and child.parents.size() == 2)
	assert(child.family_name in [child.parents[0].family_name, child.parents[1].family_name])
	assert(child.full_name == child.given_name + " " + child.family_name)
	assert(child.pairs >= 1 and child.probability > 0 and child.probability <= 1)
	assert(child.has("father_mask") and child.generation == 1)
	assert(not tree.get_node("Details").visible)
	more.button_pressed = true
	assert(tree.size.x == 984 and tree.get_node("Numbers").visible)
	assert(tree.get_node("Numbers").get_child_count() == 65)
	var mother: Dictionary = child.parents[0]
	assert(mother.female and not child.parents[1].female)
	tree.get_node("Branch/Scroll/Canvas/Person%d" % mother.index).pressed.emit()
	assert(tree._person.index == mother.index and not tree._person.children.is_empty())
	tree.get_node("Branch/Scroll/Canvas/Person%d" % child.index).pressed.emit()
	assert(tree._person.index == child.index)
	tree.get_node("Generations").pressed.emit()
	assert(tree.get_node("Cohorts/Rows").get_child_count() == 2)
	tree.get_node("Cohorts/Rows").get_child(0).pressed.emit()
	assert(tree._person.generation == 0)
	tree.get_node("Cohorts/Rows").get_child(1).pressed.emit()
	assert(tree._person.generation == 1 and tree.get_node("Averages").visible)
	more.button_pressed = false
	assert(not tree.get_node("Averages").visible and not tree.get_node("Cohorts").visible)
	more.button_pressed = true
	assert(tree.get_node("Averages").visible and tree._person.index == child.index)
	more.button_pressed = false
	tree.get_node("Profile").pressed.emit()
	assert(not tree.visible and hud.get_node("Traits").inspected_index == child.index)
	assert(hud.get_node("Traits/Contents/Header/Info/Line/Title").text == child.full_name)
	hud.get_node("Traits/Contents/Header/Info/Line/Family").pressed.emit()
	assert(tree.visible and tree._person.index == child.index)
	if "--preview" in OS.get_cmdline_user_args():
		for tick in (1800 - 360) * 60:
			world.AdvanceSimulation(1.0 / 60)
		hud._refresh_population()
		tree.open(humans, 8)
		main._renderer.show()
		main._present_world(bounds)
		main.set_physics_process(false)
		main._camera.zoom = Vector2.ONE
		main._constrain_camera()
		await create_timer(1).timeout
		await RenderingServer.frame_post_draw
		root.get_texture().get_image().save_png("res://.godot/stability/simple-preview.png")
		more.button_pressed = true
		await RenderingServer.frame_post_draw
		root.get_texture().get_image().save_png("res://.godot/stability/family-preview.png")
		tree.get_node("Generations").pressed.emit()
		await RenderingServer.frame_post_draw
		root.get_texture().get_image().save_png("res://.godot/stability/generations-preview.png")
	tree.get_node("Close").pressed.emit()
	assert(not tree.visible)
	await _check_deep_tree(tree, sample)
	more.button_pressed = true
	world.Generate("42", Vector2i(256, 256))
	hud.bind_population(world)
	assert(world.GetHumans().InspectFamily(0).full_name == founder_name)
	for tick in 360 * 60:
		world.AdvanceSimulation(1.0 / 60)
	hud.get_node("FamilyButton").pressed.emit()
	assert(tree._person.origin == "Birth" and not tree._person.has("father_mask"))
	assert(not more.button_pressed)
	more.button_pressed = true
	assert(tree.get_node("Description").text.contains("Non-GA"))
	print("Family tree checks passed.")
	quit()
