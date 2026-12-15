extends Control

signal speed_requested(speed: int)

const Art = preload("res://ui/hud_art.gd")
const Icon = Art.Icon
const Transition = preload("res://ui/hud_transition.gd")
const Navigation = preload("res://ui/world_navigation.gd")
const HUD_SCALE := 0.8
const CONTROLS := [
	["Space", "Pause or resume"],
	["1   2   4", "Set game speed"],
	["WASD or drag", "Pan with keys or left / middle drag"],
	["Wheel or + / -", "Zoom in or out"],
	["Home   /   M", "Fit map   /   Toggle minimap"],
	["Right-click", "Inspect a human"],
	["G   /   [   ]", "Find or cycle living humans"],
	["I", "Inspect the person you follow"],
	["F   /   C", "Family tree   /   Population ledger"],
	["P", "Open or close placement tray"],
	["Left-click", "Place selected human or animal"],
	["Esc", "Cancel, close or open the game menu"],
	["F1   /   H", "Controls   /   Hide or show HUD"],
]
const WorldChunks = preload("res://world/chunks/WorldChunks.cs")
const SPEED_ICONS := {0: Icon.PAUSE, 1: Icon.PLAY, 2: Icon.FAST, 4: Icon.FASTEST}
const POPULATION_FIELDS := ["alive", "introduced", "born", "died"]

@onready var _speeds: HBoxContainer = $SpeedDock/Speeds
@onready var _counts: HBoxContainer = $Census/PopulationButton/Counts
@onready var navigation: Navigation = $Navigation
@onready var game_menu := $GameMenu
@onready var _tray_title: Label = $Guide/Contents/Header/Title
@onready var _hint: Label = $Guide/Contents/Hint
@onready var _population_button: Button = $Census/PopulationButton
@onready var _population_panel: PanelContainer = $PopulationPanel
@onready var _population_table: Tree = $PopulationPanel/Contents/PopulationTable
@onready var _supplies: Button = $PopulationPanel/Contents/Supplies
@onready var _delivery: Label = $PopulationPanel/Contents/Delivery
@onready var _population_timer: Timer = $PopulationRefresh

@onready var _farm: TextureRect = $GuideToggle/Landscape
@onready var _falls: TextureRect = $Census/PopulationButton/Landscape

var menu_was_paused := false
var running_speed := 1
var clean_view := false

var _scenery_frame := 0
var _speed_group := ButtonGroup.new()
var _entity_group := ButtonGroup.new()
var _selection: Dictionary = {}
var _placed := 0
var _paused := false
var _population_world: WorldChunks
var _population_revision := -1


