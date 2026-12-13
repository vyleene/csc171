extends Control

signal speed_requested(speed: int)

const Art = preload("res://ui/hud_art.gd")
const Icon = Art.Icon
const Transition = preload("res://ui/hud_transition.gd")
const DOCK_SCALE := 0.85
const WorldChunks = preload("res://world/chunks/WorldChunks.cs")
const SPEED_ICONS := {0: Icon.PAUSE, 1: Icon.PLAY, 2: Icon.FAST, 4: Icon.FASTEST}
const INVALID_COLOR := Color("ff927b")
const POPULATION_FIELDS := ["alive", "introduced", "born", "died"]

@onready var _speeds: HBoxContainer = $SpeedDock/Speeds
@onready var _counts: HBoxContainer = $Census/PopulationButton/Counts
@onready var _hint: PanelContainer = $Hint
@onready var _message: Label = $Hint/Message
@onready var _population_button: Button = $Census/PopulationButton
@onready var _population_panel: PanelContainer = $PopulationPanel
@onready var _population_table: Tree = $PopulationPanel/Contents/PopulationTable
@onready var _export_status: Label = $PopulationPanel/Contents/ExportStatus
@onready var _population_timer: Timer = $PopulationRefresh

@onready var _farm: TextureRect = $GuideToggle/Landscape
@onready var _falls: TextureRect = $Census/PopulationButton/Landscape
var _scenery_frame := 0
var _running_speed := 1
var _speed_group := ButtonGroup.new()
var _entity_group := ButtonGroup.new()
var _selection: Dictionary = {}
var _placement_message := ""
var _population_world: WorldChunks
var _population_revision := -1


func _ready() -> void:
	for dock: Control in [$Census, $PopulationPanel, $SpeedDock, $Guide, $GuideToggle, $Hint]:
		dock.scale = Vector2.ONE * DOCK_SCALE
		dock.pivot_offset_ratio = Vector2(dock.anchor_left, dock.anchor_top)
	for panel: Control in [$Guide, $Traits, $PopulationPanel, $Hint, $FamilyTree]:
		panel.visibility_changed.connect(_transition.bind(panel))
	if not DisplayServer.accessibility_should_reduce_animation():
		_farm.draw.connect(_draw_smoke)
		_falls.draw.connect(_draw_water)
		$SceneryTimer.timeout.connect(_advance_scenery)
		$SceneryTimer.start()
	_counts.get_node("People").texture = Art.icon(Icon.PEOPLE)
	_counts.get_node("Paw").texture = Art.icon(Icon.PAW)
	$GuideToggle.toggled.connect(_toggle_guide)
	$SpeedDock/Valley.pressed.connect(_toggle_pause)
	_population_button.tooltip_text = "Open the population ledger"
	for control: Button in [_population_button, $SpeedDock/Valley, $GuideToggle]:
		var art: Control = control.get_node("Landscape")
		control.mouse_entered.connect(func() -> void: art.self_modulate = Color(1.14, 1.14, 1.14))
		control.mouse_exited.connect(func() -> void: art.self_modulate = Color.WHITE)
	$PopulationPanel/Contents/Export.icon = Art.icon(Icon.SCROLL)
	$PopulationPanel/Contents/Export.add_theme_constant_override("icon_max_width", 24)
	var columns := ["Species", "Alive", "Arrived", "Born", "Died"]
	for index in columns.size():
		_population_table.set_column_title(index, columns[index])
		_population_table.set_column_expand_ratio(index, 6 if index == 0 else 2)
	$Traits/SkillRefresh.timeout.connect(_refresh_skills)
	$FamilyButton.icon = Art.icon(Icon.SPROUT)
	$FamilyButton.pressed.connect(_toggle_family)
	$Traits.family_requested.connect(_open_family)
	$FamilyTree.profile_requested.connect(func(index: int) -> void:
		show_traits(_population_world.GetHumans().InspectHuman(index)))
	_population_button.toggled.connect(_toggle_population)
	_population_timer.timeout.connect(_refresh_population)
	$PopulationPanel/Contents/Export.pressed.connect(_export_population)
	_entity_group.allow_unpress = true
	for speed: int in SPEED_ICONS:
		var button := _make_button(_speed_group)
		button.custom_minimum_size = Vector2(49, 34)
		button.icon = Art.icon(SPEED_ICONS[speed])
		button.add_theme_constant_override("icon_max_width", 16)
		button.add_theme_constant_override("h_separation", 1)
		button.text = "" if speed == 0 else "%dx" % speed
		if speed == 0:
			button.icon_alignment = HORIZONTAL_ALIGNMENT_CENTER
		button.tooltip_text = "Pause simulation" if speed == 0 else "%s simulation speed" % button.text
		button.accessibility_name = button.tooltip_text
		button.button_pressed = speed == 1
		button.pressed.connect(_choose_speed.bind(speed))
		_speeds.add_child(button)


func _transition(panel: Control) -> void:
	if not is_visible_in_tree() or DisplayServer.accessibility_should_reduce_animation():
		return
	var rect := panel.get_global_rect()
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


