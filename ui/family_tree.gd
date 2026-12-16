extends Control

signal profile_requested(index: int)

const Art = preload("res://ui/hud_art.gd")
const WorldScene = preload("res://world/scene.gd")
const GOLD := Color("ffcf65")
const MOTHER := Color("ffacc2")
const FATHER := Color("82d8ff")
const MINT := Color("8ae7ab")
const BRANCH_COLORS := [MINT, FATHER, MOTHER, Color("ffac69"), Color("bfa4ff")]
const BRANCH_DROPS := [18, 9, 27, 13, 23]
const MUTED := Color("b4adce")
const PAPER := Color("fff1da")
const CARD_HEIGHT := 102
const ROW_GAP := 36
const ROW_HEIGHT := CARD_HEIGHT + ROW_GAP
const ZOOM_STEP := 1.25
const MAX_ZOOM := 2.0
const DRAG_THRESHOLD := 5.0

var _scene: WorldScene
var _summary: Dictionary
var _person: Dictionary
var _boxes := {}
var _portraits := {}
var _families := {}
@onready var _view: Panel = $Branch
@onready var _canvas: Control = $Branch/Canvas

var _fit := 1.0
var _immediate_family := Rect2()
var _auto_focus := true
var _press_at := Vector2.INF
var _pressed_member := -1
var _dragging := false


func _ready() -> void:
	_canvas.draw.connect(_links)
	$ZoomOut.pressed.connect(_zoom.bind(1.0 / ZOOM_STEP))
	$ZoomIn.pressed.connect(_zoom.bind(ZOOM_STEP))
	_view.gui_input.connect(_tree_input)
	_view.resized.connect(_fit_tree)


func open(scene: WorldScene, index: int) -> void:
	_scene = scene
	_summary = scene._humans.FamilySummary()
	_person = scene._humans.InspectFamily(index)
	_press_at = Vector2.INF
	_branch()


func view_state() -> Dictionary:
	var center := (_view.size / 2 - _canvas.position) / _canvas.scale
	return {"index": _person.index, "zoom": _canvas.scale.x, "offset": center - _boxes[_person.index].get_center(), "auto_focus": _auto_focus}


func restore_view(state: Dictionary) -> void:
	if state.auto_focus:
		return # open() already framed the current family.
	_auto_focus = false
	_set_view(state.zoom, _boxes[_person.index].get_center() + state.offset)


func _style_card(card: Panel, index: int, hovered: bool) -> void:
	var style := "hover" if hovered else "normal"
	if index == _person.index:
		style = "pressed"
	card.add_theme_stylebox_override("panel", get_theme_stylebox(style, "Button"))


func refresh() -> void:
	var current: Dictionary = _scene._humans.FamilySummary()
	if current == _summary:
		return
	_summary = current
	_person = _scene._humans.InspectFamily(_person.index)
	_branch(true)


func _fit_tree() -> void:
	if _canvas.size.x <= 0 or _view.size.x <= 0 or _view.size.y <= 0:
		return
	var ratios := _view.size / _canvas.size
	_fit = minf(1.0, minf(ratios.x, ratios.y))
	# Keep the entire canvas reachable, but frame only the immediate family on entry.
	var frame := _immediate_family.grow(20)
	var focus := _view.size / frame.size
	_auto_focus = true
	_set_view(minf(1.0, minf(focus.x, focus.y)), frame.get_center())


func _zoom(factor: float) -> void:
	_auto_focus = false
	var center := (_view.size / 2 - _canvas.position) / _canvas.scale
	_set_view(_canvas.scale.x * factor, center)


func _set_view(amount: float, center: Vector2) -> void:
	var zoom := clampf(amount, minf(0.5, _fit), MAX_ZOOM)
	_canvas.scale = Vector2.ONE * zoom
	_canvas.queue_redraw()
	_move_canvas(_view.size / 2 - center * zoom)
	$ZoomOut.disabled = is_equal_approx(zoom, minf(0.5, _fit))
	$ZoomIn.disabled = is_equal_approx(zoom, MAX_ZOOM)


func _move_canvas(at: Vector2) -> void:
	var space := _view.size - _canvas.size * _canvas.scale
	var limit := space.min(Vector2.ZERO)
	_canvas.position = at.clamp(limit, Vector2.ZERO) + space.max(Vector2.ZERO) / 2
	_view.mouse_default_cursor_shape = Control.CURSOR_DRAG if limit != Vector2.ZERO else Control.CURSOR_ARROW


