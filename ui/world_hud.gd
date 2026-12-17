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
	["Home", "Fit map"],
	["Right-click", "Inspect a human or cancel placement"],
	["[   ]   /   I", "Cycle or inspect while following"],
	["C", "Population ledger"],
	["Left-click", "Choose a portrait, then place on the map"],
	["Esc", "Cancel, close or open the game menu"],
	["F1   /   H", "Controls   /   Hide or show HUD"],
]
const WorldScene = preload("res://world/scene.gd")
const SPEED_ICONS := {0: Icon.PAUSE, 1: Icon.PLAY, 2: Icon.FAST, 4: Icon.FASTEST}
const POPULATION_FIELDS := ["alive", "introduced", "born", "died"]

@onready var _speeds: HBoxContainer = %Speeds
@onready var _counts: HBoxContainer = %PopulationButton/Counts
@onready var navigation: Navigation = $Navigation
@onready var game_menu := $GameMenu
@onready var _population_button: Button = %PopulationButton
@onready var _population_panel: PanelContainer = $PopulationPanel
@onready var _population_table: Tree = $PopulationPanel/Contents/PopulationTable
@onready var _population_timer: Timer = $PopulationRefresh

@onready var _farm: TextureRect = $Toolbar/Farm
@onready var _falls: TextureRect = $Toolbar/Falls

var menu_was_paused := false
var running_speed := 1
var clean_view := false

var _scenery_frame := 0
var _speed_group := ButtonGroup.new()
var _entity_group := ButtonGroup.new()
var _selection: Dictionary = {}
var _paused := false
var _scene: WorldScene
var _population_revision := -1
var _profile_history: Array[Dictionary] = []


func _ready() -> void:
	# Give the scaled HUD a full viewport of layout space so edge anchors stay put.
	scale = Vector2.ONE * HUD_SCALE
	anchor_right = 1.0 / HUD_SCALE
	anchor_bottom = 1.0 / HUD_SCALE
	# A wheel event over a panel should never also zoom the world.
	for panel: Control in [%Traits, %FamilyTree, $Help, $PopulationPanel]:
		panel.mouse_force_pass_scroll_events = false
	for panel: Control in [$Inspection, $PopulationPanel, $Help]:
		panel.visibility_changed.connect(_transition.bind(panel))
	%Clock.texture = Art.icon(Icon.CLOCK)
	$Toolbar.draw.connect(_draw_meadow)
	navigation.profile_requested.connect(_show_profile)
	navigation.follow_started.connect(_close_panels)
	%Traits.follow_requested.connect(navigation.follow)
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
	_population_button.tooltip_text = "View population  (C)"
	_population_button.mouse_entered.connect(func() -> void: _population_button.modulate = Color(1.25, 1.25, 1.25))
	_population_button.mouse_exited.connect(func() -> void: _population_button.modulate = Color.WHITE)
	var columns := ["Species", "Alive", "Arrived", "Born", "Died"]
	for index in columns.size():
		_population_table.set_column_title(index, columns[index])
		_population_table.set_column_expand_ratio(index, 6 if index == 0 else 2)
	%Traits/VitalsRefresh.timeout.connect(_refresh_vitals)
	%ProfileClose.pressed.connect(_close_panels)
	%ProfileBack.pressed.connect(_previous_profile)
	%FamilyTree.profile_requested.connect(_show_family_member)
	_population_button.toggled.connect(_toggle_population)
	_population_timer.timeout.connect(_refresh_population)
	_entity_group.allow_unpress = true
	for speed: int in SPEED_ICONS:
		var button := _make_button(_speed_group)
		button.custom_minimum_size = Vector2(53, 36)
		button.size_flags_horizontal = Control.SIZE_EXPAND_FILL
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


func _transition(panel: Control) -> void:
	if panel == $Inspection and not panel.visible:
		_profile_history.clear()
		%ProfileBack.disabled = true
	navigation.set_covered($Help.visible or $Inspection.visible)
	if not is_visible_in_tree() or DisplayServer.accessibility_should_reduce_animation():
		return
	var rect := get_global_transform().affine_inverse() * panel.get_global_rect()
	Transition.play(self, Vector2(rect.get_center().x, rect.position.y + 12), panel.visible)
	if panel.visible:
		panel.modulate.a = 0.25
		panel.create_tween().tween_property(panel, "modulate:a", 1.0, 0.14)


# Bridge the three landscape sprites with grass sampled from the farm.
# All coordinates here are source pixels, drawn at the same 3x scale as the art.
func _draw_meadow() -> void:
	var strip: Control = $Toolbar
	strip.draw_set_transform(Vector2(0, -39), 0, Vector2(3, 3))
	for gap in [Vector2i(83, 207), Vector2i(293, 424)]:
		for x in range(gap.x, gap.y, 32):
			var width := mini(32, gap.y - x)
			strip.draw_texture_rect_region(_farm.texture, Rect2(x, 9, width, 5), Rect2(34, 9, width, 5))
	for x in [93, 103, 173, 183, 189, 305, 314, 382, 395]:
		strip.draw_texture_rect_region(_farm.texture, Rect2(x, 0, 9, 13), Rect2(75, 0, 9, 13))
	for x in [118, 344]:
		strip.draw_rect(Rect2(x, 8, 31, 2), Color("52243a"))
		strip.draw_rect(Rect2(x, 8, 31, 1), Color("b66836"))
		for post in range(x, x + 31, 6):
			strip.draw_rect(Rect2(post, 7, 2, 4), Color("52243a"))
			strip.draw_rect(Rect2(post, 7, 1, 3), Color("ffc538"))
	for x in [87, 111, 115, 156, 160, 166, 202, 300, 325, 328, 336, 378, 408, 413]:
		strip.draw_rect(Rect2(x, 9, 1, 2), Color("1d8247"))
		strip.draw_rect(Rect2(x, 8, 1, 1), Color("ffda60") if x % 2 else Color("ff92ad"))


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
			elif $Help.visible or $Inspection.visible or _population_panel.visible:
				_close_panels()
			elif navigation.is_following():
				navigation.stop_following()
			else:
				_open_menu()
		_ when clean_view: return
		KEY_BRACKETRIGHT: navigation.cycle(1)
		KEY_BRACKETLEFT: navigation.cycle(-1)
		KEY_I: navigation.inspect()
		KEY_C: _population_button.button_pressed = not _population_button.button_pressed
		KEY_F1: _toggle_help()
		_: return
	get_viewport().set_input_as_handled()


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


