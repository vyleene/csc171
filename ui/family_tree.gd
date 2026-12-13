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
const PAGE := 3

var _humans
var _summary: Dictionary
var _person: Dictionary
var _page := 0
var _portraits := {}
var _child_centers: Array[float] = []
var _focus_y := 151


func _ready() -> void:
	$Branch.draw.connect(_links)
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
	_branch()
	if $Generations.visible and $Generations.button_pressed:
		_cohorts()


func _select(index: int) -> void:
	_person = _humans.InspectFamily(index)
	if _person.is_empty():
		hide()
		return
	_page = 0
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


func _branch() -> void:
	var expanded: bool = $More.button_pressed
	var total: int = _person.children.size()
	_focus_y = 65 if not expanded and _person.parents.is_empty() else 151
	var height := _focus_y + (163 if not expanded and total == 0 else 279)
	$Branch.size.y = height
	for button in [$Previous, $Next, $Latest, $Profile]:
		button.position.y = height + 72
	offset_left = -492 if expanded else -246
	offset_right = -offset_left
	offset_top = -floorf((height + 118) / 2.0)
	offset_bottom = offset_top + height + 118
	if expanded:
		var mode := "GA" if _humans.IsGeneticAlgorithmEnabled() else "Non-GA"
		$Summary.text = "%s   /   %d alive   /   %d births   /   Deepest G%d" % [
			mode, _summary.alive, _summary.births, _summary.depth]
	$Previous.disabled = _person.index == 0
	$Next.disabled = _person.index == _summary.count - 1
	$Latest.visible = expanded or _summary.latest >= 0
	$Latest.disabled = _summary.latest < 0 or _summary.latest == _person.index
	$Profile.offset_left = 241 if $Latest.visible else 70
	$Profile.disabled = _person.dead
	$Profile.text = "Deceased" if _person.dead else "View profile"
	_clear($Branch)
	if _person.parents.is_empty():
		var origin := "Founder" if _person.origin == "Founder" else "Placed human"
		if expanded:
			_label($Branch, origin, Rect2(0, 42, 456, 26), GOLD)
			_label($Branch, "No recorded parents", Rect2(0, 72, 456, 24), MUTED)
		else:
			var start_text := "One of the first villagers" if _person.origin == "Founder" else "This family starts here"
			_label($Branch, start_text, Rect2(0, 20, 456, 26), GOLD)
	else:
		_card(_person.parents[0], Rect2(14, 16, 207, 94), "Mother", MOTHER)
		_card(_person.parents[1], Rect2(235, 16, 207, 94), "Father", FATHER)
	var focus_width := 244 if expanded else 344
	_card(_person, Rect2(228 - focus_width / 2, _focus_y, focus_width, 102), _person.stage, GOLD)
	_child_centers.clear()
	var start := _page * PAGE
	var count := mini(PAGE, total - start)
	for i in count:
		var x := 228.0 + (i - (count - 1) / 2.0) * 148.0
		_child_centers.append(x)
		var child: Dictionary = _person.children[start + i]
		_card(child, Rect2(x - 70, _focus_y + 145, 140, 86), "Daughter" if child.female else "Son", MINT)
	if total == 0:
		_label($Branch, "No children yet" if not _person.dead else "No children",
			Rect2(0, 317 if expanded else _focus_y + 118, 456, 28), MUTED)
	else:
		var caption := "1 child" if total == 1 else "%d children" % total
		if total > PAGE:
			caption += "   /   %d-%d" % [start + 1, start + count]
			for step in [-1, 1]:
				var button := Button.new()
				button.text = "<" if step < 0 else ">"
				button.position = Vector2(15 if step < 0 else 397, _focus_y + 239)
				button.size = Vector2(44, 32)
				button.disabled = start == 0 if step < 0 else start + count >= total
				button.mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND
				button.pressed.connect(func() -> void:
					_page += step
					_branch())
				$Branch.add_child(button)
		_label($Branch, caption, Rect2(64, _focus_y + 239, 328, 32), MINT)
	$Branch.queue_redraw()


