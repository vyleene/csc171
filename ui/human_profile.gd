extends PanelContainer

signal follow_requested(index: int)

const Art = preload("res://ui/hud_art.gd")
const Icon = Art.Icon
# Groups follow the chromosome order used by the family tree and inheritance masks.
const GROUPS := ["Physical", "Mental", "Personality"]
const GROUP_COLORS := {"Physical": Color("ffad70"), "Mental": Color("82d8ff"), "Personality": Color("8ae7ab")}
const SCORE_HINTS := {
	"Strength": "Improves heavy work, construction and physical power.",
	"Endurance": "Reduces travel fatigue and supports sustained work.",
	"Agility": "Improves movement speed, farming, crafting and hunting.",
	"Vitality": "Raises maximum health and improves healing when well fed.",
	"Intelligence": "Helps with construction, crafting, medicine and leadership.",
	"Perception": "Helps spot resources, prey and passing predators.",
	"Memory": "Retains resource locations, hazards and blocked routes.",
	"Curiosity": "Encourages exploration and foraging.",
	"Courage": "Influences caution around predators, hunting and taming.",
	"Sociability": "Improves greetings, cooperation and leadership.",
	"Empathy": "Encourages sharing and supports care for people and animals.",
	"Discipline": "Favors productive work, farming, building and provisioning.",
}


const SHEETS := [
	preload("res://assets/ui/hud/traits_1_4x4.svg"),
	preload("res://assets/ui/hud/traits_2_4x4.svg"),
	preload("res://assets/ui/hud/traits_3_4x4.svg"),
]

static func trait_icon(index: int) -> Texture2D:
	var icon := AtlasTexture.new()
	@warning_ignore("integer_division")
	icon.atlas = SHEETS[index / 16]
	@warning_ignore("integer_division")
	icon.region = Rect2i(index % 4 * 24, index % 16 / 4 * 24, 24, 24)
	icon.filter_clip = true
	return icon


static func prevalence(sample: Dictionary, key: String) -> String:
	if not sample.alive:
		return "No data"
	return "%d of %d (%.2f%%)" % [sample.counts[key], sample.alive, 100.0 * sample.counts[key] / sample.alive]


static func prevalence_change(sample: Dictionary, key: String) -> String:
	var base: Dictionary = sample.founders
	if not sample.alive or not base.alive:
		return ""
	return "%+.2f" % (100.0 * sample.counts[key] / sample.alive - 100.0 * base.counts[key] / base.alive)


@onready var _info: VBoxContainer = $Contents/Header/Info
@onready var _vitals: HBoxContainer = $Contents/Vitals
var _portrait_path := ""
var _maximum := 0
var inspected_index := -1


func _ready() -> void:
	_info.get_node("Age").mouse_filter = Control.MOUSE_FILTER_PASS
	_info.get_node("Job").mouse_filter = Control.MOUSE_FILTER_PASS
	_info.get_node("Line/Follow").pressed.connect(func() -> void: follow_requested.emit(inspected_index))
	for stat in ["HP", "Food", "Energy"]:
		var row := _vitals.get_node(stat)
		row.get_node("Icon").texture = Art.icon({"HP": Icon.HEART, "Food": Icon.SPROUT, "Energy": Icon.MOON}[stat])
		row.get_node("Bar").self_modulate = Color({"HP": "ff6564", "Food": "99da66", "Energy": "79c8ff"}[stat])


func display(person: Dictionary) -> void:
	$VitalsRefresh.stop()
	visible = not person.is_empty()
	if not visible:
		inspected_index = -1
		return
	inspected_index = person.index
	_maximum = person.max_hp
	var title: Label = _info.get_node("Line/Title")
	title.text = person.full_name
	title.mouse_filter = Control.MOUSE_FILTER_PASS
	title.tooltip_text = "%s  /  #%d" % [person.full_name, person.id]
	_fill_traits(person.traits)
	_update_vitals(person.vitals)
	_fill_scores($Contents/Rows, person.scores, person.sources, person.changes)
	if not person.vitals.get("dead", false):
		$VitalsRefresh.start()


func _fill_traits(entries: Dictionary) -> void:
	var badges := %Badges
	for child in badges.get_children():
		badges.remove_child(child)
		child.queue_free()
	if entries.is_empty():
		var empty := Label.new()
		empty.text = "No named traits"
		empty.modulate = Color("b4adce")
		badges.add_child(empty)
	for key: String in entries:
		var entry: Dictionary = entries[key]
		var color: Color = GROUP_COLORS[entry.category]
		var frame := StyleBoxFlat.new()
		frame.bg_color = Color("17132b").lerp(color, 0.12)
		frame.border_color = color.darkened(0.28)
		frame.set_border_width_all(2)
		frame.set_corner_radius_all(4)
		frame.corner_detail = 1
		frame.content_margin_left = 7
		frame.content_margin_right = 9
		frame.content_margin_top = 5
		frame.content_margin_bottom = 5
		var badge := PanelContainer.new()
		badge.add_theme_stylebox_override("panel", frame)
		badge.focus_mode = Control.FOCUS_ALL
		badge.accessibility_name = key
		badge.tooltip_text = "%s / %s\n%s" % [entry.category, entry.rule, entry.effect]
		if not entry.opposite.is_empty():
			badge.tooltip_text += "\nOpposes " + entry.opposite
		var row := HBoxContainer.new()
		row.mouse_filter = Control.MOUSE_FILTER_IGNORE
		var icon := TextureRect.new()
		icon.texture = trait_icon(entry.icon)
		icon.mouse_filter = Control.MOUSE_FILTER_IGNORE
		row.add_child(icon)
		var label := Label.new()
		label.text = key
		label.add_theme_color_override("font_color", color)
		row.add_child(label)
		badge.add_child(row)
		badges.add_child(badge)
	_info.get_node("BadgeScroll").scroll_vertical = 0