func _ready() -> void:
	# Give the scaled HUD a full viewport of layout space so edge anchors stay put.
	scale = Vector2.ONE * HUD_SCALE
	anchor_right = 1.0 / HUD_SCALE
	anchor_bottom = 1.0 / HUD_SCALE
	$Traits.pivot_offset_ratio = Vector2(0.5, 0.5)
	$Traits.scale = Vector2.ONE / HUD_SCALE
	# A wheel event over a panel should never also zoom the world.
	for panel: Control in [$Census, $SpeedDock, $Guide, $GuideToggle, $Traits, $FamilyTree,
			$Help, $MenuButton, $PopulationPanel, $FamilyButton, $Find]:
		panel.mouse_force_pass_scroll_events = false
	for panel: Control in [$Guide, $Traits, $PopulationPanel, $Help, $FamilyTree]:
		panel.visibility_changed.connect(_transition.bind(panel))
	navigation.profile_requested.connect(_show_profile)
	navigation.follow_started.connect(_close_panels)
	$Traits.follow_requested.connect(navigation.follow)
	$Find.icon = Art.icon(Icon.PEOPLE)
	$Find.pressed.connect(navigation.cycle.bind(1))
	$Guide/Contents/Header/Close.pressed.connect($GuideToggle.set_pressed.bind(false))
	$Guide/Contents/Header/Change.pressed.connect(clear_selection)
	$Guide.minimum_size_changed.connect(func() -> void:
		$Guide.offset_top = -80 - $Guide.get_combined_minimum_size().y
		$Guide.offset_bottom = -80)
	$PopulationPanel/Contents/Header/Close.pressed.connect(_population_button.set_pressed.bind(false))
	$MenuButton.icon = Art.icon(Icon.BOOK)
	$MenuButton.pressed.connect(_open_menu)
	game_menu.resume_requested.connect(_resume)
	game_menu.controls_requested.connect(_toggle_help)
	$Help/Contents/Header/Close.pressed.connect(_toggle_help)
	for entry in CONTROLS:
		var key := Label.new()
		key.theme_type_variation = &"Heading"
		key.text = entry[0]
		$Help/Contents/Keys.add_child(key)
		var description := Label.new()
		description.text = entry[1]
		$Help/Contents/Keys.add_child(description)
	if not DisplayServer.accessibility_should_reduce_animation():
		_farm.draw.connect(_draw_smoke)
		_falls.draw.connect(_draw_water)
		$SceneryTimer.timeout.connect(_advance_scenery)
		$SceneryTimer.start()
	_counts.get_node("People").texture = Art.icon(Icon.PEOPLE)
	_counts.get_node("Paw").texture = Art.icon(Icon.PAW)
	$GuideToggle.toggled.connect(_toggle_guide)
	$SpeedDock/Valley.pressed.connect(_toggle_pause)
	_population_button.tooltip_text = "View goals, supplies and population  (C)"
	for control: Button in [_population_button, $SpeedDock/Valley, $GuideToggle]:
		var art: Control = control.get_node("Landscape")
		control.mouse_entered.connect(func() -> void: art.self_modulate = Color(1.14, 1.14, 1.14))
		control.mouse_exited.connect(func() -> void: art.self_modulate = Color.WHITE)
	_supplies.icon = Art.icon(Icon.SCROLL)
	_supplies.add_theme_constant_override("icon_max_width", 24)
	var columns := ["Species", "Alive", "Arrived", "Born", "Died"]
	for index in columns.size():
		_population_table.set_column_title(index, columns[index])
		_population_table.set_column_expand_ratio(index, 6 if index == 0 else 2)
	$Traits/SkillRefresh.timeout.connect(_refresh_skills)
	$FamilyButton.icon = Art.icon(Icon.SPROUT)
	$FamilyButton.pressed.connect(_toggle_family)
	$Traits.family_requested.connect(_open_family)
	$FamilyTree.profile_requested.connect(_show_profile)
	$FamilyTree/More.toggled.connect(func(_expanded: bool) -> void: _update_navigation())
	_population_button.toggled.connect(_toggle_population)
	_population_timer.timeout.connect(_refresh_population)
	_supplies.pressed.connect(_send_supplies)
	_entity_group.allow_unpress = true
	for speed: int in SPEED_ICONS:
		var button := _make_button(_speed_group)
		button.custom_minimum_size = Vector2(53, 36)
		button.icon = Art.icon(SPEED_ICONS[speed])
		button.add_theme_constant_override("icon_max_width", 16)
		button.add_theme_constant_override("h_separation", 1)
		button.text = "" if speed == 0 else "%dx" % speed
		if speed == 0:
			button.icon_alignment = HORIZONTAL_ALIGNMENT_CENTER
		button.tooltip_text = "Pause  (Space)" if speed == 0 else "Run at %dx  (%d)" % [speed, speed]
		button.accessibility_name = button.tooltip_text
		button.button_pressed = speed == 1
		if speed == 0:
			button.pressed.connect(_toggle_pause)
		else:
			button.pressed.connect(_choose_speed.bind(speed))
		_speeds.add_child(button)


func _update_navigation() -> void:
	var expanded: bool = $FamilyTree.visible and $FamilyTree/More.button_pressed
	for dock: Control in [navigation, $Census, $FamilyButton, $Find]:
		dock.visible = not expanded
	navigation.set_covered(($Guide.visible and not has_selection()) or $Help.visible or $Traits.visible or $FamilyTree.visible)


