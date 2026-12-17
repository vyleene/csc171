extends Node2D

const STOCKPILE := preload("res://assets/resource/stockpile/stockpile_base.svg")
const FIRST_HALL_STAGE := 12
const LOFT_STAGE := FIRST_HALL_STAGE - 1
# Mature forest trees are roughly 2–2.8 tiles tall. Finished houses run
# from 1.26 to 1.86 tiles, with wider town halls marking the village center.
const HOUSE_SCALE := 2.125
const HALL_SCALE := 1.5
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
	# The loft adds dormers to the existing roof.
	preload("res://assets/structures/houses/tier3/house_tier_3_complete.svg"),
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
	preload("res://assets/structures/blacksmith/tier1/blacksmith_tier_1_site.svg"),
	preload("res://assets/structures/blacksmith/tier1/blacksmith_tier_1_frame.svg"),
	preload("res://assets/structures/blacksmith/tier1/blacksmith_tier_1_complete.svg"),
]

var _sites: Dictionary[Vector2i, Sprite2D] = {}


class Dormers extends Node2D:
	func _draw() -> void:
		for x in [-5, 2]:
			draw_rect(Rect2(x - 1, -20, 5, 5), Color("#1f1510"))
			draw_rect(Rect2(x, -21, 3, 5), Color("#cca06c"))
			draw_rect(Rect2(x - 1, -20, 5, 1), Color("#422717"))
			draw_rect(Rect2(x + 1, -19, 1, 2), Color("#ffbd63"))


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
			_sites[tile] = sprite
			add_child(sprite)
		if stage == LOFT_STAGE and sprite.get_child_count() == 0:
			sprite.add_child(Dormers.new())
		elif stage != LOFT_STAGE and sprite.get_child_count() > 0:
			sprite.get_child(0).free()
		if sprite.texture != texture:
			sprite.texture = texture
			sprite.scale = Vector2.ONE * (tile_size / 32.0)
			sprite.offset.y = -4.0
			if stage >= FIRST_HALL_STAGE and stage < 21:
				sprite.scale *= HALL_SCALE
				# Hall art ends at row 45 on a 48 px canvas.
				sprite.offset.y = -21.0
			elif stage >= 0:
				sprite.scale *= HOUSE_SCALE
				# All house stages have a baseline at row 30 on a 32 px canvas.
				sprite.offset.y = -14.0
	if _sites.size() != sites.size():
		for tile in _sites.keys():
			if not sites.has(tile):
				var removed := _sites[tile]
				_sites.erase(tile)
				remove_child(removed)
				removed.queue_free()
