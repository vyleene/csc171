extends Node2D

const HealthBar = preload("res://world/entities/rendering/health_bar.gd")
const SpriteSheets = preload("res://world/entities/rendering/animal_sprite_sheets.gd")
const Atlas = preload("res://world/entities/rendering/sprite_sheet_atlas.gd")

# Packed pose layout from WorldHumans.GetRenderState().
const ART_MASK := 7
const CLIP_MASK := 31
const FLIP_MASK := 256
const ACTION_FRAME_SHIFT := 9
const SIZE_MASK := 3 << 14
const POSE_MASK := ((1 << ACTION_FRAME_SHIFT) - 1) | SIZE_MASK
const BODY_SCALE := [1.0, 1.25, 0.8]
const TRAVEL_RATE := [1.0, 1.2, 0.85]

var _sprites: Dictionary[int, HumanSprite] = {}
var _art: Dictionary[int, HumanArt] = {}
var _tile_size := 0.0
var _focused_id := -1
# Reuse the current render snapshot for map markers. Only the first count entries are live.
var positions := PackedVector2Array()
var count := 0


class HumanSprite extends AnimatedSprite2D:
	var pose := -1
	var synced_position := Vector2.INF


class HumanArt:
	var frames := SpriteFrames.new()
	var foot_offsets: Dictionary[StringName, float] = {}
	var scale_in_tiles := 1.0
	var _clips: Dictionary
	var _loaded: Dictionary[int, StringName] = {}

	func _init(profile: Dictionary) -> void:
		frames.remove_animation(&"default")
		_clips = profile.clips
		var idle_height := _add_clip(0)
		if idle_height > 0:
			scale_in_tiles = SpriteSheets.DETAIL_SCALE * profile.height_in_tiles / idle_height

	func resolve_clip(clip_id: int) -> StringName:
		if not _loaded.has(clip_id):
			_add_clip(clip_id)
		return _loaded[clip_id]

	func _add_clip(clip_id: int) -> int:
		_loaded[clip_id] = &"idle"
		if not _clips.has(clip_id):
			return 0
		var info: Dictionary = _clips[clip_id]
		var sheet := load(info.path) as Texture2D
		if sheet == null:
			return 0
		var clip := StringName(info.name)
		_loaded[clip_id] = clip
		var bounds := Atlas.add_sheet(frames, clip, sheet, info.fps, SpriteSheets.SHEET_SIDE)
		frames.set_animation_loop_mode(clip, SpriteFrames.LOOP_LINEAR if info.loop else SpriteFrames.LOOP_NONE)
		@warning_ignore("integer_division")
		var height := sheet.get_height() / SpriteSheets.SHEET_SIDE
		foot_offsets[clip] = height * 0.5 - bounds.end.y if bounds.has_area() else 0.0
		return bounds.size.y if bounds.has_area() else height


func clear() -> void:
	_focused_id = -1
	count = 0
	positions = PackedVector2Array()
	# A new generation can reuse local IDs, but never the previous world's nodes.
	for sprite in _sprites.values():
		remove_child(sprite)
		sprite.queue_free()
	_sprites.clear()


# Keep the tracked person visible when walking behind a tree canopy.
func focus_human(id: int) -> void:
	if _sprites.has(_focused_id):
		_sprites[_focused_id].z_index = 0
	_focused_id = id
	if _sprites.has(id):
		_sprites[id].z_index = 1


func sync(batch: Dictionary, tile_size: float, animation_speed := 1.0) -> void:
	var health: PackedFloat32Array = batch.health
	var ids: PackedInt32Array = batch.ids
	positions = batch.positions
	var poses: PackedInt32Array = batch.poses
	var profiles: Dictionary = batch.art
	count = batch.count
	var resized := _tile_size != tile_size
	_tile_size = tile_size
	for index in count:
		var id := ids[index]
		var pose := poses[index] & POSE_MASK
		var action_frame := ((poses[index] >> ACTION_FRAME_SHIFT) & 31) - 1
		var sprite_position := positions[index] * tile_size
		var sprite: HumanSprite = _sprites.get(id)
		if sprite == null or sprite.pose != pose or resized:
			sprite = _apply_pose(sprite, id, pose, profiles, batch.species_name, resized)
			if sprite == null:
				continue
		HealthBar.sync(sprite, health[index], tile_size)
		var speed: float = 0.0 if action_frame >= 0 else animation_speed * TRAVEL_RATE[(poses[index] >> 16) & 3]
		if sprite.speed_scale != speed:
			sprite.speed_scale = speed
		if action_frame >= 0 and sprite.frame != action_frame:
			sprite.set_frame_and_progress(action_frame, 0.0)
		if sprite.synced_position != sprite_position:
			sprite.synced_position = sprite_position
			sprite.position = sprite_position
	_remove_missing(ids)


func _apply_pose(sprite: HumanSprite, id: int, pose: int, profiles: Dictionary, species_name: String, resized: bool) -> HumanSprite:
	var art_id := pose & ART_MASK
	var art: HumanArt = _art.get(art_id)
	if art == null:
		art = HumanArt.new(profiles[art_id])
		_art[art_id] = art
	if not art.frames.has_animation(&"idle"):
		return sprite

	var changed := pose ^ sprite.pose if sprite != null else -1
	if sprite == null:
		sprite = HumanSprite.new()
		sprite.z_index = 1 if id == _focused_id else 0
		sprite.set_meta(&"human_id", id)
		sprite.set_meta(&"species_name", species_name)
		_sprites[id] = sprite
		add_child(sprite)
	if changed & ART_MASK:
		sprite.sprite_frames = art.frames
	if changed & (ART_MASK | SIZE_MASK) or resized:
		sprite.scale = Vector2.ONE * (art.scale_in_tiles * _tile_size * BODY_SCALE[(pose & SIZE_MASK) >> 14])
	if changed & FLIP_MASK:
		sprite.flip_h = (pose & FLIP_MASK) != 0
	if changed & (ART_MASK | (CLIP_MASK << 3)):
		var clip := art.resolve_clip((pose >> 3) & CLIP_MASK)
		if changed & ART_MASK or sprite.animation != clip:
			sprite.play(clip)
			sprite.offset = Vector2(0, art.foot_offsets[clip])
	sprite.pose = pose
	return sprite


func _remove_missing(ids: PackedInt32Array) -> void:
	# New IDs are added first, so equal counts also handle same-tick births and deaths.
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
		remove_child(sprite)
		sprite.queue_free()
