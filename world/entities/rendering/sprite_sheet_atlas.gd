extends RefCounted


static func add_sheet(frames: SpriteFrames, clip: StringName, sheet: Texture2D, fps: float, side: int) -> Rect2i:
	var image := sheet.get_image()
	@warning_ignore("integer_division")
	var size := image.get_size() / side
	var bounds := Rect2i()
	frames.add_animation(clip)
	frames.set_animation_speed(clip, fps)
	for y in range(side):
		for x in range(side):
			var region := Rect2i(Vector2i(x, y) * size, size)
			var atlas := AtlasTexture.new()
			atlas.atlas = sheet
			atlas.region = region
			atlas.filter_clip = true
			frames.add_frame(clip, atlas)
			var used := image.get_region(region).get_used_rect()
			if used.has_area():
				bounds = bounds.merge(used) if bounds.has_area() else used
	return bounds
