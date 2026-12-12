extends PanelContainer

const Art = preload("res://ui/hud_art.gd")
const Icon = Art.Icon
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
	"Gathering": "Practice gathering food and stone.",
	"Woodcraft": "Practice collecting wood, chopping trees and crafting axes.",
	"Construction": "Practice building structures and pastures.",
	"Farming": "Practice tilling, planting, watering, weeding and harvesting.",
	"Husbandry": "Practice taming, feeding and harvesting livestock.",
}


const TRAIT_COLORS := {"Common": "f7ebd4", "Uncommon": "8ae7ab", "Rare": "ffcf65"}
const TRAIT_ICONS := {
	"Green Thumb": Icon.SPROUT, "Beast Friend": Icon.PAW, "Genius": Icon.BOOK,
	"Kindhearted": Icon.HEART, "Regenerative": Icon.HEART, "Workaholic": Icon.HAMMER,
	"Long-Lived": Icon.CLOCK, "Lightning Fast": Icon.FASTEST, "Sluggish": Icon.CLOCK,
	"Natural Leader": Icon.PEOPLE, "Lazy": Icon.MOON, "Tireless": Icon.SUN,
	"Second Chance": Icon.HEART, "Mentor": Icon.BOOK, "Storyteller": Icon.SCROLL,
	"Seed Saver": Icon.SPROUT, "Rainmaker": Icon.SPROUT, "Berry Nose": Icon.PINE,
	"Pack Rat": Icon.PAW, "Catnapper": Icon.MOON, "Team Player": Icon.PEOPLE,
	"Lone Wolf": Icon.PAW, "Living Map": Icon.SCROLL, "Scatterbrain": Icon.CLOCK,
}

@onready var _info: VBoxContainer = $Contents/Header/Info
@onready var _vitals: HBoxContainer = $Contents/Vitals
var _skill_labels: Dictionary = {}
var _second_chance: Button
var _portrait_path := ""
var _maximum := 0
var inspected_index := -1


func _ready() -> void:
	_info.get_node("Line/Close").pressed.connect(display.bind({}))
	for tab: Button in $Contents/Tabs.get_children():
		tab.pressed.connect(_select_tab.bind(tab.get_index()))
	for stat in ["HP", "Food", "Energy"]:
		var row := _vitals.get_node(stat)
		row.get_node("Icon").texture = Art.icon({"HP": Icon.HEART, "Food": Icon.SPROUT, "Energy": Icon.MOON}[stat])
		row.get_node("Bar").self_modulate = Color({"HP": "ff6564", "Food": "99da66", "Energy": "79c8ff"}[stat])


func _select_tab(index: int) -> void:
	$Contents/TraitScroll.visible = index == 0
	$Contents/Rows.visible = index == 1
	$Contents/Skills.visible = index == 2
	reset_size()


func display(person: Dictionary) -> void:
	$SkillRefresh.stop()
	_skill_labels.clear()
	_second_chance = null
	visible = not person.is_empty()
	if not visible:
		inspected_index = -1
		return
	inspected_index = person.index
	_maximum = person.max_hp
	_info.get_node("Line/Title").text = "Human #%d" % person.id
	var scroll: ScrollContainer = $Contents/TraitScroll
	var named: VBoxContainer = scroll.get_node("Named")
	for child in named.get_children():
		named.remove_child(child)
		child.queue_free()
	if person.traits.is_empty():
		var empty := Label.new()
		empty.text = "No named traits"
		named.add_child(empty)
	for key in person.traits:
		var entry: Dictionary = person.traits[key]
		var badge := Button.new()
		badge.theme_type_variation = &"Bare"
		badge.alignment = HORIZONTAL_ALIGNMENT_LEFT
		badge.icon = Art.icon(TRAIT_ICONS.get(key, Icon.STAR))
		badge.add_theme_constant_override("icon_max_width", 20)
		badge.add_theme_constant_override("h_separation", 8)
		badge.text = key
		if key == "Second Chance":
			_second_chance = badge
		badge.add_theme_color_override("font_color", Color(TRAIT_COLORS[entry.rarity]))
		badge.tooltip_text = "%s / %s" % [entry.rarity, entry.effect]
		badge.focus_mode = Control.FOCUS_NONE
		named.add_child(badge)
	scroll.custom_minimum_size.y = minf(named.get_combined_minimum_size().y, 200.0)
	scroll.scroll_vertical = 0
	_update_vitals(person.vitals)
	_fill_scores($Contents/Rows, person.scores, false)
	_fill_scores($Contents/Skills, person.skills, true)
	$Contents/Tabs/Traits.button_pressed = true
	_select_tab(0)
	$SkillRefresh.start()


func refresh(humans) -> void:
	var vitals: Dictionary = humans.InspectVitals(inspected_index)
	if vitals.is_empty():
		display({})
		return
	_update_vitals(vitals)
	var skills: Dictionary = humans.InspectSkills(inspected_index)
	for key in _skill_labels:
		_set_score(_skill_labels[key], skills[key])


func _update_vitals(data: Dictionary) -> void:
	if _second_chance and data.second_chance_spent:
		_second_chance.text = "Second Chance (used)"
		_second_chance.tooltip_text = "Rare / Already survived a fatal predator hit"
	if data.portrait != _portrait_path:
		_portrait_path = data.portrait
		$Contents/Header/Portrait.texture = Art.portrait(_portrait_path)
	_info.get_node("Age").text = "%s / %d yr" % [data.stage, data.age]
	var action := String(data.action).capitalize()
	_info.get_node("Action").text = action
	_info.get_node("Action").tooltip_text = action
	_vitals.get_node("HP/Value").text = "%d/%d" % [ceili(data.hp), _maximum]
	_vitals.get_node("HP/Bar").value = 100.0 * data.hp / _maximum
	_vitals.get_node("HP/Bar").tooltip_text = "Health"
	_vitals.get_node("Food/Bar").value = 100.0 * data.satiety
	_vitals.get_node("Food/Bar").tooltip_text = "Fullness %d%%" % roundi(data.satiety * 100)
	_vitals.get_node("Energy/Bar").value = 100.0 * data.energy
	_vitals.get_node("Energy/Bar").tooltip_text = "Energy %d%%" % roundi(data.energy * 100)


func _fill_scores(rows: GridContainer, scores: Dictionary, learned: bool) -> void:
	for child in rows.get_children():
		rows.remove_child(child)
		child.queue_free()
	for trait_name: String in scores:
		var title := Label.new()
		title.text = trait_name
		title.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		title.tooltip_text = "Out of 100. " + SCORE_HINTS.get(trait_name, "")
		title.mouse_filter = Control.MOUSE_FILTER_PASS
		rows.add_child(title)
		var value := Label.new()
		value.custom_minimum_size.x = 90
		if learned:
			_skill_labels[trait_name] = value
		value.horizontal_alignment = HORIZONTAL_ALIGNMENT_RIGHT
		var color := Color("8ae7ab") if learned else Color("ffcf65")
		value.add_theme_color_override("font_color", color)
		var track := ColorRect.new()
		track.position = Vector2(0, 7)
		track.size = Vector2(50, 6)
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
	label.get_node("Fill").size = Vector2(roundi(score * 0.5), 6)
