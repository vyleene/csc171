extends Panel

signal profile_requested(index: int)

const Art = preload("res://ui/hud_art.gd")
const Profile = preload("res://ui/human_profile.gd")
const GOLD := Color("ffcf65")
const MOTHER := Color("ffacc2")
const FATHER := Color("82d8ff")
const MINT := Color("8ae7ab")
const MUTED := Color("b4adce")
const PAPER := Color("fff1da")
const ROW_HEIGHT := 138

var _humans
var _summary: Dictionary
var _person: Dictionary
var _boxes := {}
var _portraits := {}
var _edges: Array[Vector2i] = []
@onready var _canvas: Control = $Branch/Scroll/Canvas


func _ready() -> void:
	_canvas.draw.connect(_links)
	$Close.pressed.connect(hide)
	$More.toggled.connect(_toggle_details)
	$Previous.pressed.connect(func() -> void: _select(_person.index - 1))
	$Next.pressed.connect(func() -> void: _select(_person.index + 1))
	$Latest.pressed.connect(func() -> void: _select(_summary.latest))
	$Profile.pressed.connect(func() -> void: profile_requested.emit(_person.index))
	$Details.pressed.connect(_tab.bind(false))
	$Generations.pressed.connect(_tab.bind(true))
	visibility_changed.connect(func() -> void:
		if not visible:
			_humans = null)


func open(humans, index: int) -> void:
	_humans = humans
	_summary = humans.FamilySummary()
	if not _summary.count:
		return
	show()
	_select(index if index >= 0 else maxi(0, _summary.latest))


func refresh() -> void:
	var current: Dictionary = _humans.FamilySummary()
	if current == _summary:
		return
	_summary = current
	_person = _humans.InspectFamily(_person.index)
	_branch(true)
	if $Generations.visible and $Generations.button_pressed:
		_cohorts()


func _select(index: int) -> void:
	_person = _humans.InspectFamily(index)
	if _person.is_empty():
		hide()
		return
	_branch()
	_show_info(false)


func _toggle_details(_enabled: bool) -> void:
	if _humans == null:
		return
	_branch()
	_show_info($Generations.button_pressed)


func _show_info(generations: bool) -> void:
	var expanded: bool = $More.button_pressed
	$More.text = "Hide details" if expanded else "Show details"
	for item in [$Summary, $Details, $Generations, $Description]:
		item.visible = expanded
	if expanded:
		_tab(generations)
	else:
		$Generations.button_pressed = generations
		for item in [$Numbers, $Traits, $Cohorts, $Averages]:
			item.hide()


func _tab(generations: bool) -> void:
	$Details.button_pressed = not generations
	$Generations.button_pressed = generations
	$Cohorts.visible = generations
	$Averages.visible = generations
	$Numbers.visible = not generations
	$Traits.visible = not generations
	if generations:
		_cohorts()
		_scroll_to_generation.call_deferred()
	else:
		_details()


func _scroll_to_generation() -> void:
	if $Cohorts.is_visible_in_tree():
		$Cohorts.ensure_control_visible($Cohorts/Rows.get_child(_person.generation))


func _clear(container: Control) -> void:
	for child in container.get_children():
		container.remove_child(child)
		child.queue_free()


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