func _transition(panel: Control) -> void:
	_update_navigation()
	if not is_visible_in_tree() or DisplayServer.accessibility_should_reduce_animation():
		return
	var rect := get_global_transform().affine_inverse() * panel.get_global_rect()
	Transition.play(self, Vector2(rect.get_center().x, rect.position.y + 12), panel.visible)
	if panel.visible:
		panel.modulate.a = 0.25
		panel.create_tween().tween_property(panel, "modulate:a", 1.0, 0.14)


func _advance_scenery() -> void:
	if not is_visible_in_tree():
		return
	_scenery_frame = (_scenery_frame + 1) % 48
	_farm.queue_redraw()
	_falls.queue_redraw()


# Keep the effects on the same pixel grid as the landscape sprites.
func _draw_smoke() -> void:
	_farm.draw_set_transform(Vector2.ZERO, 0, _farm.size / _farm.texture.get_size())
	for i in 3:
		var age := (_scenery_frame + 8 * i) % 24
		var x := 12 + floori(age * age / 128.0)
		var width := 2 if age < 16 else 1
		@warning_ignore("integer_division")
		_farm.draw_rect(Rect2i(x - 1, -age / 4, width, 1),
			Color("aca4c9") if age < 16 else Color("70649b"))


func _draw_water() -> void:
	_falls.draw_set_transform(Vector2.ZERO, 0, _falls.size / _falls.texture.get_size())
	for i in 2:
		var y := 11 + (_scenery_frame + 2 * i) % 5
		_falls.draw_rect(Rect2i(42 + 2 * i, y, 1, 1), Color("89e4ff"))
	var splash := _scenery_frame % 3
	_falls.draw_rect(Rect2i(40 - splash, 16 - splash % 2, 1, 1), Color.WHITE)
	_falls.draw_rect(Rect2i(46 + splash, 16 - splash % 2, 1, 1), Color.WHITE)


# Handle Space before a previously clicked button can consume it as ui_accept.
func _input(event: InputEvent) -> void:
	if not event is InputEventKey or not event.pressed or (not clean_view and not is_visible_in_tree()):
		return
	if event.ctrl_pressed or event.alt_pressed or event.meta_pressed:
		return
	if game_menu.visible:
		if $Help.visible and event.keycode in [KEY_TAB, KEY_UP, KEY_DOWN, KEY_LEFT, KEY_RIGHT]:
			get_viewport().set_input_as_handled()
			return
		if event.keycode in [KEY_ESCAPE, KEY_F1]:
			if not event.echo:
				if $Help.visible or event.keycode == KEY_F1:
					_toggle_help()
				else:
					game_menu.back()
			get_viewport().set_input_as_handled()
		return
	if event.echo and event.keycode not in [KEY_PLUS, KEY_EQUAL, KEY_MINUS, KEY_KP_ADD, KEY_KP_SUBTRACT]:
		if event.keycode == KEY_SPACE:
			get_viewport().set_input_as_handled()
		return
	match event.keycode:
		KEY_H:
			_close_panels()
			clean_view = not clean_view
			visible = not clean_view
		KEY_SPACE: _toggle_pause()
		KEY_1, KEY_KP_1: _choose_speed(1)
		KEY_2, KEY_KP_2: _choose_speed(2)
		KEY_4, KEY_KP_4: _choose_speed(4)
		KEY_PLUS, KEY_EQUAL, KEY_KP_ADD: navigation.zoom(1)
		KEY_MINUS, KEY_KP_SUBTRACT: navigation.zoom(-1)
		KEY_HOME: navigation.fit()
		KEY_ESCAPE:
			if clean_view:
				clean_view = false
				show()
			elif has_selection():
				clear_selection()
			elif $Guide.visible or $Help.visible or $Traits.visible or $FamilyTree.visible or _population_panel.visible:
				_close_panels()
			elif navigation.is_following():
				navigation.stop_following()
			else:
				_open_menu()
		_ when clean_view: return
		KEY_M: _toggle($Navigation/MapToggle)
		KEY_G, KEY_BRACKETRIGHT: navigation.cycle(1)
		KEY_BRACKETLEFT: navigation.cycle(-1)
		KEY_I: navigation.inspect()
		KEY_F: _toggle_family()
		KEY_C: _toggle(_population_button)
		KEY_P: _toggle($GuideToggle)
		KEY_F1: _toggle_help()
		_: return
	get_viewport().set_input_as_handled()


