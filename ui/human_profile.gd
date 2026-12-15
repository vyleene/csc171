extends PanelContainer

signal family_requested(index: int)
signal follow_requested(index: int)

const Art = preload("res://ui/hud_art.gd")
const Transition = preload("res://ui/hud_transition.gd")
const Icon = Art.Icon
const SCORE_BAR_WIDTH := 80
const SCORE_HINTS := {
	"Curiosity": "Encourages exploration and foraging.",
	"Endurance": "Reduces fatigue from travel and exertion.",
	"Strength": "Speeds up heavy work and improves strike damage.",
	"Intelligence": "Helps with crafting and learning skills.",
	"Sociability": "Builds affinity faster through greetings.",
	"Generosity": "Encourages sharing surplus food and supplies.",
	"Courage": "Influences caution around predators, hunting and taming.",
	"Diligence": "Encourages productive work and skill growth.",
	"Recall": "Remembers resource sites for 90 to 150 seconds.",
	"Vitality": "Improves healing while well fed.",
	"Dexterity": "Speeds up crafting, planting, weeding and harvesting.",
	"Empathy": "Encourages offering food to neighbors earlier.",
	"Gathering": "Gather wild food and stone up to 15% faster.",
	"Woodcraft": "Collect wood, chop and plant trees and craft axes up to 15% faster.",
	"Construction": "Build and upgrade up to 15% faster.\nEach building stage or pasture earns double practice.",
	"Farming": "Till, plant, water, weed and harvest up to 15% faster.",
	"Husbandry": "Handle livestock up to 15% faster.\nFeed, milk, collect eggs or harvest livestock. Taming earns double practice.",
	"Diplomacy": "Breaks leadership ties and helps win merger votes.\nLead other residents, greet other villages or negotiate mergers.\nLeaders earn practice twice a year, or three times with Natural Leader.",
	"Hunting": "Hunting takes up to 15% less effort at contact.\nSuccessful hunts earn triple practice.",
	"Provisioning": "Fetch provisions and stock pantries up to 15% faster.\nStocking a pantry earns double practice.",
	"Medicine": "Treat wounds up to 15% faster.\nCompleted treatments earn triple practice.",
}


const TRAIT_COLORS := {"Common": "f7ebd4", "Uncommon": "8ae7ab", "Rare": "ffcf65"}
const SHEETS := [
	preload("res://assets/ui/hud/traits_1_4x4.svg"),
	preload("res://assets/ui/hud/traits_2_4x4.svg"),
	preload("res://assets/ui/hud/traits_3_4x4.svg"),
]
var _selected_badge: Button
var _badges := ButtonGroup.new()
var _traits: Dictionary
var _catalog: Dictionary
var _showing_catalog := false
var _spent := false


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


@onready var _info: VBoxContainer = $Contents/Header/Info
@onready var _vitals: HBoxContainer = $Contents/Vitals
var _skill_labels: Dictionary = {}
var _second_chance: Button
var _portrait_path := ""
var _maximum := 0
var inspected_index := -1


func _ready() -> void:
	minimum_size_changed.connect(_center)
	_info.get_node("Age").mouse_filter = Control.MOUSE_FILTER_PASS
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
	$Contents/Skills.visible = index == 2
	_center()


func display(person: Dictionary) -> void:
	$SkillRefresh.stop()
	_skill_labels.clear()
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
	_spent = person.vitals.second_chance_spent
	_fill_traits(false)
	_update_vitals(person.vitals)
	_fill_scores($Contents/Rows, person.scores, false, person.sources, person.changes)
	_fill_scores($Contents/Skills, person.skills, true)
	$Contents/Tabs/Traits.button_pressed = true
	_select_tab(0)
	$SkillRefresh.start()


func _fill_traits(catalog: bool) -> void:
	_showing_catalog = catalog
	_selected_badge = null
	_second_chance = null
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
		if key == "Second Chance" and _traits.has(key):
			_second_chance = badge
		badge.add_theme_color_override("font_color", Color(TRAIT_COLORS[entry.rarity]))
		var detail := "%s / Fresh chance if eligible %.1f%%" % [entry.rarity, 100 * entry.chance]
		if entry.source != "":
			detail = entry.source + " / " + detail
		if entry.opposite != "":
			detail += " / Opposes " + entry.opposite
		badge.tooltip_text = detail + "\n" + entry.effect
		named.add_child(badge)
		if _selected_badge == null:
			badge.button_pressed = true
			_describe(badge)
	scroll.scroll_vertical = 0
	if _spent:
		_mark_spent()


func refresh(humans) -> void:
	var vitals: Dictionary = humans.InspectVitals(inspected_index)
	if vitals.is_empty():
		display({})
		return
	_update_vitals(vitals)
	var skills: Dictionary = humans.InspectSkills(inspected_index)
	for key in _skill_labels:
		_set_score(_skill_labels[key], skills[key])


