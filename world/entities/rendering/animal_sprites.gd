extends RefCounted

var _sprites: Dictionary[int, Node2D] = {}


func show_sprite(parent: Node2D, id: int, position: Vector2, species_name: String, animated: bool) -> Node2D:
	var sprite: Node2D = _sprites.get(id)
	if sprite == null:
		if animated:
			sprite = AnimatedSprite2D.new()
		else:
			sprite = Sprite2D.new()
		sprite.position = position
		sprite.set_meta(&"species_name", species_name)
		_sprites[id] = sprite
		parent.add_child(sprite)
	return sprite


func remove_missing(parent: Node2D, ids: PackedInt64Array, count: int) -> void:
	# Called after creating any newcomers. Matching counts mean every existing
	# sprite is live, even if births and deaths balanced in the simulation.
	if _sprites.size() == count:
		return
	var seen: Dictionary[int, bool] = {}
	for index in count:
		seen[ids[index]] = true
	for id in _sprites.keys():
		if seen.has(id):
			continue
		var sprite := _sprites[id]
		_sprites.erase(id)
		parent.remove_child(sprite)
		sprite.queue_free()