func _branch(preserve_scroll := false) -> void:
	var expanded: bool = $More.button_pressed
	var rows := {}
	rows[_person.generation] = [_person]
	var widest := 1
	for relative: Dictionary in _humans.FamilyLineage(_person.index):
		var generation: int = relative.generation
		if not rows.has(generation):
			rows[generation] = []
		rows[generation].append(relative)
		widest = maxi(widest, rows[generation].size())
	var generations := rows.keys()
	generations.sort()
	var top := 58 if _person.parents.is_empty() else 14
	var content_height := top + ROW_HEIGHT * rows.size() + 12
	# The wide view shares the screen with the playback controls along the bottom.
	var max_height := mini(550, int(get_parent_area_size().y) - 248) if expanded else 550
	var height := clampi(content_height + (20 if widest > 3 else 0), 430 if expanded else 0, max_height)
	$Branch.size.y = height
	for button in [$Previous, $Next, $Latest, $Profile]:
		button.position.y = height + 72
	offset_left = -492 if expanded else -246
	offset_right = -offset_left
	offset_top = -floorf((height + 118) / 2.0) - (46 if expanded else 0)
	offset_bottom = offset_top + height + 118
	if expanded:
		var mode: String = _humans.PolicyLabel().split(" · ")[0]
		$Summary.text = "%s  ·  %d alive  ·  %d births  ·  G%d" % [
			mode, _summary.alive, _summary.births, _summary.depth]
	$Previous.disabled = _person.index == 0
	$Next.disabled = _person.index == _summary.count - 1
	$Latest.visible = expanded or _summary.latest >= 0
	$Latest.disabled = _summary.latest < 0 or _summary.latest == _person.index
	$Profile.offset_left = 241 if $Latest.visible else 70
	$Profile.disabled = _person.dead
	$Profile.text = "Deceased" if _person.dead else "View profile"
	var center := 228 if content_height <= height else 216
	if widest > 3:
		center = widest * 74 + 10
	var scroll := Vector2($Branch/Scroll.scroll_horizontal, $Branch/Scroll.scroll_vertical)
	if preserve_scroll and _boxes.has(_person.index):
		scroll.x += center - _boxes[_person.index].get_center().x
	_clear(_canvas)
	_boxes.clear()
	_edges.clear()
	_canvas.custom_minimum_size = Vector2(center * 2, content_height)
	if _person.parents.is_empty():
		var origin := "One of the first villagers" if _person.origin == "Founder" else "This family starts here"
		_label(_canvas, origin, Rect2(center - 210, 16, 420, 26), GOLD)
	var y := top
	for generation in generations:
		var row: Array = rows[generation]
		var stride := 210 if row.size() <= 2 else (144 if row.size() == 3 else 148)
		for i in row.size():
			var data: Dictionary = row[i]
			var x := center + (i - (row.size() - 1) / 2.0) * stride
			if data.index == _person.index:
				var width := 244 if expanded else 344
				_card(data, Rect2(x - width / 2.0, y, width, 102), data.stage, GOLD)
				for parent in data.parents:
					_edges.append(Vector2i(parent.index, data.index))
			else:
				var tint := MINT if data.distance > 0 else (MOTHER if data.female else FATHER)
				_card(data, Rect2(x - stride / 2.0 + 4, y, stride - 8, 102), _role(data), tint)
				for parent_id in data.parent_ids:
					_edges.append(Vector2i(parent_id, data.index))
		y += ROW_HEIGHT
	var total: int = _person.children.size()
	var caption := "1 child" if total == 1 else "%d children" % total
	if total == 0:
		caption = "No children" if _person.dead else "No children yet"
	_label(_canvas, caption, Rect2(center - 160, y - 26, 320, 28), MINT if total else MUTED)
	_canvas.queue_redraw()
	if not preserve_scroll:
		scroll = _boxes[_person.index].get_center() - $Branch/Scroll.size / 2
	_position_tree(scroll)


func _position_tree(scroll: Vector2) -> void:
	await get_tree().process_frame
	$Branch/Scroll.scroll_horizontal = roundi(scroll.x)
	$Branch/Scroll.scroll_vertical = roundi(scroll.y)


func _role(data: Dictionary) -> String:
	match data.distance:
		-1: return "Mother" if data.female else "Father"
		1: return "Daughter" if data.female else "Son"
		-2: return "Grandmother" if data.female else "Grandfather"
		2: return "Granddaughter" if data.female else "Grandson"
		_: return "Ancestor" if data.distance < 0 else "Descendant"


