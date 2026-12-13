extends SceneTree


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	for use_ga in [true, false]:
		var main := preload("res://Main.tscn").instantiate()
		root.add_child(main)
		var setup := main.get_node("Interface/WorldSetup")
		var settings := setup.get_node("WorldSettings")
		setup.get_node("MainMenu/%Play").pressed.emit()
		if not settings.get_node("%NonGA").button_pressed:
			push_error("New worlds must default to Non-GA.")
			quit(1)
			return
		settings.get_node("%Seed").text = "42"
		settings.get_node("%Small").button_pressed = true
		settings.get_node("%GA").button_pressed = true
		if not use_ga:
			settings.get_node("%NonGA").button_pressed = true
		var hint: String = settings.get_node("%TraitHint").text
		if not hint.contains("inherit" if use_ga else "first eligible"):
			push_error("Trait description did not follow the selected mode.")
			quit(1)
			return
		settings.get_node("%LoadWorld").pressed.emit()
		var deadline := Time.get_ticks_msec() + 30000
		while not main.get_node("Interface/WorldHUD").visible:
			if Time.get_ticks_msec() > deadline:
				push_error("World Settings did not load a world.")
				quit(1)
				return
			await process_frame
		if main._world.GetHumans().IsGeneticAlgorithmEnabled() != use_ga:
			push_error("World Settings and the active family rules disagree.")
			quit(1)
			return
		main.queue_free()
		await process_frame
	print("GA settings checks passed.")
	quit()
