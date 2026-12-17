extends PanelContainer

signal family_requested(index: int)

const Profile = preload("res://ui/human_profile.gd")
const WorldScene = preload("res://world/scene.gd")
const GOLD := Color("ffcf65")
const MINT := Color("8ae7ab")
const SKY := Color("82d8ff")
enum View { POPULATION, HISTORY, GENERATIONS, LINEAGES }

@onready var _table: Tree = $Contents/Table
@onready var _chart: Control = $Contents/Chart
@onready var _trait: OptionButton = $Contents/Trait
@onready var _sort: OptionButton = $Contents/Sort
@onready var _summary: Label = $Contents/Summary

var _scene: WorldScene
var _view := View.POPULATION
var _samples: Array = []
var _last_counts := {}
var _last_alive := -1
var _cohort_revision := -1
var _lineage_key := Vector3i(-1, -1, -1)


func _ready() -> void:
	$Contents/Header/Close.pressed.connect(hide)
	_table.item_activated.connect(func():
		if _view == View.LINEAGES and _table.get_selected():
			family_requested.emit(_table.get_selected().get_metadata(0)))
	for button: Button in $Contents/Tabs.get_children():
		button.pressed.connect(_select.bind(button.get_index()))
	for title in ["Most frequent first", "Least frequent (expressed only)", "No carriers", "Alphabetical"]:
		_sort.add_item(title)
	_sort.item_selected.connect(func(_index): _select(View.POPULATION))
	_trait.item_selected.connect(func(_index): _chart.queue_redraw())
	_chart.draw.connect(_draw_history)
	_chart.mouse_exited.connect(_chart.queue_redraw)
	_chart.mouse_entered.connect(_chart.queue_redraw)
	_chart.gui_input.connect(func(event):
		if event is InputEventMouseMotion:
			_chart.queue_redraw())


func open(scene: WorldScene) -> void:
	_scene = scene
	_samples.clear()
	show()
	_select(_view)


func _select(view: int) -> void:
	_view = view
	for button: Button in $Contents/Tabs.get_children():
		button.button_pressed = button.get_index() == view
	_chart.visible = view == View.HISTORY
	_trait.visible = _chart.visible
	_table.visible = not _chart.visible
	_sort.visible = view == View.POPULATION
	_last_counts = {}
	_cohort_revision = -1
	_lineage_key = Vector3i(-1, -1, -1)
	_summary.tooltip_text = ""
	_summary.mouse_filter = Control.MOUSE_FILTER_PASS
	refresh()


func refresh() -> void:
	var humans = _scene._humans
	var year: int = humans.WorldYear()
	$Contents/Header/Title.text = "Evolution    /    Year %d" % year
	match _view:
		View.POPULATION:
			_population(humans.EvolutionPopulation())
		View.HISTORY:
			_summary.text = "Start of each year  /  Living humans only  /  Hover to inspect a year"
			if _samples.is_empty() or _samples.back().year != year:
				_samples = humans.EvolutionHistory()
				if not _trait.item_count:
					for key: String in _samples[0].counts:
						_trait.add_item(key)
				_chart.queue_redraw()
		View.GENERATIONS:
			var revision := _scene._world.GetPopulationRevision()
			if revision != _cohort_revision:
				_cohort_revision = revision
				_generations(humans.FamilyGenerations())
		View.LINEAGES:
			var family: Dictionary = humans.FamilySummary()
			var key := Vector3i(year, family.count, family.alive)
			if key != _lineage_key:
				_lineage_key = key
				_lineages(humans.EvolutionLineages())


func _lineages(data: Dictionary) -> void:
	var diversity := "%.2f" % data.diversity if data.alive else "No data"
	var parenthood := "%d parents (%.2f effective)" % [data.parents, data.effective_parents] if data.births else "No births"
	var decline := "No annual decline recorded"
	if data.decline > 0:
		decline = "Largest drop in yearly samples: %d (Y%d) to %d (Y%d), down %.1f%%" % [
			data.peak, data.peak_year, data.trough, data.trough_year, 100 * data.decline]
	_summary.text = "Living: %d   /   Diversity: %s   /   %s\n%s\nLost lines: %d   /   Origins with zero share: %d   /   Double-click a name for its family tree." % [
		data.alive, diversity, parenthood, decline, data.lost, data.absent]
	_summary.tooltip_text = "Effective parents: equivalent number contributing equally to all births.\nA smaller number means parenthood was more concentrated.\nLost: neither the origin nor any descendants are alive.\nDeclines compare yearly samples and can miss shorter dips."
	var root := _columns(["Name", "Origin", "Children", "Living descendants", "Anchor share"])
	for i in 5:
		_table.set_column_custom_minimum_width(i, [196, 152, 90, 178, 175][i])
	_table.set_column_expand_ratio(0, 3)
	data.origins.sort_custom(func(a, b):
		return a.positions > b.positions if a.positions != b.positions else a.index < b.index)
	for origin: Dictionary in data.origins:
		var row := _table.create_item(root)
		row.set_metadata(0, origin.index)
		row.set_text(0, "%s  #%d" % [origin.name, origin.id])
		row.set_text(1, origin.origin)
		row.set_text(2, str(origin.children))
		row.set_text(3, str(origin.descendants))
		row.set_text(4, "%.2f%%" % (100 * origin.share) if data.alive else "No data")
		row.set_tooltip_text(2, "All direct children, including deceased.")
		row.set_tooltip_text(3, "Unique living descendants, excluding the origin.")
		row.set_tooltip_text(4, "%d of %d living gene positions. Tracks the selected parent at each birth, not exact genetic contributions." % [
			origin.positions, data.positions])
		if origin.lost:
			row.set_text(1, origin.origin + " / lost")
			row.set_custom_color(1, GOLD)
		elif origin.alive:
			row.set_custom_color(0, MINT)
		row.set_tooltip_text(0, "Living" if origin.alive else "Deceased")
		row.set_tooltip_text(1, origin.origin + (" / Lost lineage" if origin.lost else ""))


