extends Button

const HOVER_TINT := Color(1.07, 1.05, 1.02)
const PRESS_TINT := Color(0.91, 0.89, 0.86)

var _feedback: Tween


func _ready() -> void:
	if DisplayServer.accessibility_should_reduce_animation():
		return

	mouse_entered.connect(func() -> void: _tint(HOVER_TINT, 0.14))
	mouse_exited.connect(func() -> void: _tint(Color.WHITE, 0.14))
	button_down.connect(func() -> void: _tint(PRESS_TINT, 0.07))
	button_up.connect(func() -> void: _tint(HOVER_TINT if is_hovered() else Color.WHITE, 0.14))
	visibility_changed.connect(_reset_tint)


func _reset_tint() -> void:
	if _feedback != null:
		_feedback.kill()
	self_modulate = Color.WHITE


func _tint(color: Color, duration: float) -> void:
	if _feedback != null:
		_feedback.kill()
	_feedback = create_tween()
	_feedback.tween_property(self, "self_modulate", color, duration)
