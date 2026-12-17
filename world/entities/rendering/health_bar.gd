extends Node2D

var _fill := 0
var _color: Color


# Only injured sprites allocate a bar. Invert the sprite scale to keep bars uniform.
static func sync(sprite: AnimatedSprite2D, fraction: float, tile_size: float) -> void:
	if fraction >= 1.0 and sprite.get_child_count() == 0:
		return
	var bar := sprite.get_node_or_null(^"HealthBar")
	if fraction >= 1.0 or fraction <= 0.0:
		if bar != null:
			bar.hide()
		return
	if bar == null:
		bar = new()
		bar.name = &"HealthBar"
		bar.z_index = 2
		sprite.add_child(bar)
	bar.show()
	bar.scale = Vector2.ONE * (tile_size / 64.0) / sprite.scale
	var texture := sprite.sprite_frames.get_frame_texture(sprite.animation, 0)
	bar.position = Vector2(0, sprite.offset.y - texture.get_height() * 0.5 - 6 * bar.scale.y)
	bar.set_fraction(fraction)


func set_fraction(fraction: float) -> void:
	var pixels := clampi(roundi(24 * fraction), 1, 23)
	var color := Color("9ac963") if fraction > 0.5 else Color("edb653") if fraction > 0.25 else Color("e26548")
	if pixels != _fill or color != _color:
		_fill = pixels
		_color = color
		queue_redraw()


func _draw() -> void:
	draw_rect(Rect2(-13, -2, 26, 5), Color("241b19"))
	draw_rect(Rect2(-12, -1, 24, 3), Color("654139"))
	draw_rect(Rect2(-12, -1, _fill, 3), _color)
