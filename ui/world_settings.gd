extends ScrollContainer

signal back_requested
signal world_submitted(seed_text: String, size: Vector2i, use_ga: bool)

@onready var _seed: LineEdit = %Seed
@onready var _seed_error: Label = %SeedError
@onready var _seed_hint := _seed_error.text
@onready var _small: Button = %Small
@onready var _large: Button = %Large


func _ready() -> void:
	%Back.pressed.connect(func() -> void: back_requested.emit())
	%Randomize.pressed.connect(_randomize_seed)
	%LoadWorld.pressed.connect(_submit)
	%GA.toggled.connect(_update_trait_hint)
	_update_trait_hint(%GA.button_pressed)
	_seed.text_changed.connect(func(_value: String) -> void: _restore_seed_hint())
	_seed.text_submitted.connect(func(_value: String) -> void: _submit())


func _update_trait_hint(use_ga: bool) -> void:
	%TraitHint.text = (
		"Healthier, better-fed and better-rested pairs are more likely to have children.\nChildren inherit attributes and traits, with occasional mutations."
		if use_ga else "The first eligible pair has children.\nChildren roll their own attributes and traits."
	)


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
	world_submitted.emit(seed_text, Vector2i(tiles, tiles), %GA.button_pressed)