func _card(data: Dictionary, box: Rect2, role: String, tint: Color) -> void:
	var focus: bool = data.index == _person.index
	var card := Button.new()
	card.position = box.position
	card.size = box.size
	card.name = "Person%d" % data.index
	card.accessibility_name = "%s #%d" % [role, data.id]
	if $More.button_pressed:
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
	$Branch.add_child(card)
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
	if not $More.button_pressed:
		if focus:
			_highlight(card, data, x, w)
		else:
			_label(card, role, Rect2(x, y - (23 if data.dead else 12), w, 22), tint)
			_label(card, "#%d" % data.id, Rect2(x, y + (0 if data.dead else 12), w, 22))
			if data.dead:
				_label(card, "Deceased", Rect2(x, y + 23, w, 22), MUTED)
		return
	_label(card, role, Rect2(x, y - 23, w, 22), tint)
	_label(card, "#%d" % data.id, Rect2(x, y, w, 22))
	var status := "Dead" if data.dead else ("F" if data.female else "M")
	_label(card, "G%d / %s" % [data.generation, status], Rect2(x, y + 23, w, 22),
		MUTED if data.dead else PAPER)


# Show one real family resemblance. A matching independent roll isn't evidence of inheritance.
func _highlight(card: Button, data: Dictionary, x: int, width: int) -> void:
	var title := "Human #%d" % data.id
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
	_label(card, title, Rect2(x, 12 if feature else 24, width, 22), GOLD)
	if feature:
		var row := HBoxContainer.new()
		row.position = Vector2(x, 39)
		row.size = Vector2(width, 24)
		row.alignment = BoxContainer.ALIGNMENT_CENTER
		row.mouse_filter = Control.MOUSE_FILTER_IGNORE
		card.add_child(row)
		var icon := TextureRect.new()
		icon.texture = Profile.trait_icon(feature) if data.traits.has(feature) else Art.icon(Art.Icon.STAR)
		icon.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
		icon.custom_minimum_size = Vector2(24, 24)
		icon.mouse_filter = Control.MOUSE_FILTER_IGNORE
		row.add_child(icon)
		var name_label := Label.new()
		name_label.text = feature
		row.add_child(name_label)
	_label(card, caption, Rect2(x, 67 if feature else 54, width, 22), PAPER)


func _links() -> void:
	if _person.is_empty():
		return
	if not _person.parents.is_empty():
		for x in [118, 338]:
			$Branch.draw_polyline(PackedVector2Array([Vector2(x, 110), Vector2(x, 130),
				Vector2(228, 130), Vector2(228, 151)]), GOLD, 3)
	for x in _child_centers:
		$Branch.draw_polyline(PackedVector2Array([Vector2(228, _focus_y + 102), Vector2(228, _focus_y + 123),
			Vector2(x, _focus_y + 123), Vector2(x, _focus_y + 145)]), MINT, 3)


func _details() -> void:
	_clear($Numbers)
	_clear($Traits/Rows)
	$Traits.scroll_vertical = 0
	var inherited := _person.has("father_mask")
	$Details.text = "Inheritance" if inherited else "Attributes"
	if inherited:
		$Description.text = "Parent fitness %.3f / 2\n%d eligible %s   /   %.1f%% chance" % [
			_person.fitness, _person.pairs, "pair" if _person.pairs == 1 else "pairs", _person.probability * 100]
		$Description.tooltip_text = "At birth: average parent fitness and chance of selecting this pair."
	else:
		$Description.text = {"Founder": "Founder  /  Original attributes", "Placement": "Placed  /  Original attributes",
			"Birth": "Non-GA  /  Independently rolled"}[_person.origin]
		$Description.tooltip_text = ""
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
		icon.texture = Profile.trait_icon(key)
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
			_page = 0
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
