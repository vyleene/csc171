extends Control

signal world_requested(seed_text: String, size: Vector2i, use_ga: bool)

const WorldSettings = preload("res://ui/world_settings.gd")
const FADE_DURATION := 0.24

@onready var _menu: Control = $MainMenu
@onready var _settings: WorldSettings = $WorldSettings
@onready var _loading: Control = $Loading
@onready var _play: Button = $MainMenu/%Play

var _screen_fade: Tween


func _ready() -> void:
	_play.pressed.connect(_show_settings)
	_settings.back_requested.connect(_show_menu)
	_settings.world_submitted.connect(_show_loading)
	_play.grab_focus()
	_fade_in(_menu)


func _show_menu() -> void:
	_settings.hide()
	_menu.show()
	_play.grab_focus()
	_fade_in(_menu)


func _show_settings() -> void:
	_menu.hide()
	_settings.show()
	_settings.focus_seed()
	_fade_in(_settings)


func _show_loading(seed_text: String, size: Vector2i, use_ga: bool) -> void:
	if not _settings.visible:
		return
	if _screen_fade != null:
		_screen_fade.kill()
	_settings.hide()
	_loading.show()
	world_requested.emit(seed_text, size, use_ga)


func _fade_in(screen: Control) -> void:
	if _screen_fade != null:
		_screen_fade.kill()
	if DisplayServer.accessibility_should_reduce_animation():
		screen.modulate.a = 1.0
		return

	screen.modulate.a = 0.0
	_screen_fade = create_tween().set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	_screen_fade.tween_property(screen, "modulate:a", 1.0, FADE_DURATION)
