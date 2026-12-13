extends SceneTree


func _initialize() -> void:
	_run.call_deferred()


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
	hud.bind_population(world)
	hud.get_node("FamilyButton").pressed.emit()
	assert(tree.visible and tree._person.origin == "Founder")
	var more := tree.get_node("More") as Button
	assert(not more.button_pressed and not tree.get_node("Summary").visible)
	assert(tree.size.x == 492 and not tree.get_node("Numbers").visible)
	assert(tree.get_node("Latest").disabled)
	# Keep the tree open across births. Only the latest-birth button should move focus.
	for tick in 360 * 60:
		world.AdvanceSimulation(1.0 / 60)
	hud._refresh_population()
	assert(tree._person.index == 0 and not tree.get_node("Latest").disabled)
	tree.get_node("Latest").pressed.emit()
	var child: Dictionary = tree._person
	assert(child.origin == "Birth" and child.parents.size() == 2)
	assert(child.pairs >= 1 and child.probability > 0 and child.probability <= 1)
	assert(child.has("father_mask") and child.generation == 1)
	assert(not tree.get_node("Details").visible)
	more.button_pressed = true
	assert(tree.size.x == 984 and tree.get_node("Numbers").visible)
	assert(tree.get_node("Numbers").get_child_count() == 65)
	var mother: Dictionary = child.parents[0]
	assert(mother.female and not child.parents[1].female)
	tree.get_node("Branch/Person%d" % mother.index).pressed.emit()
	assert(tree._person.index == mother.index and not tree._person.children.is_empty())
	tree.get_node("Branch/Person%d" % child.index).pressed.emit()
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
	more.button_pressed = true
	world.Generate("42", Vector2i(256, 256))
	hud.bind_population(world)
	for tick in 360 * 60:
		world.AdvanceSimulation(1.0 / 60)
	hud.get_node("FamilyButton").pressed.emit()
	assert(tree._person.origin == "Birth" and not tree._person.has("father_mask"))
	assert(not more.button_pressed)
	more.button_pressed = true
	assert(tree.get_node("Description").text.contains("Non-GA"))
	print("Family tree checks passed.")
	quit()