func _columns(titles: Array) -> TreeItem:
	_table.clear()
	_table.columns = titles.size()
	for i in titles.size():
		_table.set_column_title(i, titles[i])
		_table.set_column_expand_ratio(i, 1)
		_table.set_column_custom_minimum_width(i, 170)
	return _table.create_item()


func _population(data: Dictionary) -> void:
	var n: int = data.alive
	_summary.text = "Living: %d    /    " % n
	if n:
		_summary.text += "Latest: G%d    /    Mean fitness: %.2f%%    /    Traits per person: %.2f    /    No traits: %.2f%%" % [
			data.latest, data.fitness * 100, float(data.total_traits) / n, 100.0 * data.unexpressed / n]
	else:
		_summary.text += "No data"
	if _last_counts == data.counts and _last_alive == n:
		return
	_last_counts = data.counts
	_last_alive = n
	var root := _columns(["Trait", "Living", "Original founders", "Change (pct. points)"])
	var keys := _last_counts.keys()
	keys.sort()
	if _sort.selected == 0:
		keys.sort_custom(func(a, b): return _last_counts[a] > _last_counts[b])
	elif _sort.selected == 1:
		keys = keys.filter(func(key): return _last_counts[key] > 0)
		keys.sort_custom(func(a, b): return _last_counts[a] < _last_counts[b])
	elif _sort.selected == 2:
		keys = keys.filter(func(key): return not _last_counts[key])
	if keys.is_empty():
		_table.create_item(root).set_text(0, "No matching traits")
	for key: String in keys:
		var row := _table.create_item(root)
		row.set_text(0, key)
		row.set_text(1, Profile.prevalence(data, key))
		row.set_text(2, Profile.prevalence(data.founders, key))
		var change := Profile.prevalence_change(data, key)
		row.set_text(3, change)
		if change and change.to_float() > 0:
			row.set_custom_color(3, MINT)


func _generations(groups: Array) -> void:
	_summary.text = "All members, including deceased. G1 includes placements, unlike the founder baseline.\nGene means and diversity show changes from G1 in parentheses. A cohort of one has zero spread."
	var titles := ["Cohort"]
	for group: Dictionary in groups:
		titles.append("G%d" % (group.generation + 1))
	var root := _columns(titles)
	if groups.is_empty():
		return
	var fields: Array = ["Alive / total", "Diversity"] + groups[0].means.keys()
	for field: String in fields:
		var row := _table.create_item(root)
		row.set_text(0, field)
		for i in groups.size():
			var group: Dictionary = groups[i]
			if field == "Alive / total":
				row.set_text(i + 1, "%d / %d" % [group.alive, group.total])
				continue
			var value: float = group.diversity if field == "Diversity" else group.means[field]
			var base: float = groups[0].diversity if field == "Diversity" else groups[0].means[field]
			row.set_text(i + 1, "%.2f" % value if not i else "%.2f (%+.2f)" % [value, value - base])
			if field == "Diversity":
				row.set_custom_color(i + 1, GOLD)
				row.set_tooltip_text(i + 1, "Mean of the 12 gene-wise population standard deviations")


func _draw_history() -> void:
	if _samples.is_empty() or _trait.selected < 0:
		return
	var key := _trait.get_item_text(_trait.selected)
	var peak := 1
	for sample: Dictionary in _samples:
		peak = maxi(peak, sample.alive)
	var mouse := _chart.get_local_mouse_position()
	var width := _chart.size.x - 24
	var last := _samples.size() - 1
	var index := clampi(roundi((mouse.x - 12) / width * last), 0, last) if Rect2(Vector2.ZERO, _chart.size).has_point(mouse) else last
	var font := get_theme_default_font()
	var height := (_chart.size.y - 30) / 3
	for series in 3:
		var tint: Color = [SKY, MINT, GOLD][series]
		var top := series * height
		var plot := Rect2(12, top + 27, width, height - 37)
		_chart.draw_rect(plot, Color("201936"))
		var previous := Vector2.INF
		for i in _samples.size():
			var sample: Dictionary = _samples[i]
			var n: int = sample.alive
			var ratio := float(n) / peak
			if series == 1:
				ratio = sample.fitness
			elif series == 2 and n:
				ratio = float(sample.counts[key]) / n
			var point := Vector2(12 + width * i / maxi(1, last), plot.end.y - ratio * plot.size.y)
			var valid := series == 0 or n > 0
			if i == index:
				var title: String = ["Population", "Mean fitness", key][series]
				var value := str(n) if not series else ("%.2f%%" % (ratio * 100) if valid else "No data")
				var axis := str(peak) if not series else "100%"
				_chart.draw_string(font, Vector2(12, top + 19), "Year %d   /   %s: %s    (0 - %s)" % [sample.year, title, value, axis], 0, -1, 16, tint)
				_chart.draw_line(Vector2(point.x, plot.position.y), Vector2(point.x, plot.end.y), Color.WHITE, 1)
			if valid:
				if previous.is_finite():
					_chart.draw_line(previous, point, tint, 2, true)
				if i == index or not previous.is_finite():
					_chart.draw_circle(point, 4, tint)
			previous = point if valid else Vector2.INF
	_chart.draw_string(font, Vector2(12, _chart.size.y - 6), "Year 1", 0, -1, 16, SKY)
	if last:
		_chart.draw_string(font, Vector2(12, _chart.size.y - 6), "Year %d" % _samples.back().year, HORIZONTAL_ALIGNMENT_RIGHT, width, 16, SKY)
