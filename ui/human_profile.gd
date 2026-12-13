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
	"Woodcraft": "Collect wood, chop trees and craft axes up to 15% faster.",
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
const TRAIT_ICONS := {
	"Big Guy": 0,
	"Tiny": 1,
	"Lightning Fast": 2,
	"Sluggish": 3,
	"Iron Body": 4,
	"Frail": 5,
	"Tireless": 6,
	"Glutton": 7,
	"Small Appetite": 8,
	"Regenerative": 9,
	"Brave": 10,
	"Coward": 11,
	"Kindhearted": 12,
	"Greedy": 13,
	"Workaholic": 14,
	"Lazy": 15,
	"Adventurous": 16,
	"Homebody": 17,
	"Genius": 18,
	"Natural Leader": 19,
	"Green Thumb": 20,
	"Beast Friend": 21,
	"Long-Lived": 22,
	"Lucky": 23,
	"Second Chance": 24,
	"Mentor": 25,
	"Storyteller": 26,
	"Seed Saver": 27,
	"Rainmaker": 28,
	"Berry Nose": 29,
	"Pack Rat": 30,
	"Catnapper": 31,
	"Team Player": 32,
	"Lone Wolf": 33,
	"Living Map": 34,
	"Scatterbrain": 35,
}
var _selected_badge: Button
var _badges := ButtonGroup.new()


static func trait_icon(key: String) -> Texture2D:
	var index: int = TRAIT_ICONS.get(key, 38)
	var icon := AtlasTexture.new()
	@warning_ignore("integer_division")
	icon.atlas = SHEETS[index / 16]
	@warning_ignore("integer_division")
	icon.region = Rect2i(index % 4 * 24, index % 16 / 4 * 24, 24, 24)
	icon.filter_clip = true
	return icon


func _describe(badge: Button) -> void:
	_selected_badge = badge
	$Contents/Detail.text = badge.text + "  /  " + badge.tooltip_text.replace(" / ", "\n")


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
	$Contents/TraitScroll.visible = index == 0
	$Contents/Detail.visible = index == 0 and _selected_badge != null
	$Contents/Rows.visible = index == 1
	$Contents/Skills.visible = index == 2
	_center()


func display(person: Dictionary) -> void:
	$SkillRefresh.stop()
	_skill_labels.clear()
	_second_chance = null
	_selected_badge = null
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
	var scroll: ScrollContainer = $Contents/TraitScroll
	var named: GridContainer = scroll.get_node("Named")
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
		badge.custom_minimum_size.y = 42
		badge.toggle_mode = true
		badge.button_group = _badges
		badge.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		badge.mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND
		badge.pressed.connect(_describe.bind(badge))
		badge.pressed.connect(_spark.bind(badge))
		badge.alignment = HORIZONTAL_ALIGNMENT_LEFT
		badge.icon = trait_icon(key)
		badge.add_theme_constant_override("icon_max_width", 24)
		badge.add_theme_constant_override("h_separation", 8)
		badge.text = key
		if key == "Second Chance":
			_second_chance = badge
		badge.add_theme_color_override("font_color", Color(TRAIT_COLORS[entry.rarity]))
		# The HUD bitmap font has a hyphen but no Unicode minus glyph.
		badge.tooltip_text = "%s / %s" % [entry.rarity, entry.effect.replace("−", "-")]
		named.add_child(badge)
		if _selected_badge == null:
			badge.button_pressed = true
			_describe(badge)
	$Contents/Tabs/Traits.text = "Traits (%d)" % person.traits.size()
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
	if _second_chance and data.second_chance_spent and _second_chance.text == "Second Chance":
		_second_chance.text = "Second Chance (used)"
		_second_chance.tooltip_text = "Rare / Already survived a fatal predator hit"
		if _selected_badge == _second_chance:
			_describe(_second_chance)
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