func _unhandled_key_input(event: InputEvent) -> void:
	if is_visible_in_tree() and event.is_action_pressed(&"ui_cancel") and not has_selection():
		if _population_panel.visible:
			_population_button.button_pressed = false
			get_viewport().set_input_as_handled()


func _choose_speed(speed: int) -> void:
	if speed > 0:
		_running_speed = speed
	$SceneryTimer.paused = speed == 0
	$SpeedDock/Valley/State.text = "PAUSED" if speed == 0 else "RUNNING  %dx" % speed
	speed_requested.emit(speed)


func _toggle_pause() -> void:
	var speed := _running_speed if _speeds.get_child(0).button_pressed else 0
	_speeds.get_child(SPEED_ICONS.keys().find(speed)).button_pressed = true
	_choose_speed(speed)


func _toggle_guide(open: bool) -> void:
	$Guide.visible = open
	$GuideToggle/Title.text = "PLACE  -" if open else "PLACE  +"
	$GuideToggle.position.x = $Guide.position.x + ($Guide.size.x - $GuideToggle.size.x) * DOCK_SCALE / 2 if open else 14.0
	$GuideToggle.offset_top = -16 - $Guide.size.y * DOCK_SCALE - 49 if open else -68
	$GuideToggle.offset_bottom = $GuideToggle.offset_top + 54
	if open:
		show_traits({})
	if not open:
		clear_selection()


func _toggle_family() -> void:
	if $FamilyTree.visible:
		$FamilyTree.hide()
	else:
		_open_family(-1)


func _open_family(index: int) -> void:
	if _population_world == null:
		return
	$GuideToggle.button_pressed = false
	_population_button.button_pressed = false
	$Traits.display({})
	$FamilyTree.open(_population_world.GetHumans(), index)


func show_traits(person: Dictionary) -> void:
	$FamilyTree.hide()
	if not person.is_empty():
		$GuideToggle.button_pressed = false
		_population_button.button_pressed = false
	$Traits.display(person)


func _refresh_skills() -> void:
	if _population_world != null and $Traits.visible:
		$Traits.refresh(_population_world.GetHumans())


func bind_population(world: WorldChunks) -> void:
	show_traits({})
	_population_world = world
	$FamilyTree/More.button_pressed = false
	_population_revision = -1
	_export_status.hide()
	_population_timer.start()
	_refresh_population()


func _toggle_population(open: bool) -> void:
	if open:
		show_traits({})
	_population_panel.visible = open
	_population_button.tooltip_text = "Close the population ledger" if open else "Open the population ledger"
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


func _export_population() -> void:
	if _population_world == null:
		return
	var path := _population_world.ExportPopulationLog()
	_export_status.text = "Could not export CSV." if path.is_empty() else "Saved: " + path.get_file()
	_export_status.tooltip_text = path
	_export_status.show()


func populate(options: Array[Dictionary]) -> void:
	clear_selection()
	for page in [$Guide/Meadows, $Guide/Wilds]:
		for child in page.get_children():
			page.remove_child(child)
			child.queue_free()
	for option in options:
		var button := _make_button(_entity_group)
		button.custom_minimum_size = Vector2(46, 44)
		button.tooltip_text = option.name
		button.accessibility_name = "Place %s" % option.name
		var portrait := TextureRect.new()
		portrait.texture = Art.portrait(option.idle_sheet)
		portrait.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
		portrait.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
		portrait.texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST
		portrait.mouse_filter = Control.MOUSE_FILTER_IGNORE
		button.add_child(portrait)
		portrait.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
		portrait.offset_left = 6.0
		portrait.offset_right = -6.0
		portrait.offset_top = 6.0
		portrait.offset_bottom = -7.0
		button.pressed.connect(_select.bind(option, button))
		var meadow: bool = option.tree or option.name in ["Human", "Chicken", "Sheep", "Cow", "Pig", "Doe", "Stag"]
		var page: GridContainer = $Guide/Meadows if meadow else $Guide/Wilds
		page.add_child(button)


func has_selection() -> bool:
	return not _selection.is_empty()


func selected_entity() -> int:
	return _selection.id


func clear_selection() -> void:
	var pressed := _entity_group.get_pressed_button()
	if pressed != null:
		pressed.set_pressed_no_signal(false)
	_selection = {}
	_placement_message = ""
	_hint.hide()


func placement_feedback(placed: bool, reason := "") -> void:
	var target := "perch" if _selection.tree else "tile"
	var action := "Click to use the marked %s" % target if placed else reason
	var message := "%s   /   Esc cancels\n%s" % [_selection.name, action]
	if message == _placement_message:
		return
	_placement_message = message
	_message.text = message
	_message.add_theme_color_override("font_color", Color("fff0ce") if placed else INVALID_COLOR)


func _select(option: Dictionary, button: Button) -> void:
	if not button.button_pressed:
		clear_selection()
		return
	_selection = option
	placement_feedback(true)
	_hint.show()


func _make_button(group: ButtonGroup) -> Button:
	var button := Button.new()
	button.toggle_mode = true
	button.button_group = group
	button.mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND

	return button
