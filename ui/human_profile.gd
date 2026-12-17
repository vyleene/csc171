extends MarginContainer

signal follow_requested(index: int)

const Art = preload("res://ui/hud_art.gd")
const Icon = Art.Icon
const BADGE_SLOTS := 8
# Groups follow the chromosome order used by the family tree and inheritance masks.
const GROUPS := ["Physical", "Mental", "Personality"]
const GROUP_COLORS := {"Physical": Color("ffad70"), "Mental": Color("82d8ff"), "Personality": Color("8ae7ab"), "Social": Color("ff98c4")}
const SCORE_HINTS := {
	"Strength": "Improves heavy work, construction and physical power.",
	"Endurance": "Reduces travel fatigue, supports sustained work and adds 0.15 years of lifespan per point.",
	"Agility": "Improves movement speed, farming, crafting and hunting.",
	"Vitality": "Raises maximum health, improves healing when well fed and adds 0.35 years of lifespan per point.",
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
	preload("res://assets/ui/hud/traits_4_4x4.svg"),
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


@onready var _info: VBoxContainer = $Contents/Identity/Details/Header/Info
@onready var _vitals: HBoxContainer = $Contents/Identity/Details/Vitals
var _portrait_path := ""
var _maximum := 0
var inspected_index := -1


func _ready() -> void:
	visibility_changed.connect($TraitPopup.hide)
	_info.get_node("Age").mouse_filter = Control.MOUSE_FILTER_PASS
	_info.get_node("Job").mouse_filter = Control.MOUSE_FILTER_PASS
	%Follow.pressed.connect(func() -> void: follow_requested.emit(inspected_index))
	for stat in ["HP", "Food", "Energy"]:
		var row := _vitals.get_node(stat)
		row.get_node("Icon").texture = Art.icon({"HP": Icon.HEART, "Food": Icon.SPROUT, "Energy": Icon.MOON}[stat])
		row.get_node("Bar").self_modulate = Color({"HP": "ff6564", "Food": "99da66", "Energy": "79c8ff"}[stat])


static func generation_label(number: int) -> String:
	var suffix := "th"
	if number % 100 not in [11, 12, 13]:
		suffix = {1: "st", 2: "nd", 3: "rd"}.get(number % 10, "th")
	return "%d%s Generation" % [number, suffix]


func display(person: Dictionary) -> void:
	$VitalsRefresh.stop()
	visible = not person.is_empty()
	if not visible:
		inspected_index = -1
		return
	inspected_index = person.index
	_maximum = person.max_hp
	var title: Label = _info.get_node("Title")
	title.text = person.full_name
	_info.get_node("Generation").text = generation_label(person.generation + 1)
	title.mouse_filter = Control.MOUSE_FILTER_PASS
	title.tooltip_text = "%s  /  #%d" % [title.text, person.id]
	_fill_traits(person.traits)
	_update_vitals(person.vitals)
	_fill_scores($Contents/Rows, person.scores, person.sources, person.changes)
	if not person.vitals.get("dead", false):
		$VitalsRefresh.start()


func _fill_traits(entries: Dictionary) -> void:
	var badges := %Badges
	$TraitPopup.hide()
	for list in [badges, %AllTraits]:
		for child in list.get_children():
			list.remove_child(child)
			child.queue_free()
	if entries.is_empty():
		var empty := Label.new()
		empty.text = "None"
		empty.modulate = Color("b4adce")
		badges.add_child(empty)
	var overflow := entries.size() > BADGE_SLOTS
	for key: String in entries:
		if not overflow or badges.get_child_count() < BADGE_SLOTS - 1:
			badges.add_child(_trait_badge(key, entries[key], false))
		if overflow:
			%AllTraits.add_child(_trait_badge(key, entries[key], true))
	if overflow:
		var more := Button.new()
		more.text = "+%d" % (entries.size() - badges.get_child_count())
		more.custom_minimum_size = Vector2(48, 36)
		more.tooltip_text = "Show all %d traits" % entries.size()
		more.accessibility_name = more.tooltip_text
		more.mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND
		more.pressed.connect(_show_all_traits)
		badges.add_child(more)


func _show_all_traits() -> void:
	var grid_size: Vector2 = %AllTraits.get_combined_minimum_size()
	var row_height: float = %AllTraits.get_child(0).get_combined_minimum_size().y
	var five_rows: float = 5 * row_height + 4 * %AllTraits.get_theme_constant("v_separation")
	var popup_size := Vector2i(grid_size.x + 52, minf(grid_size.y, five_rows) + 20)
	var anchor: Rect2 = %Badges.get_global_rect()
	$TraitPopup/Scroll.scroll_vertical = 0
	$TraitPopup.popup(Rect2i(Vector2i(anchor.position.x, anchor.end.y + 6), popup_size))


func _trait_badge(key: String, entry: Dictionary, show_name: bool) -> PanelContainer:
	var color: Color = GROUP_COLORS[entry.category]
	var frame := StyleBoxFlat.new()
	frame.bg_color = Color("17132b").lerp(color, 0.12)
	frame.border_color = color.darkened(0.28)
	frame.set_border_width_all(2)
	frame.set_corner_radius_all(4)
	frame.corner_detail = 1
	frame.set_content_margin_all(8 if show_name else 6)
	var badge := PanelContainer.new()
	badge.add_theme_stylebox_override("panel", frame)
	badge.focus_mode = Control.FOCUS_ALL
	badge.accessibility_name = key
	badge.tooltip_text = "%s / %s\n%s\n%s" % [key, entry.category, entry.rule, entry.effect]
	if not entry.opposite.is_empty():
		badge.tooltip_text += "\nOpposes " + entry.opposite
	var row := HBoxContainer.new()
	row.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var icon := TextureRect.new()
	icon.texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST
	icon.texture = trait_icon(entry.icon)
	icon.mouse_filter = Control.MOUSE_FILTER_IGNORE
	row.add_child(icon)
	if show_name:
		var label := Label.new()
		label.text = key
		label.mouse_filter = Control.MOUSE_FILTER_IGNORE
		label.add_theme_color_override("font_color", color)
		row.add_child(label)
	badge.add_child(row)
	return badge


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
		var bust := Art.portrait(_portrait_path) as AtlasTexture
		# Idle sprites have nine rows of head pixels followed by the shoulders.
		bust.region.size.y = 13 if "human_boy" in _portrait_path else 12
		%Portrait.texture = bust
	var age := "%s / %d yr" % [data.stage, data.age]
	var deceased: bool = data.get("dead", false)
	_vitals.visible = not deceased
	%HealthStatus.visible = not deceased
	%Follow.visible = not deceased
	_info.get_node("Age").text = age
	if deceased:
		_info.get_node("Age").tooltip_text = "Born: %s\nDied: %s (age %d)\nCause: %s" % [
			data.birth_date, data.death_date, data.age, data.cause]
		_info.get_node("Job").text = "Deceased"
		_info.get_node("Job").tooltip_text = _info.get_node("Age").tooltip_text
		return
	_info.get_node("Age").text = age + (" / Leader" if data.get("is_leader", false) else "")
	var leader := "Village leader: %s (#%d)" % [data.leader_name, data.leader_id] if data.get("leader_id", 0) else ""
	_info.get_node("Age").tooltip_text = ("Elder at %.2f years / Natural lifespan: %.2f years\n" % [
		data.elder_age, data.lifespan]) + ("Fitness: 40%% age, 40%% efficiency, 20%% condition.\nNet contribution: %.1f / Efficiency: %.1f%%" % [
		data.net_value, 100 * data.efficiency]) + ("\n" + leader if leader else "") + "\n" + data.age_effects
	var job := String(data.get("job", ""))
	_info.get_node("Job").text = job
	_info.get_node("Job").tooltip_text = String(data.get("job_detail", ""))
	var health: float = data.hp / _maximum
	var hp_bar := _vitals.get_node("HP/Bar") as ProgressBar
	var shown := _maximum if health >= 1.0 else clampi(ceili(data.hp), 1, _maximum - 1)
	_vitals.get_node("HP/Value").text = "%d/%d" % [shown, _maximum]
	hp_bar.value = 100.0 * health
	hp_bar.self_modulate = Color("e26548") if health <= 0.25 else (Color("edb653") if health <= 0.5 else Color("9ac963"))
	var details := "%s · %.1f/%d HP" % ["Full HP" if health >= 1.0 else data.condition, data.hp, _maximum]
	if data.illness_damage > 0:
		details += "\nIllness damage: %.2f HP/s" % data.illness_damage
	if health < 1.0:
		if data.recovery_delay > 0:
			details += "\nRecovery delay: %ds" % ceili(data.recovery_delay)
		elif data.healing_rate > 0:
			details += "\nNatural healing: %.2f HP/s" % data.healing_rate
		else:
			details += "\nEat and get away from danger to recover."
	if data.mobility < 1.0:
		details += "\nMovement speed: %.0f%%" % (100 * data.mobility)
	hp_bar.tooltip_text = details + "\n" + _health_status(data)
	_vitals.get_node("Food/Bar").value = 100.0 * data.satiety
	_vitals.get_node("Food/Value").text = "%d%%" % roundi(data.satiety * 100)
	_vitals.get_node("Food/Bar").tooltip_text = "Fullness %d%%" % roundi(data.satiety * 100)
	_vitals.get_node("Energy/Bar").value = 100.0 * data.energy
	_vitals.get_node("Energy/Value").text = "%d%%" % roundi(data.energy * 100)
	_vitals.get_node("Energy/Bar").tooltip_text = "Energy %d%%" % roundi(data.energy * 100)


func _health_status(data: Dictionary) -> String:
	var conditions: PackedStringArray = []
	var immunity: PackedStringArray = []
	var details := "Disease resistance: %.0f%% (Vitality, age, hunger and fatigue)" % (100 * data.resistance)
	if data.thermal_stress > 0 or data.thermal_rate != 0:
		var warning: String = data.thermal_condition
		if warning.is_empty():
			warning = "Recovering" if data.thermal_rate == 0 else ("Heat exposure" if data.thermal_rate > 0 else "Cold exposure")
		conditions.append("%s %d%%" % [warning, mini(99, floori(data.thermal_stress * 100))])
		if data.thermal_rate != 0:
			details += "\nFatal in %.1fs at this temperature. Seek shelter or milder terrain." % data.thermal_seconds
		else:
			details += "\nRecovering from temperature exposure."
	if data.cancer_years_left > 0:
		conditions.append("Cancer")
		details += "\nCancer · incurable · %.2f years remaining" % data.cancer_years_left
		details += "\nMovement, work, attack damage and healing: %.0f%% of normal" % (100 * data.capacity)
	if data.disease != "None":
		if data.incubation > 0:
			conditions.append("%s (incubating)" % data.disease)
			details += "\nSymptoms begin in %ds" % ceili(data.incubation)
		else:
			conditions.append(data.disease)
			details += "\nContagious · %ds of symptoms left at normal pace" % ceili(data.symptoms)
	if data.infection > 0:
		conditions.append("Infected wound")
		details += "\nWound infection · %ds left at normal pace" % ceili(data.infection)
	if data.starving:
		conditions.append("Starving")
	if data.exhausted:
		conditions.append("Exhausted")
	if data.cold_immunity > 0:
		immunity.append("Cold %ds" % ceili(data.cold_immunity))
	if data.fever_immunity > 0:
		immunity.append("Fever %ds" % ceili(data.fever_immunity))
	var status: String = data.condition if conditions.is_empty() else " · ".join(conditions)
	if not immunity.is_empty():
		status += "   /   Immune: " + ", ".join(immunity)
	if data.symptoms > 0 or data.infection > 0:
		details += "\nRest speeds recovery by 50%."
	%HealthStatus.text = status
	%HealthStatus.modulate = Color("ffbd80") if not conditions.is_empty() else Color("b9d9c1")
	%HealthStatus.tooltip_text = status + "\n" + details
	return %HealthStatus.tooltip_text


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
		var color: Color = GROUP_COLORS[GROUPS[group]]
		var panel := PanelContainer.new()
		panel.add_theme_stylebox_override("panel", preload("res://ui/profile_inset.tres"))
		panel.size_flags_vertical = Control.SIZE_EXPAND_FILL
		rows.add_child(panel)
		var column := VBoxContainer.new()
		column.alignment = BoxContainer.ALIGNMENT_CENTER
		column.add_theme_constant_override("separation", 5)
		panel.add_child(column)
		var header := Label.new()
		header.theme_type_variation = &"Heading"
		header.add_theme_color_override("font_color", color)
		column.add_child(header)
		header.text = GROUPS[group]
		var grid := GridContainer.new()
		grid.columns = 2
		grid.add_theme_constant_override("h_separation", 24)
		grid.add_theme_constant_override("v_separation", 6)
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
			_add_gene(grid, gene, score, origin, hint, color)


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
