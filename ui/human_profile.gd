extends PanelContainer

signal family_requested(index: int)
signal follow_requested(index: int)

const Art = preload("res://ui/hud_art.gd")
const Transition = preload("res://ui/hud_transition.gd")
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
var _selected_badge: Button
var _badges := ButtonGroup.new()
var _traits: Dictionary
var _catalog: Dictionary
var _population: Dictionary
var _showing_catalog := false


static func trait_icon(index: int) -> Texture2D:
	var icon := AtlasTexture.new()
	@warning_ignore("integer_division")
	icon.atlas = SHEETS[index / 16]
	@warning_ignore("integer_division")
	icon.region = Rect2i(index % 4 * 24, index % 16 / 4 * 24, 24, 24)
	icon.filter_clip = true
	return icon


func _describe(badge: Button) -> void:
	_selected_badge = badge
	$Contents/Detail.text = badge.text + " / " + badge.tooltip_text
	if _showing_catalog and not _population.is_empty():
		var key: String = badge.get_meta("trait")
		$Contents/Detail.text += "\nLiving: %s   /   Original founders: %s" % [
			prevalence(_population, key), prevalence(_population.founders, key)]
		var change := prevalence_change(_population, key)
		if change:
			$Contents/Detail.text += "\nChange: " + change + " percentage points"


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
	minimum_size_changed.connect(_center)
	_info.get_node("Age").mouse_filter = Control.MOUSE_FILTER_PASS
	_info.get_node("Action").mouse_filter = Control.MOUSE_FILTER_PASS
	_info.get_node("Line/Close").pressed.connect(display.bind({}))
	_info.get_node("Line/Family").pressed.connect(func() -> void: family_requested.emit(inspected_index))
	_info.get_node("Line/Follow").pressed.connect(func() -> void: follow_requested.emit(inspected_index))
	for tab: Button in $Contents/Tabs.get_children():
		tab.pressed.connect(_select_tab.bind(tab.get_index()))
		tab.pressed.connect(_spark.bind(tab))
	for stat in ["HP", "Food", "Energy"]:
		var row := _vitals.get_node(stat)
		row.get_node("Icon").texture = Art.icon({"HP": Icon.HEART, "Food": Icon.SPROUT, "Energy": Icon.MOON}[stat])
		row.get_node("Bar").self_modulate = Color({"HP": "ff6564", "Food": "99da66", "Energy": "79c8ff"}[stat])


func _spark(button: Button) -> void:
	Transition.play(self, button.get_global_rect().get_center() - global_position, false)


func _center() -> void:
	set_anchors_and_offsets_preset(Control.PRESET_CENTER, Control.PRESET_MODE_MINSIZE)


func _select_tab(index: int) -> void:
	var catalog: bool = index == $Contents/Tabs/Catalog.get_index()
	if (index == 0 or catalog) and catalog != _showing_catalog:
		_fill_traits(catalog)
	$Contents/TraitScroll.visible = index == 0 or catalog
	$Contents/Detail.visible = (index == 0 or catalog) and _selected_badge != null
	$Contents/Rows.visible = index == 1
	_center()


func display(person: Dictionary, population := {}) -> void:
	_population = population
	$VitalsRefresh.stop()
	_traits = person.get("traits", {})
	_catalog = person.get("catalog", {})
	visible = not person.is_empty()
	if not visible:
		inspected_index = -1
		return
	inspected_index = person.index
	_maximum = person.max_hp
	var title: Label = _info.get_node("Line/Title")
	title.text = person.full_name
	title.mouse_filter = Control.MOUSE_FILTER_PASS
	title.tooltip_text = "Human #%d" % person.id
	$Contents/Tabs/Traits.text = "Traits (%d)" % _traits.size()
	$Contents/Tabs/Catalog.text = "Catalog (%d)" % _catalog.size()
	_fill_traits(false)
	_update_vitals(person.vitals)
	_fill_scores($Contents/Rows, person.scores, person.sources, person.changes)
	$Contents/Tabs/Traits.button_pressed = true
	_select_tab(0)
	$VitalsRefresh.start()


