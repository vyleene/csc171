extends Control

signal speed_requested(speed: int)

const SpriteSheets = preload("res://world/entities/rendering/animal_sprite_sheets.gd")
const WorldChunks = preload("res://world/chunks/WorldChunks.cs")
const SPEED_LABELS := {0: "Pause", 1: "x1", 2: "x2", 4: "x4"}
const INVALID_COLOR := Color(1.0, 0.72, 0.56)
const POPULATION_FIELDS := ["alive", "introduced", "born", "died"]

@onready var _speeds: HBoxContainer = $SpeedDock/Speeds
@onready var _entities: HBoxContainer = $PlacementDock/Palette/Contents/Entities
@onready var _hint: PanelContainer = $PlacementDock/Hint
@onready var _message: Label = $PlacementDock/Hint/Message
@onready var _population_button: Button = $PopulationButton
@onready var _population_panel: PanelContainer = $PopulationPanel
@onready var _population_table: Tree = $PopulationPanel/Contents/PopulationTable
@onready var _export_status: Label = $PopulationPanel/Contents/ExportStatus
@onready var _population_timer: Timer = $PopulationRefresh

var _entity_group := ButtonGroup.new()
var _selection: Dictionary = {}
var _population_world: WorldChunks
var _population_revision := -1


func _ready() -> void:
	var columns := ["Species", "Alive", "Arrived", "Born", "Died"]
	for index in columns.size():
		_population_table.set_column_title(index, columns[index])
		_population_table.set_column_expand_ratio(index, 6 if index == 0 else 2)
	_population_button.toggled.connect(_toggle_population)
	_population_timer.timeout.connect(_refresh_population)
	$PopulationPanel/Contents/Export.pressed.connect(_export_population)
	_entity_group.allow_unpress = true
	var speed_group := ButtonGroup.new()
	for speed: int in SPEED_LABELS:
		var button := _make_button(speed_group)
		button.text = SPEED_LABELS[speed]
		button.tooltip_text = "Pause simulation" if speed == 0 else "%s simulation speed" % button.text
		button.button_pressed = speed == 1
		button.pressed.connect(func() -> void: speed_requested.emit(speed))
		_speeds.add_child(button)


func show_traits(person: Dictionary) -> void:
	$Traits.visible = not person.is_empty()
	if person.is_empty():
		return
	var rows: GridContainer = $Traits/Contents/Rows
	for child in rows.get_children():
		rows.remove_child(child)
		child.queue_free()
	$Traits/Contents/Title.text = "Human #%d" % person.id
	for trait_name: String in person.scores:
		var title := Label.new()
		title.text = trait_name
		title.add_theme_font_size_override("font_size", 16)
		rows.add_child(title)
		var value := Label.new()
		value.text = str(person.scores[trait_name])
		value.horizontal_alignment = HORIZONTAL_ALIGNMENT_RIGHT
		value.add_theme_font_size_override("font_size", 16)
		value.modulate = Color("f6cf87")
		rows.add_child(value)


func bind_population(world: WorldChunks) -> void:
	show_traits({})
	_population_world = world
	_population_revision = -1
	_export_status.hide()
	_refresh_population()


func _toggle_population(open: bool) -> void:
	_population_panel.visible = open
	if open:
		_refresh_population()
		_population_timer.start()
	else:
		_population_timer.stop()


func _refresh_population() -> void:
	if _population_world == null or not _population_panel.visible:
		return
	var revision := _population_world.GetPopulationRevision()
	if revision == _population_revision:
		return
	_population_revision = revision
	_population_table.clear()
	var root := _population_table.create_item()
	for count: Dictionary in _population_world.GetPopulationCensus():
		var row := _population_table.create_item(root)
		row.set_text(0, count.species)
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
	for child in _entities.get_children():
		_entities.remove_child(child)
		child.queue_free()
	for option in options:
		var button := _make_button(_entity_group)
		button.theme_type_variation = &"PortraitButton"
		button.custom_minimum_size = Vector2(38, 42)
		button.tooltip_text = option.name
		button.accessibility_name = "Place %s" % option.name
		var portrait := TextureRect.new()
		portrait.texture = _idle_portrait(option.idle_sheet)
		portrait.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
		portrait.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
		portrait.texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST
		portrait.mouse_filter = Control.MOUSE_FILTER_IGNORE
		button.add_child(portrait)
		portrait.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
		portrait.offset_left = 4.0
		portrait.offset_right = -4.0
		portrait.offset_top = 5.0
		portrait.offset_bottom = -5.0
		button.pressed.connect(_select.bind(option, button))
		_entities.add_child(button)


func has_selection() -> bool:
	return not _selection.is_empty()


func selected_entity() -> int:
	return _selection.id


func clear_selection() -> void:
	var pressed := _entity_group.get_pressed_button()
	if pressed != null:
		pressed.set_pressed_no_signal(false)
	_selection = {}
	_hint.hide()


func placement_feedback(placed: bool) -> void:
	var target := "a tree in its habitat" if _selection.tree else "an open land tile"
	var action := "Click %s to place" % target if placed else "Can’t place here. Try %s" % target
	_message.text = "%s  ·  %s  ·  Esc to cancel" % [_selection.name, action]
	_message.modulate = Color.WHITE if placed else INVALID_COLOR


func _select(option: Dictionary, button: Button) -> void:
	if not button.button_pressed:
		clear_selection()
		return
	_selection = option
	placement_feedback(true)
	_hint.show()


func _make_button(group: ButtonGroup) -> Button:
	var button := Button.new()
	button.theme_type_variation = &"SizeButton"
	button.toggle_mode = true
	button.button_group = group
	button.mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND
	button.add_theme_font_size_override(&"font_size", 15)
	return button


func _idle_portrait(path: String) -> Texture2D:
	var sheet := load(path) as Texture2D
	var cell := Rect2i(Vector2i.ZERO, Vector2i(sheet.get_size()) / SpriteSheets.SHEET_SIDE)
	var occupied := sheet.get_image().get_region(cell).get_used_rect()
	var portrait := AtlasTexture.new()
	portrait.atlas = sheet
	portrait.region = occupied if occupied.has_area() else cell
	portrait.filter_clip = true
	return portrait
