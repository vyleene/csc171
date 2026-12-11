extends Node2D

const SpriteSheets = preload("res://world/entities/rendering/animal_sprite_sheets.gd")
const Atlas = preload("res://world/entities/rendering/sprite_sheet_atlas.gd")
const EntitySprites = preload("res://world/entities/rendering/animal_sprites.gd")

var _sprites := EntitySprites.new()
var _art: Dictionary[int, HumanArt] = {}


class HumanArt:
	var frames := SpriteFrames.new()
	var foot_offsets: Dictionary[StringName, float] = {}
	var scale_in_tiles := 1.0
	var _clips: Dictionary

	func _init(profile: Dictionary) -> void:
		frames.remove_animation(&"default")
		_clips = profile.clips
		var idle_height := add_clip(&"idle")
		if idle_height > 0:
			scale_in_tiles = SpriteSheets.DETAIL_SCALE * profile.height_in_tiles / idle_height

	func add_clip(clip: StringName) -> int:
		if frames.has_animation(clip) or not _clips.has(clip):
			return 0
		var info: Dictionary = _clips[clip]
		var sheet := load(info.path) as Texture2D
		if sheet == null:
			return 0
		var bounds := Atlas.add_sheet(frames, clip, sheet, info.fps, SpriteSheets.SHEET_SIDE)
		frames.set_animation_loop_mode(clip, SpriteFrames.LOOP_LINEAR if info.loop else SpriteFrames.LOOP_NONE)
		var height := sheet.get_height() / SpriteSheets.SHEET_SIDE
		foot_offsets[clip] = height * 0.5 - bounds.end.y if bounds.has_area() else 0.0
		return bounds.size.y if bounds.has_area() else height


func clear() -> void:
	# A new generation can reuse local IDs, but never the previous world's nodes.
	_sprites.remove_missing(self, PackedInt64Array(), 0)


func sync(batch: Dictionary, tile_size: float) -> void:
	var ids: PackedInt64Array = batch.ids
	var art_ids: PackedInt64Array = batch.art_ids
	var positions: PackedVector2Array = batch.positions
	var facing: PackedByteArray = batch.facing
	var clips: PackedStringArray = batch.clips
	var profiles: Dictionary = batch.art
	var count: int = batch.count
	for index in count:
		var art_id := art_ids[index]
		var art: HumanArt = _art.get(art_id)
		if art == null:
			art = HumanArt.new(profiles[art_id])
			_art[art_id] = art
		if not art.frames.has_animation(&"idle"):
			continue
		var position := positions[index] * tile_size
		var sprite := _sprites.show_sprite(self, ids[index], position, batch.species_name, true) as AnimatedSprite2D
		sprite.set_meta(&"human_id", ids[index])
		sprite.position = position
		sprite.flip_h = facing[index] != 0
		var clip := StringName(clips[index])
		art.add_clip(clip)
		if not art.frames.has_animation(clip):
			clip = &"idle"
		var changed_art := sprite.sprite_frames != art.frames
		if changed_art:
			sprite.sprite_frames = art.frames
			sprite.scale = Vector2.ONE * (art.scale_in_tiles * tile_size)
		if changed_art or sprite.animation != clip:
			sprite.play(clip)
			sprite.offset = Vector2(0, art.foot_offsets[clip])
	_sprites.remove_missing(self, ids, count)