func _member_at(point: Vector2) -> int:
	var local := (point - _canvas.position) / _canvas.scale
	for index: int in _boxes:
		if _boxes[index].has_point(local):
			return index
	return -1


func _tree_input(event: InputEvent) -> void:
	if event is InputEventMouseButton and event.button_index == MOUSE_BUTTON_LEFT:
		if event.pressed:
			_press_at = event.position
			_pressed_member = _member_at(event.position)
			_dragging = false
		elif _press_at.is_finite():
			_press_at = Vector2.INF
			if not _dragging and _pressed_member >= 0 and _pressed_member == _member_at(event.position):
				profile_requested.emit(_pressed_member)
	elif event is InputEventMouseMotion and _press_at.is_finite():
		if _dragging or event.position.distance_to(_press_at) >= DRAG_THRESHOLD:
			_auto_focus = false
			_move_canvas(_canvas.position + (event.relative if _dragging else event.position - _press_at))
			_dragging = true


func _label(parent: Control, text: String, rect: Rect2, color := PAPER, centered := true) -> Label:
	var label := Label.new()
	label.text = text
	label.position = rect.position
	label.size = rect.size
	label.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER if centered else HORIZONTAL_ALIGNMENT_LEFT
	label.add_theme_color_override("font_color", color)
	label.mouse_filter = Control.MOUSE_FILTER_IGNORE
	parent.add_child(label)
	return label


# Work in card-width slots so each branch reserves space for its own children.
func _place_row(slots: Dictionary, row: Array, center: float) -> void:
	for i in row.size():
		slots[row[i].index] = center + i - (row.size() - 1) * 0.5


func _arrange(rows: Dictionary) -> Dictionary:
	var slots := {}
	var partners := []
	var siblings := []
	var cousins := {}
	for member in rows[0]:
		if member.index == _person.index:
			continue
		if member.has("partner_of"):
			partners.append(member)
		elif member.role == "Cousin":
			# A double cousin has two visible parents but only needs one slot.
			var parent: int = member.parent_ids[0]
			if not cousins.has(parent):
				cousins[parent] = []
			cousins[parent].append(member)
		else:
			siblings.append(member)

	# Keep the couple together. Siblings sit on the outside, not between
	# partners or under the line that connects the couple to their children.
	var household := [_person]
	household.append_array(partners)
	if partners.size() > 1:
		household.push_front(household.pop_at(1))
	_place_row(slots, household, 0)
	var left: float = slots[household.front().index]
	var right: float = slots[household.back().index]
	_place_row(slots, siblings, left - (siblings.size() + 1) * 0.5)
	left -= siblings.size()
	var family_center: float = (left + slots[_person.index]) * 0.5
	var children: Array = rows.get(1, [])
	children.sort_custom(func(a, b): return _other_parent_slot(a, slots) < _other_parent_slot(b, slots))
	_place_row(slots, children, 0)

	# Grow outwards from the two parents. Center each aunt or uncle over
	# their children, then span the branch with its grandparents.
	for direction in [-1, 1]:
		var side := "Maternal" if direction < 0 else "Paternal"
		var parent_x: float = family_center + direction * 0.5
		var outer_x := parent_x
		var cursor: float = -left if direction < 0 else right
		for member in rows.get(-1, []):
			if member.role in ["Mother", "Father"]:
				if member.female == (direction < 0):
					slots[member.index] = parent_x
				continue
			if (member.side == "Paternal") != (direction > 0):
				continue
			var group: Array = cousins.get(member.index, [])
			var span := maxf(0.0, (group.size() - 1) * 0.5)
			var distance := maxf(direction * outer_x + 1.0, cursor + 1.0 + span)
			outer_x = direction * distance
			slots[member.index] = outer_x
			_place_row(slots, group, outer_x)
			cursor = distance + span
		var grandparents := []
		for member in rows.get(-2, []):
			if (member.side == "Paternal") == (direction > 0):
				grandparents.append(member)
		var midpoint := (parent_x + outer_x) * 0.5
		var clearance := grandparents.size() * 0.5
		var shift := maxf(clearance, direction * (midpoint - family_center))
		_place_row(slots, grandparents, family_center + direction * shift)
	return slots