func _card(data: Dictionary, box: Rect2, role: String, tint: Color) -> void:
	var focus: bool = data.index == _person.index
	var card := Button.new()
	card.position = box.position
	card.size = box.size
	card.name = "Person%d" % data.index
	card.accessibility_name = "%s / %s (#%d)" % [role, data.full_name, data.id]
	card.accessibility_name += ", generation %d" % data.generation
	card.tooltip_text = "%s / %s / %s" % [card.accessibility_name,
		"Female" if data.female else "Male", "Deceased" if data.dead else data.stage]
	card.mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND
	if focus:
		card.add_theme_stylebox_override("normal", get_theme_stylebox("pressed", "Button"))
		if not data.dead:
			card.pressed.connect(func() -> void: profile_requested.emit(data.index))
		else:
			card.mouse_default_cursor_shape = Control.CURSOR_ARROW
	else:
		card.pressed.connect(_select.bind(data.index))
	_boxes[data.index] = box
	_canvas.add_child(card)
	var portrait := TextureRect.new()
	if not _portraits.has(data.portrait):
		_portraits[data.portrait] = Art.portrait(data.portrait)
	portrait.texture = _portraits[data.portrait]
	portrait.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	portrait.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	portrait.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var compact := box.size.x < 170
	var width := 34 if compact else 64
	portrait.position = Vector2(9, 12)
	portrait.size = Vector2(width, box.size.y - 24)
	if data.dead:
		portrait.modulate = Color("9991aa")
	card.add_child(portrait)
	var x := width + 12
	var w := box.size.x - x - 6
	var y := box.size.y / 2.0 - 11
	if focus and not $More.button_pressed:
		_highlight(card, data, x, int(w))
		return
	var status := "G%d" % data.generation + (" / Dead" if data.dead else "")
	if $More.button_pressed:
		status = "G%d / %s" % [data.generation, "Dead" if data.dead else ("F" if data.female else "M")]
	var name_width := card.get_theme_default_font().get_string_size(data.full_name, HORIZONTAL_ALIGNMENT_LEFT, -1, 16).x
	if compact or name_width > w:
		var top := y - 29
		_name_label(card, role, Rect2(x, top, w, 20), tint)
		_name_label(card, data.given_name, Rect2(x, top + 20, w, 20))
		_name_label(card, data.family_name, Rect2(x, top + 40, w, 20))
		_name_label(card, status, Rect2(x, top + 60, w, 20), MUTED)
	else:
		_name_label(card, role, Rect2(x, y - 23, w, 22), tint)
		_label(card, data.full_name, Rect2(x, y, w, 22))
		_name_label(card, status, Rect2(x, y + 23, w, 22), MUTED)


# Long inherited surnames still need to fit the narrow child cards.
func _name_label(card: Button, text: String, rect: Rect2, color := PAPER) -> void:
	var label := _label(card, text, rect, color)
	var needed := label.get_combined_minimum_size().x
	if needed > rect.size.x:
		label.size.x = needed
		label.scale.x = rect.size.x / needed


# Show one real family resemblance. A matching independent roll isn't evidence of inheritance.
func _highlight(card: Button, data: Dictionary, x: int, width: int) -> void:
	var title := "%s  /  G%d" % [data.full_name, data.generation]
	var feature := ""
	var parent := ""
	for key: String in data.traits:
		if feature.is_empty() or data.traits[key] in ["Mother", "Father"]:
			feature = key
			parent = data.traits[key]
		if parent in ["Mother", "Father"]:
			break
	var caption: String = data.stage
	if parent in ["Mother", "Father"]:
		caption = "From %s %s" % ["her" if data.female else "his", parent.to_lower()]
	elif data.has("father_mask") and feature.is_empty():
		var best := -1
		var i := 0
		for key: String in data.scores:
			var source: int = (data.father_mask >> i) & 1
			if data.scores[key] > best and data.scores[key] == data.parents[source].scores[key]:
				feature = key
				best = data.scores[key]
				caption = "From %s %s" % ["her" if data.female else "his", "mother" if source == 0 else "father"]
			i += 1
	if data.dead:
		title += " / Deceased"
	_name_label(card, title, Rect2(x, 12 if feature else 24, width, 22), GOLD)
	if feature:
		var row := HBoxContainer.new()
		row.position = Vector2(x, 39)
		row.size = Vector2(width, 24)
		row.alignment = BoxContainer.ALIGNMENT_CENTER
		row.mouse_filter = Control.MOUSE_FILTER_IGNORE
		card.add_child(row)
		var icon := TextureRect.new()
		icon.texture = Profile.trait_icon(data.trait_icons[feature]) if data.traits.has(feature) else Art.icon(Art.Icon.STAR)
		icon.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
		icon.custom_minimum_size = Vector2(24, 24)
		icon.mouse_filter = Control.MOUSE_FILTER_IGNORE
		row.add_child(icon)
		var name_label := Label.new()
		name_label.text = feature
		row.add_child(name_label)
	_label(card, caption, Rect2(x, 67 if feature else 54, width, 22), PAPER)


