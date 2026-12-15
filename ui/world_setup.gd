extends Control

signal world_requested(seed_text: String, size: Vector2i, condition: String)
signal continue_requested
signal cancel_requested

const WorldSettings = preload("res://ui/world_settings.gd")
const FADE_DURATION := 0.24

@onready var _menu: Control = $MainMenu
@onready var _settings: WorldSettings = $WorldSettings
@onready var _loading: Control = $Loading
@onready var _play: Button = $MainMenu/%Play
@onready var _continue: Button = $MainMenu/%Continue
@onready var _save_info: Label = $MainMenu/%SaveInfo
@onready var _cancel: Button = $Loading/Card/Content/Cancel
@onready var _status: Label = $Loading/Card/Content/Status

var _screen_fade: Tween


func _ready() -> void:
	_play.pressed.connect(_show_settings)
	_continue.pressed.connect(_continue_game)
	_cancel.pressed.connect(func() -> void:
		_cancel.disabled = true
		_status.text = "Cancelling…"
		cancel_requested.emit())
	_settings.back_requested.connect(_show_menu)
	_settings.world_submitted.connect(_show_loading)


func show_title(save: Dictionary, message := "") -> void:
	_loading.hide()
	_continue.visible = not save.is_empty()
	_play.text = "New world" if _continue.visible else "Play"
	_play.theme_type_variation = &"" if _continue.visible else &"PrimaryButton"
	if message.is_empty() and _continue.visible:
		message = "Seed %s   ·   Year %d   ·   %d × %d   ·   %s" % [
			save.seed, save.year, save.size, save.size, WorldSettings.LABELS[save.condition]]
	_save_info.text = message
	_save_info.visible = not message.is_empty()
	_show_menu()


func _continue_game() -> void:
	if not _menu.visible or not _continue.visible:
		return
	_menu.hide()
	_status.text = "Restoring world…"
	_cancel.disabled = false
	_cancel.show()
	_loading.show()
	_cancel.grab_focus()
	continue_requested.emit()


func show_progress(percent: int) -> void:
	if percent > 0 and not _cancel.disabled:
		_status.text = "Restoring world… %d%%" % percent


func finish_restore() -> void:
	_cancel.hide()


func _show_menu() -> void:
	_settings.hide()
	_menu.show()
	if _continue.visible:
		_continue.grab_focus()
	else:
		_play.grab_focus()
	_fade_in(_menu)


func _show_settings() -> void:
	_menu.hide()
	_settings.show()
	_settings.focus_seed()
	_fade_in(_settings)


func _show_loading(seed_text: String, map_size: Vector2i, condition: String) -> void:
	if not _settings.visible:
		return
	if _screen_fade != null:
		_screen_fade.kill()
	_settings.hide()
	_status.text = "Generating world…"
	_cancel.hide()
	_loading.show()
	world_requested.emit(seed_text, map_size, condition)


func _fade_in(screen: Control) -> void:
	if _screen_fade != null:
		_screen_fade.kill()
	if DisplayServer.accessibility_should_reduce_animation():
		screen.modulate.a = 1.0
		return

	screen.modulate.a = 0.0
	_screen_fade = create_tween().set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	_screen_fade.tween_property(screen, "modulate:a", 1.0, FADE_DURATION)