func _other_parent_slot(child: Dictionary, slots: Dictionary) -> float:
	for id in child.parent_ids:
		if id != _person.index:
			return slots[id]
	return slots[_person.index]


func _branch(preserve_view := false) -> void:
	var center := (_view.size / 2 - _canvas.position) / _canvas.scale
	var offset := Vector2.ZERO
	var zoom := _canvas.scale.x
	if preserve_view:
		offset = center - _boxes[_person.index].get_center()
	var rows := {0: [_person]}
	for relative: Dictionary in _scene._humans.FamilyLineage(_person.index):
		var level: int = relative.distance
		if not rows.has(level):
			rows[level] = []
		rows[level].append(relative)
	var slots := _arrange(rows)
	var left: float = slots.values().min()
	var right: float = slots.values().max()
	var generations := rows.keys()
	generations.sort()
	for child in _canvas.get_children():
		_canvas.remove_child(child)
		child.queue_free()
	_boxes.clear()
	_families.clear()
	_immediate_family = Rect2()
	var width := maxf(340, (right - left + 1) * 224 + 24)
	_canvas.size = Vector2(width, ROW_HEIGHT * rows.size() + 4)
	var y := 20
	for generation in generations:
		var row: Array = rows[generation]
		for data: Dictionary in row:
			var x: float = width / 2 + (slots[data.index] - (left + right) / 2) * 224
			var box := Rect2(x - 104, y, 208, CARD_HEIGHT)
			var card: Panel
			if data.index == _person.index:
				if row.size() == 1:
					box = Rect2(x - 150, y, 300, CARD_HEIGHT)
				card = _card(data, box, data.stage, GOLD)
			else:
				var tint := MINT if data.distance > 0 else (MOTHER if data.female else FATHER)
				match data.side:
					"Maternal": tint = MOTHER
					"Paternal": tint = FATHER
					"Both sides": tint = GOLD
				card = _card(data, box, data.role, tint)
			# Only extended relatives have a maternal/paternal branch label.
			if data.get("side", "") == "" or data.has("partner_of"):
				_immediate_family = _immediate_family.merge(box) if _immediate_family.has_area() else box
			if data.index != _person.index:
				if data.has("partner_of"):
					card.tooltip_text += "\nCo-parent with " + _person.full_name
					continue
				if data.parent_names != "":
					card.tooltip_text += "\n" + data.parent_names
			var ids = data.parents.map(func(p): return p.index) if data.index == _person.index else data.parent_ids
			if not ids.is_empty():
				var pair := Vector2i(mini(ids[0], ids[-1]), maxi(ids[0], ids[-1]))
				if not _families.has(pair):
					_families[pair] = []
				_families[pair].append(data.index)
				if data.index == _person.index:
					for parent in data.parents:
						card.tooltip_text += "\n%s: %s" % ["Mother" if parent.female else "Father", parent.full_name]
		y += ROW_HEIGHT
	_canvas.queue_redraw()
	var keep_manual_view := preserve_view and not _auto_focus
	_fit_tree()
	if keep_manual_view:
		_auto_focus = false
		_set_view(zoom, _boxes[_person.index].get_center() + offset)


