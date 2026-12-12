extends CenterContainer


func _ready() -> void:
	%Activity.visible = not DisplayServer.accessibility_should_reduce_animation()