func _mark_spent() -> void:
	if _second_chance:
		_second_chance.text = "Second Chance (used)"
		_second_chance.tooltip_text = _second_chance.tooltip_text.get_slice("\n", 0) + "\nAlready survived a fatal predator hit."
		if _selected_badge == _second_chance:
			_describe(_second_chance)


func _update_vitals(data: Dictionary) -> void:
	if data.second_chance_spent and not _spent:
		_spent = true
		_mark_spent()
	if data.portrait != _portrait_path:
		_portrait_path = data.portrait
		$Contents/Header/Portrait.texture = Art.portrait(_portrait_path)
	var age := "%s / %d yr" % [data.stage, data.age]
	_info.get_node("Age").text = age + (" / Leader" if data.get("is_leader", false) else "")
	_info.get_node("Age").tooltip_text = "Village leader: %s (#%d)" % [data.leader_name, data.leader_id] if data.get("leader_id", 0) else ""
	var job := String(data.get("job", ""))
	_info.get_node("Job").visible = not job.is_empty()
	_info.get_node("Job").text = job
	_info.get_node("Job").tooltip_text = String(data.get("job_detail", ""))
	var action := String(data.action).capitalize()
	_info.get_node("Action").text = action
	_info.get_node("Action").tooltip_text = action
	_vitals.get_node("HP/Value").text = "%d/%d" % [ceili(data.hp), _maximum]
	_vitals.get_node("HP/Bar").value = 100.0 * data.hp / _maximum
	_vitals.get_node("HP/Bar").tooltip_text = "Health"
	_vitals.get_node("Food/Bar").value = 100.0 * data.satiety
	_vitals.get_node("Food/Value").text = "%d%%" % roundi(data.satiety * 100)
	_vitals.get_node("Food/Bar").tooltip_text = "Fullness %d%%" % roundi(data.satiety * 100)
	_vitals.get_node("Energy/Bar").value = 100.0 * data.energy
	_vitals.get_node("Energy/Value").text = "%d%%" % roundi(data.energy * 100)
	_vitals.get_node("Energy/Bar").tooltip_text = "Energy %d%%" % roundi(data.energy * 100)


func _fill_scores(rows: GridContainer, scores: Dictionary, learned: bool, sources := {}, changes := {}) -> void:
	for child in rows.get_children():
		rows.remove_child(child)
		child.queue_free()
	for trait_name: String in scores:
		var title := Label.new()
		title.text = trait_name
		title.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		var source := "Learned" if learned else String(sources[trait_name])
		title.tooltip_text = source + " / Out of 100. " + SCORE_HINTS.get(trait_name, "")
		title.mouse_filter = Control.MOUSE_FILTER_PASS
		var heading := VBoxContainer.new()
		heading.add_theme_constant_override("separation", 0)
		heading.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		heading.add_child(title)
		var origin := Label.new()
		origin.add_theme_font_size_override("font_size", 14)
		origin.add_theme_color_override("font_color", Color("8ae7ab") if learned else Color("ffcf65"))
		origin.text = source
		if changes.has(trait_name):
			var change: Dictionary = changes[trait_name]
			var delta: int = scores[trait_name] - change.before
			var parent := source.get_slice(" ", 0)
			origin.text = "%s %d %+d" % [parent, change.before, delta]
			title.tooltip_text = "%s rolled a mutation of %+d from %d. Final score %d." % [
				trait_name, change.step, change.before, scores[trait_name]] + "\n" + title.tooltip_text
			if delta != change.step:
				origin.text += " (limit)"
		origin.mouse_filter = Control.MOUSE_FILTER_PASS
		origin.tooltip_text = title.tooltip_text
		heading.add_child(origin)
		rows.add_child(heading)
		var value := Label.new()
		value.custom_minimum_size.x = SCORE_BAR_WIDTH + 44
		if learned:
			_skill_labels[trait_name] = value
		value.horizontal_alignment = HORIZONTAL_ALIGNMENT_RIGHT
		var color := Color("8ae7ab") if learned else Color("ffcf65")
		value.add_theme_color_override("font_color", color)
		var track := ColorRect.new()
		track.position = Vector2(0, 6)
		track.size = Vector2(SCORE_BAR_WIDTH, 8)
		track.color = Color("15132b")
		track.mouse_filter = Control.MOUSE_FILTER_IGNORE
		value.add_child(track)
		var fill := ColorRect.new()
		fill.name = "Fill"
		fill.position = track.position
		fill.color = color
		fill.mouse_filter = Control.MOUSE_FILTER_IGNORE
		value.add_child(fill)
		_set_score(value, scores[trait_name])
		rows.add_child(value)


func _set_score(label: Label, score: int) -> void:
	label.text = str(score)
	label.get_node("Fill").size = Vector2(roundi(score * SCORE_BAR_WIDTH / 100.0), 8)