func _card(data: Dictionary, box: Rect2, role: String, tint: Color) -> Panel:
	var card := Panel.new()
	card.position = box.position
	card.size = box.size
	card.name = "Person%d" % data.index
	card.accessibility_name = "%s / %s (#%d)" % [role, data.full_name, data.id]
	card.accessibility_name += ", generation %d" % (data.generation + 1)
	if data.get("side", "") != "":
		card.accessibility_name += " / " + data.side
	card.tooltip_text = "%s / %s / %s" % [card.accessibility_name,
		"Female" if data.female else "Male", "Deceased" if data.dead else data.stage]
	card.mouse_filter = Control.MOUSE_FILTER_PASS
	card.mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND
	card.tooltip_text += "\nClick to inspect"
	_style_card(card, data.index, false)
	card.mouse_entered.connect(_style_card.bind(card, data.index, true))
	card.mouse_exited.connect(_style_card.bind(card, data.index, false))
	_boxes[data.index] = box
	_canvas.add_child(card)
	var portrait := TextureRect.new()
	if not _portraits.has(data.portrait):
		_portraits[data.portrait] = Art.portrait(data.portrait)
	portrait.texture = _portraits[data.portrait]
	portrait.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	portrait.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	portrait.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var width := 64 if box.size.x > 208 else 48
	portrait.position = Vector2(9, 12)
	portrait.size = Vector2(width, box.size.y - 24)
	if data.dead:
		portrait.modulate = Color("9991aa")
	card.add_child(portrait)
	var x := width + 12
	var w := box.size.x - x - 6
	var y := box.size.y / 2.0 - 11
	var status := "G%d" % (data.generation + 1) + (" / Dead" if data.dead else "")
	if data.get("side", "") != "":
		status = data.side + (" / Dead" if data.dead else "")
	var name_width := card.get_theme_default_font().get_string_size(data.full_name, HORIZONTAL_ALIGNMENT_LEFT, -1, 16).x
	if name_width > w:
		var top := y - 29
		_name_label(card, role, Rect2(x, top, w, 20), tint)
		_name_label(card, data.given_name, Rect2(x, top + 20, w, 20))
		_name_label(card, data.family_name, Rect2(x, top + 40, w, 20))
		_name_label(card, status, Rect2(x, top + 60, w, 20), MUTED)
	else:
		_name_label(card, role, Rect2(x, y - 23, w, 22), tint)
		_label(card, data.full_name, Rect2(x, y, w, 22))
		_name_label(card, status, Rect2(x, y + 23, w, 22), MUTED)
	return card


# Long inherited surnames still need to fit the narrow child cards.
func _name_label(card: Panel, text: String, rect: Rect2, color := PAPER) -> void:
	var label := _label(card, text, rect, color)
	var needed := label.get_combined_minimum_size().x
	if needed > rect.size.x:
		label.size.x = needed
		label.scale.x = rect.size.x / needed


func _links() -> void:
	# Keep connections visible when fitting a wide tree to the viewport.
	var stroke := maxf(3.0, 1.5 / _canvas.get_global_transform_with_canvas().get_scale().x)
	var lanes := {}
	for pair: Vector2i in _families:
		var a: Rect2 = _boxes[pair.x]
		var b: Rect2 = _boxes[pair.y]
		var children: Array = _families[pair]
		# Separate co-parent branches that would otherwise share a horizontal line.
		var level: float = _boxes[children[0]].position.y
		var lane: int = lanes.get(level, 0)
		lanes[level] = lane + 1
		var color: Color = BRANCH_COLORS[lane % BRANCH_COLORS.size()]
		if level <= _boxes[_person.index].position.y and lane == 0:
			color = GOLD
		var drop: float = BRANCH_DROPS[lane % BRANCH_DROPS.size()]
		if pair.x == pair.y:
			_connect_children(Vector2(a.get_center().x, a.end.y), children, color, drop, stroke)
		elif a.position.y == b.position.y and absf(a.position.x - b.position.x) <= 224:
			var middle := (a.get_center() + b.get_center()) / 2
			_canvas.draw_line(a.get_center(), b.get_center(), color, stroke)
			var start := Vector2(middle.x, a.end.y)
			_canvas.draw_line(middle, start, color, stroke)
			_connect_children(start, children, color, drop, stroke)
		else:
			# Shared relatives and parents from different generations may not be adjacent.
			for parent: Rect2 in [a, b]:
				_connect_children(Vector2(parent.get_center().x, parent.end.y), children, color, drop, stroke)


func _connect_children(start: Vector2, children: Array, color: Color, drop: float, stroke: float) -> void:
	for index in children:
		var child: Rect2 = _boxes[index]
		var end := Vector2(child.get_center().x, child.position.y)
		var points := PackedVector2Array([start, start + Vector2(0, drop)])
		# Parents from different generations may need to bypass intervening rows.
		if end.y - start.y > ROW_HEIGHT:
			var side := 6.0 if start.x < _canvas.size.x / 2 else _canvas.size.x - 6
			points.append(Vector2(side, start.y + drop))
			points.append(Vector2(side, end.y - ROW_GAP + drop))
		points.append(Vector2(end.x, end.y - ROW_GAP + drop))
		points.append(end)
		_canvas.draw_polyline(points, color, stroke)
