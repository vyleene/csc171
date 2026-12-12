extends RefCounted

const BLOOM := preload("res://assets/ui/hud/bloom_4x4.svg")
const GLINT := preload("res://assets/ui/hud/glint_4x4.svg")


static func play(host: Control, at: Vector2, opening: bool) -> void:
	if not host.is_visible_in_tree() or DisplayServer.accessibility_should_reduce_animation():
		return
	var spark := Sprite2D.new()
	spark.texture = BLOOM if opening else GLINT
	spark.hframes = 4
	spark.vframes = 4
	spark.position = at
	spark.scale = Vector2(1.5, 1.5)
	host.add_child(spark)
	var tween := spark.create_tween()
	tween.tween_method(func(index: int) -> void: spark.frame = index, 0, 15, 0.32)
	tween.tween_callback(spark.queue_free)
