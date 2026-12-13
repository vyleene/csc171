extends Node2D

const HealthBar = preload("res://world/entities/rendering/health_bar.gd")
const SpriteSheets = preload("res://world/entities/rendering/animal_sprite_sheets.gd")
const AnimalSprites = preload("res://world/entities/rendering/animal_sprites.gd")
const ViewData = preload("res://world/entities/rendering/animal_view_data.gd")
const CLIPS: Array[StringName] = [&"idle", &"feed", &"rest", &"takeoff", &"fly", &"land"]

var _sprites := AnimalSprites.new()
var _art: Dictionary[int, SpriteSheets.AnimationSet] = {}


func sync(batch: Dictionary, tile_size: float, animation_speed := 1.0) -> void:
	var health: PackedFloat32Array = batch.health
	var ids: PackedInt64Array = batch.ids
	var profile_ids: PackedInt64Array = batch.profile_ids
	var positions: PackedVector2Array = batch.positions
	var flags: PackedByteArray = batch.flags
	var poses: PackedByteArray = batch.poses
	var altitudes: PackedFloat32Array = batch.altitudes
	var pose_times: PackedFloat64Array = batch.pose_times
	var profiles: Dictionary = batch.profiles
	var count: int = batch.count
	for index in count:
		var profile_id := profile_ids[index]
		var young := (flags[index] & ViewData.YOUNG) != 0
		var key := profile_id * 2 + int(young)
		var art := _art.get(key) as SpriteSheets.AnimationSet
		if art == null:
			art = _build_art(profiles[profile_id], young)
			_art[key] = art

		var sprite_position := (positions[index] + SpriteSheets.PERCH_ANCHOR) * tile_size
		var sprite := _sprites.show_sprite(self, ids[index], sprite_position, art.species_name, true) as AnimatedSprite2D
		if sprite.speed_scale != animation_speed:
			sprite.speed_scale = animation_speed
		var previous := sprite.position
		if sprite_position != previous:
			if not is_equal_approx(sprite_position.x, previous.x):
				sprite.flip_h = sprite_position.x < previous.x
			sprite.position = sprite_position
		var perched := (flags[index] & ViewData.FEEDING_OR_PERCHED) != 0
		var layer := 0 if perched else 1
		if sprite.z_index != layer:
			sprite.z_index = layer

		var pose := poses[index]
		var clip := CLIPS[pose]
		if sprite.sprite_frames != art.frames:
			sprite.sprite_frames = art.frames
			sprite.scale = Vector2.ONE * (art.scale_in_tiles * tile_size)
		var height := art.perch_height + altitudes[index]
		var offset := Vector2(0, art.foot_offsets[clip] - height * tile_size / sprite.scale.y)
		if sprite.offset != offset:
			sprite.offset = offset
		HealthBar.sync(sprite, health[index], tile_size)
		if perched:
			if sprite.animation != clip or not sprite.is_playing():
				sprite.play(clip)
			continue

		if sprite.is_playing():
			sprite.pause()
		if sprite.animation != clip:
			sprite.animation = clip
		var frame_count := art.frames.get_frame_count(clip)
		var frame: int
		if pose == ViewData.FlightPose.FLY:
			frame = int(pose_times[index] * art.frames.get_animation_speed(clip)) % frame_count
		else:
			frame = clampi(int(pose_times[index] * frame_count), 0, frame_count - 1)
		if sprite.frame != frame or sprite.frame_progress != 0.0:
			sprite.set_frame_and_progress(frame, 0.0)
	_sprites.remove_missing(self, ids, count)


func _build_art(profile: Dictionary, young: bool) -> SpriteSheets.AnimationSet:
	var art := SpriteSheets.AnimationSet.new(profile, young)
	var idle_height := 1
	for clip in CLIPS:
		var transition := clip == &"takeoff" or clip == &"land"
		var clip_height := art.add_clip(clip, clip, 12 if transition or clip == &"fly" else 6)
		if clip == &"idle":
			idle_height = clip_height
		if transition:
			art.frames.set_animation_loop_mode(clip, SpriteFrames.LOOP_NONE)
	var height: float = profile.young_height if young else profile.adult_height
	art.scale_in_tiles = SpriteSheets.DETAIL_SCALE * height / idle_height
	return art