func _fill_traits(catalog: bool) -> void:
	_showing_catalog = catalog
	_selected_badge = null
	var entries := _catalog if catalog else _traits
	var scroll: ScrollContainer = $Contents/TraitScroll
	var named: GridContainer = scroll.get_node("Named")
	for child in named.get_children():
		named.remove_child(child)
		child.queue_free()
	if entries.is_empty():
		var empty := Label.new()
		empty.text = "No named traits"
		named.add_child(empty)
	for key: String in entries:
		var entry: Dictionary = entries[key]
		var badge := Button.new()
		badge.set_meta("trait", key)
		badge.custom_minimum_size.y = 42
		badge.toggle_mode = true
		badge.button_group = _badges
		badge.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		badge.mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND
		badge.pressed.connect(_describe.bind(badge))
		badge.pressed.connect(_spark.bind(badge))
		badge.alignment = HORIZONTAL_ALIGNMENT_LEFT
		badge.icon = trait_icon(entry.icon)
		badge.add_theme_constant_override("icon_max_width", 24)
		badge.add_theme_constant_override("h_separation", 8)
		badge.text = key + (" *" if catalog and _traits.has(key) else "")
		for state in ["font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color"]:
			badge.add_theme_color_override(state, GROUP_COLORS[entry.category])
		var detail := "%s / %s" % [entry.category, entry.rule]
		if entry.opposite != "":
			detail += " / Opposes " + entry.opposite
		badge.tooltip_text = detail + "\n" + entry.effect
		named.add_child(badge)
		if _selected_badge == null:
			badge.button_pressed = true
			_describe(badge)
	scroll.scroll_vertical = 0


func refresh(humans) -> void:
	var vitals: Dictionary = humans.InspectVitals(inspected_index)
	if vitals.is_empty():
		display({})
		return
	_update_vitals(vitals)
	_population = humans.EvolutionPopulation()
	if _showing_catalog:
		_describe(_selected_badge)


func _update_vitals(data: Dictionary) -> void:
	if data.portrait != _portrait_path:
		_portrait_path = data.portrait
		$Contents/Header/Portrait.texture = Art.portrait(_portrait_path)
	var age := "%s / %d yr / Fitness %.1f%%" % [data.stage, data.age, 100 * data.fitness]
	_info.get_node("Age").text = age + (" / Leader" if data.get("is_leader", false) else "")
	var leader := "Village leader: %s (#%d)" % [data.leader_name, data.leader_id] if data.get("leader_id", 0) else ""
	_info.get_node("Age").tooltip_text = ("Fitness: 40%% age, 40%% efficiency, 20%% condition.\nNet contribution: %.1f / Efficiency: %.1f%%" % [
		data.net_value, 100 * data.efficiency]) + ("\n" + leader if leader else "") + "\n" + data.age_effects
	var job := String(data.get("job", ""))
	_info.get_node("Job").visible = not job.is_empty()
	_info.get_node("Job").text = job
	_info.get_node("Job").tooltip_text = String(data.get("job_detail", ""))
	var action := String(data.action).capitalize()
	_info.get_node("Action").text = action
	_info.get_node("Action").tooltip_text = "%s / %s\nResource search: %d tiles\nTravel fatigue: %.2f%% per tile" % [
		action, String(data.region).capitalize() + (" foothills" if data.mountain_trail else ""), data.range, 100 * data.travel_cost]
	if data.large_village:
		_info.get_node("Action").tooltip_text += "\nLarge village: smaller deliveries and earlier care."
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


func _fill_scores(rows: HBoxContainer, scores: Dictionary, sources: Dictionary, changes: Dictionary) -> void:
	for child in rows.get_children():
		rows.remove_child(child)
		child.queue_free()
	var genes := scores.keys()
	for group in GROUPS.size():
		var column := VBoxContainer.new()
		column.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		column.add_theme_constant_override("separation", 8)
		rows.add_child(column)
		var header := Label.new()
		header.theme_type_variation = &"Heading"
		header.add_theme_color_override("font_color", GROUP_COLORS[GROUPS[group]])
		column.add_child(header)
		var subtotal := 0
		for i in range(group * 4, group * 4 + 4):
			var gene: String = genes[i]
			var score: int = scores[gene]
			subtotal += score
			var origin: String = sources[gene]
			var hint: String = SCORE_HINTS[gene]
			if changes.has(gene):
				var change: Dictionary = changes[gene]
				origin += " %d %+d" % [change.before, score - change.before]
				hint += "\n" + gene_change(change.before, change.step, score)
			_add_gene(column, gene, score, origin, hint, GROUP_COLORS[GROUPS[group]])
		header.text = "%s  %d" % [GROUPS[group], subtotal]
		header.mouse_filter = Control.MOUSE_FILTER_PASS
		header.tooltip_text = "Group total. All three groups share 600 points."


func _add_gene(column: VBoxContainer, gene: String, score: int, origin: String, hint: String, color: Color) -> void:
	var block := VBoxContainer.new()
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
	var source := Label.new()
	source.text = origin
	source.add_theme_font_size_override("font_size", 14)
	block.add_child(source)
	for control in [title, value, bar, source]:
		control.mouse_filter = Control.MOUSE_FILTER_PASS
		control.tooltip_text = "%s: %d / 100\n%s\n%s" % [gene, score, origin, hint]
