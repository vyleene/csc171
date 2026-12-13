extends Node2D

const SpriteSheets = preload("res://world/entities/rendering/animal_sprite_sheets.gd")
const AnimalSprites = preload("res://world/entities/rendering/animal_sprites.gd")
const EGG_SHEET := preload("res://assets/animals/animal_eggs_4x4.svg")

var _sprites := AnimalSprites.new()
var _frames: Dictionary[int, EggFrame] = {}


class EggFrame:
	var texture: AtlasTexture
	var foot_offset: float
	var height: int


func sync(batch: Dictionary, tile_size: float) -> void:
	var ids: PackedInt64Array = batch.ids
	var profile_ids: PackedInt64Array = batch.profile_ids
	var positions: PackedVector2Array = batch.positions
	var profiles: Dictionary = batch.profiles
	var count: int = batch.count
	for index in count:
		var profile: Dictionary = profiles[profile_ids[index]]
		var anchor := SpriteSheets.PERCH_ANCHOR if profile.flies else SpriteSheets.GROUND_ANCHOR
		var sprite_position := (positions[index] + anchor) * tile_size
		var sprite := _sprites.show_sprite(self, ids[index], sprite_position, profile.species_name, false) as Sprite2D
		if sprite.texture != null:
			continue
		var frame := _frame_for(profile.egg_frame)
		var sprite_scale: float = tile_size * profile.egg_height * SpriteSheets.DETAIL_SCALE / frame.height
		sprite.texture = frame.texture
		sprite.scale = Vector2.ONE * sprite_scale
		sprite.offset = Vector2(0, frame.foot_offset - profile.perch_height * tile_size / sprite_scale)
	_sprites.remove_missing(self, ids, count)


func _frame_for(index: int) -> EggFrame:
	if _frames.has(index):
		return _frames[index]

	var image := EGG_SHEET.get_image()
	var side := SpriteSheets.SHEET_SIDE
	@warning_ignore("integer_division")
	var size := image.get_size() / side
	@warning_ignore("integer_division")
	var region := Rect2i(Vector2i(index % side, index / side) * size, size)
	var bounds := image.get_region(region).get_used_rect()
	var frame := EggFrame.new()
	frame.texture = AtlasTexture.new()
	frame.texture.atlas = EGG_SHEET
	frame.texture.region = region
	frame.texture.filter_clip = true
	frame.foot_offset = size.y * 0.5 - bounds.end.y if bounds.has_area() else 0.0
	frame.height = bounds.size.y if bounds.has_area() else size.y
	_frames[index] = frame
	return frame