func _links() -> void:
	for edge in _edges:
		if not _boxes.has(edge.x):
			continue
		var parent: Rect2 = _boxes[edge.x]
		var child: Rect2 = _boxes[edge.y]
		var start := Vector2(parent.get_center().x, parent.end.y)
		var end := Vector2(child.get_center().x, child.position.y)
		var points := PackedVector2Array([start, start + Vector2(0, 18)])
		# Parents from different generations may need to bypass intervening rows.
		if end.y - start.y > ROW_HEIGHT:
			var side := 6.0 if start.x < _canvas.size.x / 2 else _canvas.size.x - 6
			points.append(Vector2(side, start.y + 18))
			points.append(Vector2(side, end.y - 18))
		points.append(end - Vector2(0, 18))
		points.append(end)
		_canvas.draw_polyline(points, GOLD if end.y <= _boxes[_person.index].position.y else MINT, 3)


func _details() -> void:
	_clear($Numbers)
	_clear($Traits/Rows)
	$Traits.scroll_vertical = 0
	var inherited := _person.has("father_mask")
	$Details.text = "Inheritance" if inherited else "Attributes"
	if inherited:
		$Description.text = "Pair fitness %.3f / %d\n%d eligible %s   /   %.1f%% chance" % [
			_person.fitness, 2 if _person.legacy_fitness else 1, _person.pairs,
			"pair" if _person.pairs == 1 else "pairs", _person.probability * 100]
		$Description.tooltip_text = (
			"Earlier rules used average condition plus one, then a sigmoid to weight pairs."
			if _person.legacy_fitness else
			"Geometric mean of both parents' health, fullness and rest at birth.\nChance equals this score divided by the sum for all eligible pairs."
		)
	else:
		$Description.text = {"Founder": "Founder  /  Original attributes", "Placement": "Placed  /  Original attributes",
			"Birth": "Non-GA  /  Independently rolled"}[_person.origin]
		$Description.tooltip_text = ""
		if _person.has("pairs"):
			$Description.text = "Fresh rolls  /  Uniform selection\n%d eligible %s  /  %.1f%% chance" % [
				_person.pairs, "pair" if _person.pairs == 1 else "pairs", _person.probability * 100]
			$Description.tooltip_text = "Each eligible pair has equal probability. Children roll their own profile."
	if _person.has("birth_size"):
		$Description.tooltip_text += "\nChildren in this birth group: %d" % _person.birth_size
	_label($Numbers, "Attribute", Rect2(10, 5, 144, 22), GOLD, false)
	if inherited:
		_label($Numbers, "Mother", Rect2(155, 5, 77, 22), MOTHER)
		_label($Numbers, "Father", Rect2(232, 5, 77, 22), FATHER)
		_label($Numbers, "Child", Rect2(309, 5, 65, 22), GOLD)
		_label($Numbers, "Source", Rect2(374, 5, 98, 22), MINT)
	else:
		_label($Numbers, "Score / 100", Rect2(162, 5, 300, 22), MINT)
	var i := 0
	for key: String in _person.scores:
		var score: int = _person.scores[key]
		var y := 28 + i * 21
		_label($Numbers, key, Rect2(10, y, 145, 20), PAPER, false)
		if inherited:
			var source: int = (_person.father_mask >> i) & 1
			for p in 2:
				var color := MOTHER if p == 0 else FATHER
				_label($Numbers, str(_person.parents[p].scores[key]), Rect2(155 + 77 * p, y, 77, 20),
					color if p == source else MUTED)
			_label($Numbers, str(score), Rect2(309, y, 65, 20), GOLD)
			var delta: int = score - _person.parents[source].scores[key]
			var origin := "Mother" if source == 0 else "Father"
			var change := origin if delta == 0 else "%s%+d" % [origin, delta]
			var label := _label($Numbers, change, Rect2(374, y, 98, 20),
				MINT if delta != 0 else (MOTHER if source == 0 else FATHER))
			label.tooltip_text = origin if delta == 0 else "%s / Mutation %+d" % [origin, delta]
			if (_person.mutation_mask >> i) & 1:
				var step: int = _person.steps[i]
				if delta != step:
					label.text = "%s%+d*" % [origin, delta]
					label.tooltip_text = "%s / Mutation %+d limited to %+d at the score boundary" % [origin, step, delta]
			label.mouse_filter = Control.MOUSE_FILTER_PASS
		else:
			_bar($Numbers, y, score, 235)
			_label($Numbers, str(score), Rect2(407, y, 60, 20), GOLD)
		i += 1
	if _person.traits.is_empty():
		var empty := Label.new()
		empty.text = "No named traits"
		$Traits/Rows.add_child(empty)
	for key: String in _person.traits:
		var row := HBoxContainer.new()
		var icon := TextureRect.new()
		icon.texture = Profile.trait_icon(_person.trait_icons[key])
		var name_label := Label.new()
		name_label.text = key
		name_label.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		var source := Label.new()
		source.text = _person.traits[key]
		source.add_theme_color_override("font_color", {"Mother": MOTHER, "Father": FATHER}.get(source.text, MINT))
		row.add_child(icon)
		row.add_child(name_label)
		row.add_child(source)
		$Traits/Rows.add_child(row)
	for locus in _person.absent_redraws:
		var absent := Label.new()
		absent.text = "%s  /  Redraw to absence" % locus
		absent.add_theme_color_override("font_color", MUTED)
		$Traits/Rows.add_child(absent)


