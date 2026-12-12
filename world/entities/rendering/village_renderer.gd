extends Node2D

const STOCKPILE := preload("res://assets/resource/stockpile/stockpile_base.svg")
const BUILDINGS: Array[Texture2D] = [
	preload("res://assets/structures/houses/tier1/house_tier_1_site.svg"),
	preload("res://assets/structures/houses/tier1/house_tier_1_frame.svg"),
	preload("res://assets/structures/houses/tier1/house_tier_1_complete.svg"),
	preload("res://assets/structures/houses/tier2/house_tier_2_site.svg"),
	preload("res://assets/structures/houses/tier2/house_tier_2_frame.svg"),
	preload("res://assets/structures/houses/tier2/house_tier_2_complete.svg"),
	preload("res://assets/structures/houses/tier3/house_tier_3_site.svg"),
	preload("res://assets/structures/houses/tier3/house_tier_3_frame.svg"),
	preload("res://assets/structures/houses/tier3/house_tier_3_complete.svg"),
	preload("res://assets/structures/townhalls/tier1/town_hall_tier_1_site.svg"),
	preload("res://assets/structures/townhalls/tier1/town_hall_tier_1_frame.svg"),
	preload("res://assets/structures/townhalls/tier1/town_hall_tier_1_complete.svg"),
	preload("res://assets/structures/townhalls/tier2/town_hall_tier_2_site.svg"),
	preload("res://assets/structures/townhalls/tier2/town_hall_tier_2_frame.svg"),
	preload("res://assets/structures/townhalls/tier2/town_hall_tier_2_complete.svg"),
	preload("res://assets/structures/townhalls/tier3/town_hall_tier_3_site.svg"),
	preload("res://assets/structures/townhalls/tier3/town_hall_tier_3_frame.svg"),
	preload("res://assets/structures/townhalls/tier3/town_hall_tier_3_complete.svg"),
]

var _sites: Dictionary[Vector2i, Sprite2D] = {}


func clear() -> void:
	for sprite in _sites.values():
		remove_child(sprite)
		sprite.queue_free()
	_sites.clear()


func sync(sites: Dictionary[Vector2i, int], tile_size: float) -> void:
	for tile in sites:
		var stage := sites[tile]
		var texture := STOCKPILE if stage == -1 else BUILDINGS[stage]
		var sprite: Sprite2D = _sites.get(tile)
		if sprite == null:
			sprite = Sprite2D.new()
			sprite.position = (Vector2(tile) + Vector2(0.5, 0.625)) * tile_size
			sprite.scale = Vector2.ONE * (tile_size / 32.0)
			sprite.offset.y = -10.0 if stage >= 9 else -4.0
			_sites[tile] = sprite
			add_child(sprite)
		if sprite.texture != texture:
			sprite.texture = texture
