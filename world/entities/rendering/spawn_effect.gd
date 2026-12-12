extends Sprite2D

# Only replace the rendered pixels. Movement, hit points and simulation clips
# keep updating on the original sprite while the introduction is playing.
var _source: Node2D
var _elapsed := 0.0
var _tint: Color


static func start(sprite: Node2D) -> void:
	if not is_instance_valid(sprite) or not sprite.is_inside_tree() or sprite.is_queued_for_deletion():
		return
	var path: String
	if sprite is AnimatedSprite2D:
		var atlas := sprite.sprite_frames.get_frame_texture(&"idle", 0) as AtlasTexture
		path = atlas.atlas.resource_path.replace("_idle_4x4.svg", "_spawn_4x4.svg")
	elif sprite is Sprite2D:
		var atlas := sprite.texture as AtlasTexture
		var index := int(atlas.region.position.x / atlas.region.size.x)
		path = "res://assets/animals/animal_egg_%d_spawn_4x4.svg" % index
	else:
		return
	if not ResourceLoader.exists(path):
		return
	var effect := new()
	effect.texture = load(path)
	effect.hframes = 4
	effect.vframes = 4
	effect._source = sprite
	effect._tint = sprite.self_modulate
	sprite.self_modulate.a = 0.0
	sprite.add_child(effect)
	effect._process(0.0)


func _process(delta: float) -> void:
	_elapsed += delta
	var index := int(_elapsed * 32)
	if index >= 16:
		_source.self_modulate = _tint
		queue_free()
		return
	frame = index
	flip_h = _source.flip_h
	offset = _source.offset