func _toggle(button: Button) -> void:
	button.button_pressed = not button.button_pressed


func _choose_speed(speed: int) -> void:
	_paused = speed == 0
	if not _paused:
		running_speed = speed
	var pause: Button = _speeds.get_child(0)
	pause.icon = Art.icon(Icon.PLAY if _paused else Icon.PAUSE)
	pause.tooltip_text = "Resume at %dx  (Space)" % running_speed if _paused else "Pause  (Space)"
	pause.accessibility_name = pause.tooltip_text
	_speeds.get_child(SPEED_ICONS.keys().find(speed)).button_pressed = true
	$SceneryTimer.paused = _paused
	$SpeedDock/Valley/State.text = "PAUSED" if _paused else "RUNNING  %dx" % speed
	speed_requested.emit(speed)


func _toggle_pause() -> void:
	_choose_speed(running_speed if _paused else 0)


func _open_menu() -> void:
	_close_panels()
	menu_was_paused = _paused
	_choose_speed(0)
	navigation.set_process(false)
	game_menu.open()


func _resume() -> void:
	game_menu.hide()
	navigation.set_process(true)
	if not menu_was_paused:
		_choose_speed(running_speed)


func restore_playback(speed: int, paused: bool) -> void:
	running_speed = speed
	_choose_speed(0 if paused else speed)


func _close_panels(except: Button = null) -> void:
	for button: Button in [$GuideToggle, _population_button]:
		if button != except:
			button.button_pressed = false
	$FamilyTree.hide()
	$Help.hide()
	$Traits.display({})


func _toggle_help() -> void:
	var opening: bool = not $Help.visible
	if opening:
		_close_panels()
	$Help.visible = opening
	if game_menu.visible:
		game_menu.show_controls(opening)
		if opening:
			$Help/Contents/Header/Close.grab_focus()


func _toggle_guide(open: bool) -> void:
	if open:
		_close_panels($GuideToggle)
		navigation.stop_following()
	else:
		clear_selection()
	$Guide.visible = open
	$GuideToggle/Title.text = "PLACE  -" if open else "PLACE  +"


func _toggle_family() -> void:
	if $FamilyTree.visible:
		$FamilyTree.hide()
	else:
		_open_family($Traits.inspected_index if $Traits.visible else navigation.following_index)


func _open_family(index: int) -> void:
	if _population_world == null:
		return
	_close_panels()
	$FamilyTree.open(_population_world.GetHumans(), index)


func _show_profile(index: int) -> void:
	show_traits(_population_world.GetHumans().InspectHuman(index))


func show_traits(person: Dictionary) -> void:
	if not person.is_empty():
		_close_panels()
		$Traits.display(person)
	else:
		$FamilyTree.hide()
		$Traits.display({})


func _refresh_skills() -> void:
	if _population_world != null and $Traits.visible:
		$Traits.refresh(_population_world.GetHumans())


func bind_population(world: WorldChunks) -> void:
	_close_panels()
	_population_world = world
	$FamilyTree/More.button_pressed = false
	_population_revision = -1
	_delivery.hide()
	_population_timer.start()
	_refresh_population()


func _toggle_population(open: bool) -> void:
	if open:
		_close_panels(_population_button)
	_population_panel.visible = open
	_population_button.tooltip_text = "Close the population ledger  (C)" if open else "View goals, supplies and population  (C)"
	if open:
		_population_revision = -1
		_refresh_population()


