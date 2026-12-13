extends Node2D

const HealthBar = preload("res://world/entities/rendering/health_bar.gd")
const SpriteSheets = preload("res://world/entities/rendering/animal_sprite_sheets.gd")
const AnimalSprites = preload("res://world/entities/rendering/animal_sprites.gd")
const ViewData = preload("res://world/entities/rendering/animal_view_data.gd")

var _sprites := AnimalSprites.new()
var _art: Dictionary[int, SpriteSheets.AnimationSet] = {}


func sync(batch: Dictionary, tile_size: float, animation_speed := 1.0) -> void:
	var health: PackedFloat32Array = batch.health
	var ids: PackedInt64Array = batch.ids
	var profile_ids: PackedInt64Array = batch.profile_ids
	var positions: PackedVector2Array = batch.positions
	var flags: PackedByteArray = batch.flags
	var actions: PackedByteArray = batch.actions
	var hunt_stages: PackedByteArray = batch.hunt_stages
	var target_x: PackedFloat32Array = batch.target_x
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
		var tile := positions[index]
		var sprite_position := (tile + SpriteSheets.GROUND_ANCHOR) * tile_size
		var sprite := _sprites.show_sprite(self, ids[index], sprite_position, art.species_name, true) as AnimatedSprite2D
		if sprite.speed_scale != animation_speed:
			sprite.speed_scale = animation_speed
		var previous := sprite.position
		if sprite_position != previous:
			if not is_equal_approx(sprite_position.x, previous.x):
				sprite.flip_h = sprite_position.x < previous.x
			sprite.position = sprite_position
		var hunt_stage := hunt_stages[index]
		if hunt_stage == ViewData.HuntStage.ATTACK:
			var prey_x := target_x[index]
			if not is_nan(prey_x) and not is_equal_approx(tile.x, prey_x):
				sprite.flip_h = prey_x < tile.x

		var clip := _clip_for(actions[index], flags[index], hunt_stage, profiles, profile_id)
		if sprite.sprite_frames != art.frames:
			var keep_frame := sprite.animation == clip and sprite.is_playing()
			var frame := sprite.frame
			var progress := sprite.frame_progress
			sprite.sprite_frames = art.frames
			sprite.scale = Vector2.ONE * (art.scale_in_tiles * tile_size)
			sprite.play(clip)
			if keep_frame:
				sprite.set_frame_and_progress(frame, progress)
		elif sprite.animation != clip:
			sprite.play(clip)
		var offset := Vector2(0, art.foot_offsets[clip])
		if sprite.offset != offset:
			sprite.offset = offset
		HealthBar.sync(sprite, health[index], tile_size)
	_sprites.remove_missing(self, ids, count)


func _clip_for(action: int, flags: int, hunt_stage: int, profiles: Dictionary, profile_id: int) -> StringName:
	match action:
		ViewData.GroundAction.ROAM:
			return &"move"
		ViewData.GroundAction.GRAZE:
			if not (flags & ViewData.FEEDING_OR_PERCHED):
				return &"move"
			var profile: Dictionary = profiles[profile_id]
			return &"feed" if profile.forage_sheet == "feed" and profile.has("feed_fps") else &"graze"
		ViewData.GroundAction.REST:
			return &"rest"
		ViewData.GroundAction.PRODUCE:
			return &"produce"
		ViewData.GroundAction.FLEE:
			return &"flee"
		ViewData.GroundAction.HUNT:
			var profile: Dictionary = profiles[profile_id]
			match hunt_stage:
				ViewData.HuntStage.STALK: return profile.stalk_clip
				ViewData.HuntStage.ATTACK: return profile.strike_clip
				ViewData.HuntStage.FEED: return &"feed"
				_: return profile.pursuit_clip
		_:
			return &"idle"


func _build_art(profile: Dictionary, young: bool) -> SpriteSheets.AnimationSet:
	var art := SpriteSheets.AnimationSet.new(profile, young)
	var idle_height := art.add_clip(&"idle", "idle", 6)
	art.add_clip(&"move", profile.move_sheet, 10)
	if profile.has("feed_fps"):
		art.add_clip(&"feed", "feed", profile.feed_fps)
		if profile.stalk_clip != "move":
			art.add_clip(profile.stalk_clip, profile.stalk_clip, 8)
		if profile.pursuit_clip != "flee":
			art.add_clip(profile.pursuit_clip, profile.pursuit_clip, 16)
		var strike_clip: StringName = profile.strike_clip
		art.add_clip(strike_clip, strike_clip, SpriteSheets.SHEET_SIDE ** 2 / profile.attack_seconds)
		art.frames.set_animation_loop_mode(strike_clip, SpriteFrames.LOOP_NONE)
	if profile.eats_forage and not (profile.has("feed_fps") and profile.forage_sheet == "feed"):
		art.add_clip(&"graze", profile.forage_sheet, 6)
	art.add_clip(&"rest", "rest", 6)
	if not young and profile.folder in ["cow", "chicken"]:
		art.add_clip(&"produce", "produce", 8)
		art.frames.set_animation_loop_mode(&"produce", SpriteFrames.LOOP_NONE)
	art.add_clip(&"flee", "flee", 16)
	var height: float = profile.young_height if young else profile.adult_height
	art.scale_in_tiles = SpriteSheets.DETAIL_SCALE * height / idle_height
	return art