func refresh(humans) -> void:
	var vitals: Dictionary = humans.InspectVitals(inspected_index)
	if vitals.is_empty():
		# A selected person can die between refreshes. Keep their history open.
		display(humans.InspectFamilyMember(inspected_index))
		return
	_update_vitals(vitals)


func _update_vitals(data: Dictionary) -> void:
	if data.portrait != _portrait_path:
		_portrait_path = data.portrait
		$Contents/Header/Portrait.texture = Art.portrait(_portrait_path)
	var age := "%s / %d yr" % [data.stage, data.age]
	var deceased: bool = data.get("dead", false)
	_vitals.visible = not deceased
	_info.get_node("Line/Follow").visible = not deceased
	if deceased:
		_info.get_node("Age").text = age + " / Deceased"
		_info.get_node("Age").tooltip_text = "Born: %s\nDied: %s (age %d)\nCause: %s" % [
			data.birth_date, data.death_date, data.age, data.cause]
		_info.get_node("Job").hide()
		return
	_info.get_node("Age").text = age + (" / Leader" if data.get("is_leader", false) else "")
	var leader := "Village leader: %s (#%d)" % [data.leader_name, data.leader_id] if data.get("leader_id", 0) else ""
	_info.get_node("Age").tooltip_text = ("Fitness: 40%% age, 40%% efficiency, 20%% condition.\nNet contribution: %.1f / Efficiency: %.1f%%" % [
		data.net_value, 100 * data.efficiency]) + ("\n" + leader if leader else "") + "\n" + data.age_effects
	var job := String(data.get("job", ""))
	_info.get_node("Job").visible = not job.is_empty()
	_info.get_node("Job").text = job
	_info.get_node("Job").tooltip_text = String(data.get("job_detail", ""))
	_vitals.get_node("HP/Value").text = "%d/%d" % [ceili(data.hp), _maximum]
	_vitals.get_node("HP/Bar").value = 100.0 * data.hp / _maximum
	_vitals.get_node("HP/Bar").tooltip_text = "Health"
	_vitals.get_node("Food/Bar").value = 100.0 * data.satiety
	_vitals.get_node("Food/Value").text = "%d%%" % roundi(data.satiety * 100)
	_vitals.get_node("Food/Bar").tooltip_text = "Fullness %d%%" % roundi(data.satiety * 100)
	_vitals.get_node("Energy/Bar").value = 100.0 * data.energy
	_vitals.get_node("Energy/Value").text = "%d%%" % roundi(data.energy * 100)
	_vitals.get_node("Energy/Bar").tooltip_text = "Energy %d%%" % roundi(data.energy * 100)


static func gene_change(before: int, step: int, score: int) -> String:
	var mutated := clampi(before + step, 0, 100)
	return "Inherited %d / Mutation %+d / Clipping %+d / Budget %+d / Final %d" % [
		before, step, mutated - before - step, score - mutated, score]


func _fill_scores(rows: VBoxContainer, scores: Dictionary, sources: Dictionary, changes: Dictionary) -> void:
	for child in rows.get_children():
		rows.remove_child(child)
		child.queue_free()
	var genes := scores.keys()
	for group in GROUPS.size():
		var column := VBoxContainer.new()
		column.size_flags_vertical = Control.SIZE_EXPAND_FILL
		column.add_theme_constant_override("separation", 8)
		rows.add_child(column)
		var header := Label.new()
		header.theme_type_variation = &"Heading"
		header.add_theme_color_override("font_color", GROUP_COLORS[GROUPS[group]])
		column.add_child(header)
		header.text = GROUPS[group]
		var grid := GridContainer.new()
		grid.columns = 2
		grid.add_theme_constant_override("h_separation", 24)
		grid.add_theme_constant_override("v_separation", 10)
		column.add_child(grid)
		for i in range(group * 4, group * 4 + 4):
			var gene: String = genes[i]
			var score: int = scores[gene]
			var origin: String = sources[gene]
			var hint: String = SCORE_HINTS[gene]
			if changes.has(gene):
				var change: Dictionary = changes[gene]
				origin += " %d %+d" % [change.before, score - change.before]
				hint += "\n" + gene_change(change.before, change.step, score)
			_add_gene(grid, gene, score, origin, hint, GROUP_COLORS[GROUPS[group]])


func _add_gene(column: GridContainer, gene: String, score: int, origin: String, hint: String, color: Color) -> void:
	var block := VBoxContainer.new()
	block.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	block.add_theme_constant_override("separation", 2)
	column.add_child(block)
	var row := HBoxContainer.new()
	block.add_child(row)
	var title := Label.new()
	title.text = gene
	title.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	row.add_child(title)
	var value := Label.new()
	value.text = str(score)
	value.add_theme_color_override("font_color", color)
	row.add_child(value)
	var bar := ProgressBar.new()
	bar.show_percentage = false
	bar.value = score
	bar.custom_minimum_size.y = 6
	bar.add_theme_stylebox_override("background", _vitals.get_node("HP/Bar").get_theme_stylebox("background"))
	bar.add_theme_stylebox_override("fill", _vitals.get_node("HP/Bar").get_theme_stylebox("fill"))
	bar.self_modulate = color
	block.add_child(bar)
	for control in [title, value, bar]:
		control.mouse_filter = Control.MOUSE_FILTER_PASS
		control.tooltip_text = "%s: %d / 100\n%s\n%s" % [gene, score, origin, hint]