func _bar(panel: Control, y: int, score: float, width: int, baseline := -1.0) -> void:
	for color in [Color("483c66"), MINT, GOLD]:
		if color == GOLD and baseline < 0:
			break
		var bar := ColorRect.new()
		bar.position = Vector2(164, y + 7)
		bar.size = Vector2(width, 6)
		bar.color = color
		if color == MINT:
			bar.size.x = roundf(width * score / 100)
		elif color == GOLD:
			bar.position += Vector2(roundf(width * baseline / 100), -3)
			bar.size = Vector2(2, 12)
		panel.add_child(bar)


func _cohorts() -> void:
	_clear($Cohorts/Rows)
	$Description.text = "Select a generation to compare averages.\nGen   /   Alive of total   /   Top trait"
	$Description.tooltip_text = "All members count toward averages, including the deceased. G0 includes founders and placements."
	$Description.mouse_filter = Control.MOUSE_FILTER_PASS
	var groups: Array = _humans.FamilyGenerations()
	var buttons := ButtonGroup.new()
	for group: Dictionary in groups:
		var button := Button.new()
		button.text = " G%d    %d of %d    %s (%d)" % [
			group.generation, group.alive, group.total, group.trait, group.carriers]
		button.alignment = HORIZONTAL_ALIGNMENT_LEFT
		button.custom_minimum_size.y = 36
		button.toggle_mode = true
		button.button_group = buttons
		button.button_pressed = group.generation == _person.generation
		button.tooltip_text = "Compare averages and select the newest human in G%d" % group.generation
		button.mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND
		button.pressed.connect(func() -> void:
			_person = _humans.InspectFamily(group.index)
			_branch()
			_averages(group, groups[0].means))
		$Cohorts/Rows.add_child(button)
	_averages(groups[_person.generation], groups[0].means)


func _averages(group: Dictionary, baseline: Dictionary) -> void:
	_clear($Averages)
	$Details.text = "Inheritance" if _person.has("father_mask") else "Attributes"
	_label($Averages, "Attribute", Rect2(10, 5, 144, 22), GOLD, false)
	_label($Averages, "G0 marker", Rect2(158, 5, 132, 22), GOLD)
	_label($Averages, "G%d avg" % group.generation, Rect2(290, 5, 88, 22), MINT)
	_label($Averages, "vs G0", Rect2(378, 5, 90, 22), GOLD)
	var y := 28
	for key: String in group.means:
		var avg: float = group.means[key]
		var change := snappedf(avg - baseline[key], 0.1)
		_label($Averages, key, Rect2(10, y, 145, 20), PAPER, false)
		_bar($Averages, y, avg, 124, baseline[key])
		_label($Averages, "%.1f" % avg, Rect2(290, y, 88, 20), MINT)
		_label($Averages, "%+.1f" % change if change else "-", Rect2(378, y, 90, 20),
			FATHER if change > 0 else (MOTHER if change < 0 else MUTED))
		y += 21