func _close_panels(keep_population := false) -> void:
	clear_selection()
	if not keep_population:
		_population_button.button_pressed = false
	$Help.hide()
	$Inspection.hide()
	%Traits.display({})


func _toggle_help() -> void:
	var opening: bool = not $Help.visible
	if opening:
		_close_panels()
	$Help.visible = opening
	if game_menu.visible:
		game_menu.show_controls(opening)
		if opening:
			$Help/Contents/Header/Close.grab_focus()


func _show_profile(index: int) -> void:
	show_traits(_scene._humans.InspectHuman(index))


func _show_family_member(index: int) -> void:
	if index == %Traits.inspected_index:
		return
	var person := _scene._humans.InspectFamilyMember(index)
	if not person.is_empty():
		_profile_history.append(%FamilyTree.view_state())
		%ProfileBack.disabled = false
		%Traits.display(person)
		%FamilyTree.open(_scene, index)


func _previous_profile() -> void:
	if _profile_history.is_empty():
		return
	var state: Dictionary = _profile_history.pop_back()
	%ProfileBack.disabled = _profile_history.is_empty()
	# Reload current data rather than restoring stale vitals or family records.
	%Traits.display(_scene._humans.InspectFamilyMember(state.index))
	%FamilyTree.open(_scene, state.index)
	%FamilyTree.restore_view(state)


func show_traits(person: Dictionary) -> void:
	if person.is_empty():
		$Inspection.hide()
		%Traits.display({})
		return
	_close_panels()
	%Traits.display(person)
	$Inspection.show()
	%FamilyTree.open(_scene, person.index)


func _refresh_vitals() -> void:
	if _scene != null and $Inspection.visible and not _scene.simulation_busy():
		%Traits.refresh(_scene._humans)
		if not %Traits.visible:
			$Inspection.hide()


func bind_population(scene: WorldScene) -> void:
	_close_panels()
	_scene = scene
	_population_revision = -1
	_population_timer.start()
	_refresh_population()


func _toggle_population(open: bool) -> void:
	if open:
		_close_panels(true)
	_population_panel.visible = open
	_population_button.tooltip_text = "Close the population ledger  (C)" if open else "View population  (C)"
	if open:
		_population_revision = -1
		_refresh_population()


func show_climate(conditions: String) -> void:
	$Climate.visible = not conditions.is_empty()
	if $Climate/Conditions.text != conditions:
		$Climate/Conditions.text = conditions
		$Climate.reset_size()


func update_time(year: int, seconds: int) -> void:
	@warning_ignore("integer_division")
	%Elapsed.text = "%02d:%02d:%02d" % [seconds / 3600, seconds / 60 % 60, seconds % 60]
	%Year.text = "Year %d" % year


func _refresh_population() -> void:
	if _scene == null or _scene.simulation_busy():
		return
	if $Inspection.visible:
		%FamilyTree.refresh()
	var revision := _scene._world.GetPopulationRevision()
	if revision == _population_revision:
		return
	_population_revision = revision
	var census := _scene._world.GetPopulationCensus()
	var alive := 0
	var humans := 0
	for count: Dictionary in census:
		alive += int(count.alive)
		if count.species == "Human":
			humans = count.alive
	_counts.get_node("Humans").text = str(humans)
	_counts.get_node("Animals").text = str(alive - humans)
	_population_button.get_node("Total").text = "Population  %d" % alive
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


func populate(options: Array[Dictionary]) -> void:
	clear_selection()
	var row := %Species
	for child in row.get_children():
		row.remove_child(child)
		child.queue_free()
	for option in options:
		var button := _make_button(_entity_group)
		button.custom_minimum_size = Vector2(42, 46)
		button.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		button.tooltip_text = "%s  /  %s" % [option.name, "Habitat tree" if option.tree else "Open land"]
		button.accessibility_name = "Place %s" % option.name
		button.icon = Art.portrait(option.idle_sheet)
		button.expand_icon = true
		button.icon_alignment = HORIZONTAL_ALIGNMENT_CENTER
		button.texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST
		button.pressed.connect(_select.bind(option, button))
		row.add_child(button)


func has_selection() -> bool:
	return not _selection.is_empty()


func selected_entity() -> int:
	return _selection.id


func clear_selection() -> void:
	var pressed := _entity_group.get_pressed_button()
	if pressed != null:
		pressed.set_pressed_no_signal(false)
	_selection = {}


func _select(option: Dictionary, button: Button) -> void:
	if not button.button_pressed:
		clear_selection()
		return
	_close_panels()
	navigation.stop_following()
	button.set_pressed_no_signal(true)
	_selection = option


func _make_button(group: ButtonGroup) -> Button:
	var button := Button.new()
	button.toggle_mode = true
	button.button_group = group
	button.mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND

	return button
