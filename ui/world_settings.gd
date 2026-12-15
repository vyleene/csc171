extends ScrollContainer

signal back_requested
signal world_submitted(seed_text: String, size: Vector2i, condition: String)

const LABELS := {"classic": "Non-GA", "classic-ga": "GA", "ga": "Study GA", "uniform": "Non-GA (uniform selection)"}
var _condition := "classic"

@onready var _seed: LineEdit = %Seed
@onready var _seed_error: Label = %SeedError
@onready var _seed_hint := _seed_error.text
@onready var _small: Button = %Small
@onready var _large: Button = %Large


func _ready() -> void:
	%Back.pressed.connect(func() -> void: back_requested.emit())
	%Randomize.pressed.connect(_randomize_seed)
	%LoadWorld.pressed.connect(_submit)
	for button in [%NonGA, %GA, %StudyGA, %Uniform]:
		button.pressed.connect(_update_trait_hint.bind(button.get_meta("condition")))
	_update_trait_hint(_condition)
	_seed.text_changed.connect(func(_value: String) -> void: _restore_seed_hint())
	_seed.text_submitted.connect(func(_value: String) -> void: _submit())


func _update_trait_hint(condition: String) -> void:
	_condition = condition
	var study := condition in ["ga", "uniform"]
	var selection := "Pairs are weighted by health, fullness and rest."
	var profile := "Children inherit attributes and traits with occasional mutations."
	if condition in ["uniform", "classic"]:
		selection = "Non-GA (uniform selection) gives each eligible pair the same chance." if study else "The first eligible pair has children."
		profile = "Children roll fresh attributes and traits."
	%TraitHint.text = selection + "\n" + profile
	if study:
		%TraitHint.text += "\nStudy v1 requires nearby routes and separates random streams."


func focus_seed() -> void:
	_seed.grab_focus()
	_seed.caret_column = _seed.text.length()


func _randomize_seed() -> void:
	_seed.text = str(randi())
	_restore_seed_hint()


func _restore_seed_hint() -> void:
	_seed_error.text = _seed_hint
	_seed_error.remove_theme_color_override("font_color")


func _submit() -> void:
	var seed_text := _seed.text.strip_edges()
	if seed_text.is_empty():
		_seed_error.add_theme_color_override("font_color", Color(1, 0.72, 0.62))
		_seed_error.text = "Enter a seed or choose Randomize."
		focus_seed()
		return

	var tiles := 256
	if _small.button_pressed:
		tiles = 128
	elif _large.button_pressed:
		tiles = 512
	world_submitted.emit(seed_text, Vector2i(tiles, tiles), _condition)
