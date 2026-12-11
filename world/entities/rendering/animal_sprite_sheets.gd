extends RefCounted

const GROUND_ANCHOR := Vector2(0.5, 0.625)
# Match the tree anchor so bird sprites sort by perch rather than altitude.
const PERCH_ANCHOR := Vector2(0.55, 0.72)
const SHEET_SIDE := 4
const DETAIL_SCALE := 0.75


class AnimationSet:
	var frames := SpriteFrames.new()
	var foot_offsets: Dictionary[StringName, float] = {}
	var scale_in_tiles: float
	var species_name: String
	var perch_height: float
	var _path_prefix: String

	func _init(profile: Dictionary, young: bool) -> void:
		species_name = profile.species_name
		perch_height = profile.perch_height
		var folder: String = profile.folder
		var default_prefix := "animal_" + folder.replace("/", "_")
		var prefix: String = profile.adult_prefix
		if prefix.is_empty():
			prefix = default_prefix
		if young:
			var young_folder: String = profile.young_folder
			var young_prefix: String = profile.young_prefix
			var base_prefix := prefix if profile.flies else default_prefix
			folder += "/" + young_folder
			prefix = young_prefix if not young_prefix.is_empty() else base_prefix + "_" + young_folder
		_path_prefix = "res://assets/animals/%s/%s" % [folder, prefix]
		frames.remove_animation(&"default")

	func add_clip(clip: StringName, sheet_name: String, fps: float) -> int:
		var sheet := load("%s_%s_4x4.svg" % [_path_prefix, sheet_name]) as Texture2D
		var image := sheet.get_image()
		var size := image.get_size() / SHEET_SIDE
		var bounds := Rect2i()
		frames.add_animation(clip)
		frames.set_animation_speed(clip, fps)
		for y in range(SHEET_SIDE):
			for x in range(SHEET_SIDE):
				var region := Rect2i(Vector2i(x, y) * size, size)
				var atlas := AtlasTexture.new()
				atlas.atlas = sheet
				atlas.region = region
				atlas.filter_clip = true
				frames.add_frame(clip, atlas)
				var used := image.get_region(region).get_used_rect()
				if used.has_area():
					bounds = bounds.merge(used) if bounds.has_area() else used
		foot_offsets[clip] = size.y * 0.5 - bounds.end.y if bounds.has_area() else 0.0
		return bounds.size.y if bounds.has_area() else size.y