func _refresh_population() -> void:
	if _population_world == null:
		return
	if $FamilyTree.visible:
		$FamilyTree.refresh()
	var revision := _population_world.GetPopulationRevision()
	if revision == _population_revision:
		return
	_population_revision = revision
	var census := _population_world.GetPopulationCensus()
	var alive := 0
	var humans := 0
	for count: Dictionary in census:
		alive += int(count.alive)
		if count.species == "Human":
			humans = count.alive
	_counts.get_node("Humans").text = str(humans)
	$Find.disabled = humans == 0
	_refresh_journey()
	_counts.get_node("Animals").text = str(alive - humans)
	_counts.get_node("Total").text = " | %d" % alive if alive >= 1000 else " | %d total" % alive
	_population_button.accessibility_name = "%d humans, %d animals. Open census" % [humans, alive - humans]
	if not _population_panel.visible:
		return
	_population_table.clear()
	var root := _population_table.create_item()
	for count: Dictionary in census:
		var row := _population_table.create_item(root)
		row.set_text(0, count.species)
		row.set_custom_color(1, Color("8ae7ab"))
		for index in POPULATION_FIELDS.size():
			row.set_text(index + 1, str(count[POPULATION_FIELDS[index]]))
			row.set_text_alignment(index + 1, HORIZONTAL_ALIGNMENT_RIGHT)
		for index in 5:
			row.set_selectable(index, false)


func _refresh_journey() -> void:
	var progress := _population_world.JourneyProgress()
	var generations: int = progress.generations
	var goal := "Raise four generations   ·   %d / 4" % generations
	var hint := "Settlers need food, spare beds and a partner to start a family. Each new generation earns a supply crate."
	if generations >= 4:
		goal = "Legacy secured   ·   %d generations" % generations
		hint = "Your family tree spans four generations! Keep growing it to earn more supplies."
	if $Find.disabled:
		goal = "No settlers left   ·   P to rebuild"
		hint = "Place settlers near one another and close to food. Your family history and supplies are safe."
	navigation.show_goal(goal + "   [C]")
	$PopulationPanel/Contents/Journey.text = goal
	$PopulationPanel/Contents/Hint.text = hint
	_supplies.text = "Send supplies   ·   Crates: %d" % progress.crates
	_supplies.tooltip_text = "Give one meal each to up to %d of the hungriest settlers." % progress.meals
	_supplies.disabled = progress.crates == 0 or $Find.disabled


func _send_supplies() -> void:
	var delivered := _population_world.SendSupplies()
	_delivery.text = "Meals delivered: %d" % delivered if delivered else "No room for supplies yet."
	_delivery.show()
	_refresh_journey()


func populate(options: Array[Dictionary]) -> void:
	clear_selection()
	var grid := $Guide/Contents/Species
	for child in grid.get_children():
		grid.remove_child(child)
		child.queue_free()
	for option in options:
		var button := _make_button(_entity_group)
		button.custom_minimum_size = Vector2(144, 60)
		button.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		button.tooltip_text = "Place on a nearby habitat tree" if option.tree else "Place on open land"
		button.accessibility_name = "Place %s" % option.name
		button.text = option.name
		button.icon = Art.portrait(option.idle_sheet)
		button.expand_icon = true
		button.icon_alignment = HORIZONTAL_ALIGNMENT_CENTER
		button.vertical_icon_alignment = VERTICAL_ALIGNMENT_TOP
		button.texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST
		button.pressed.connect(_select.bind(option, button))
		grid.add_child(button)


func has_selection() -> bool:
	return not _selection.is_empty()


func selected_entity() -> int:
	return _selection.id


func clear_selection() -> void:
	var pressed := _entity_group.get_pressed_button()
	if pressed != null:
		pressed.set_pressed_no_signal(false)
	_selection = {}
	$Guide/Contents/Species.show()
	$Guide/Contents/Header/Change.hide()
	_update_navigation()
	_tray_title.text = "Choose who to place"
	_hint.text = "Select a portrait, then click the map."


func record_placement() -> void:
	_placed += 1
	_update_tool()


func _update_tool() -> void:
	_tray_title.text = "%s   /   %d placed" % [_selection.name, _placed]
	_hint.text = "Click a %s. Right-click or Esc cancels." % ("tree" if _selection.tree else "tile")


func _select(option: Dictionary, button: Button) -> void:
	if not button.button_pressed:
		clear_selection()
		return
	_selection = option
	_placed = 0
	$Guide/Contents/Species.hide()
	$Guide/Contents/Header/Change.show()
	_update_navigation()
	_update_tool()


func _make_button(group: ButtonGroup) -> Button:
	var button := Button.new()
	button.toggle_mode = true
	button.button_group = group
	button.mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND

	return button
