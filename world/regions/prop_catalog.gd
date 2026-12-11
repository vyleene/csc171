extends RefCounted

const Plains = preload("res://world/regions/profiles/plains.gd")
const SHEET_COLUMNS := 4
const SWAY_ANIMATION := &"sway"
const SWAY_FPS := 0.5
const AUTUMN := -1
const SHARED_PALETTE := 0
# Keep the kind IDs aligned with VegetationDrawPlan.cs.
enum Kind { GRASS, FORAGE, WOOD, DECOR, TREE, BRUSH, STONE }

# Same layout as region palettes: [sheet, min height, max height, weight, scale].
const STONES := [
	[preload("res://assets/resource/stone/res_stone_rocks_4x4.svg"), 0.18, 0.34, 68, 1.0],
	[preload("res://assets/resource/stone/res_stone_boulders_4x4.svg"), 0.43, 0.76, 26, 1.0],
	[preload("res://assets/resource/stone/res_stone_quarry_4x4.svg"), 0.78, 1.12, 6, 1.0],
]
const FALLEN_WOOD := [
	[preload("res://assets/resource/wood/res_wood_logs_4x4.svg"), 0.20, 0.32, 75, 1.0],
	[preload("res://assets/resource/wood/res_wood_trunks_4x4.svg"), 0.32, 0.50, 25, 1.0],
]

class Prop:
	var textures: Array[Texture2D] = []
	var sway: SpriteFrames
	var species: StringName
	var height_range: Vector2
	var reference_extent := 0.0
	var weight: int

var _palettes: Dictionary[Vector2i, Array] = {}


func _init(definitions: Array[Dictionary]) -> void:
	_add_palette(Kind.STONE, SHARED_PALETTE, STONES, false)
	_add_palette(Kind.WOOD, SHARED_PALETTE, FALLEN_WOOD, false)
	for region_type in range(definitions.size()):
		var settings := definitions[region_type]
		_add_palette(Kind.TREE, region_type, settings.CANOPY, true)
		_add_palette(Kind.BRUSH, region_type, settings.UNDERSTORY, true)
		_add_palette(Kind.DECOR, region_type, settings.GROUND_DECOR, false, true)
		_add_palette(Kind.GRASS, region_type, settings.GRASS, true, true, settings.GRASS_SCALE)
		_add_palette(Kind.FORAGE, region_type, settings.FORAGE, false, true)
	_add_palette(Kind.TREE, AUTUMN, Plains.AUTUMN_CANOPY, true)
	_add_palette(Kind.BRUSH, AUTUMN, Plains.AUTUMN_UNDERSTORY, true)


func configuration() -> Array[Dictionary]:
	var palettes: Array[Dictionary] = []
	for key in _palettes:
		var entries: Array = []
		for prop: Prop in _palettes[key]:
			entries.append([prop.species, prop.height_range, prop.weight, prop.textures.size(), prop.sway != null])
		palettes.append({"kind": key.x, "palette": key.y, "props": entries})
	return palettes


func get_prop(kind: int, palette: int, index: int) -> Prop:
	return _palettes[Vector2i(kind, palette)][index]


func _add_palette(kind: Kind, region_type: int, entries: Array, animated: bool,
		preserve_relative_size := false, palette_scale := 1.0) -> void:
	if not entries.is_empty():
		_palettes[Vector2i(kind, region_type)] = _load_props(entries, animated, preserve_relative_size, palette_scale)


func _load_props(entries: Array, animated: bool, preserve_relative_size: bool, palette_scale: float) -> Array[Prop]:
	var props: Array[Prop] = []
	for data in entries:
		var sheet: Texture2D = data[0]
		var prop := Prop.new()
		prop.species = StringName(sheet.resource_path.get_file().trim_suffix("_4x4.svg"))
		prop.height_range = Vector2(data[1], data[2]) * palette_scale * data[4]
		prop.weight = data[3]
		prop.textures = _slice_sheet(sheet, animated)
		if preserve_relative_size:
			# Sparse frames must not be enlarged independently to fill a patch.
			for texture in prop.textures:
				var size := texture.get_size()
				prop.reference_extent = maxf(prop.reference_extent, maxf(size.x, size.y))
		if animated:
			prop.sway = SpriteFrames.new()
			prop.sway.add_animation(SWAY_ANIMATION)
			prop.sway.set_animation_speed(SWAY_ANIMATION, SWAY_FPS)
			prop.sway.set_animation_loop(SWAY_ANIMATION, true)
			for texture in prop.textures:
				prop.sway.add_frame(SWAY_ANIMATION, texture)
		props.append(prop)
	return props


func _slice_sheet(sheet: Texture2D, animated: bool) -> Array[Texture2D]:
	var image := sheet.get_image()
	var frame_size := Vector2i(sheet.get_size() / SHEET_COLUMNS)
	var frame_bounds: Array[Rect2i] = []
	var shared_bounds := Rect2i()
	for y in range(SHEET_COLUMNS):
		for x in range(SHEET_COLUMNS):
			var origin := Vector2i(x, y) * frame_size
			var used := image.get_region(Rect2i(origin, frame_size)).get_used_rect()
			frame_bounds.append(used)
			if used.has_area():
				shared_bounds = shared_bounds.merge(used) if shared_bounds.has_area() else used
	if animated and not shared_bounds.has_area():
		shared_bounds = Rect2i(Vector2i.ZERO, frame_size)
	var textures: Array[Texture2D] = []
	for y in range(SHEET_COLUMNS):
		for x in range(SHEET_COLUMNS):
			var bounds := shared_bounds if animated else frame_bounds[y * SHEET_COLUMNS + x]
			if not bounds.has_area():
				continue
			var texture := AtlasTexture.new()
			texture.atlas = sheet
			texture.region = Rect2(Vector2i(x, y) * frame_size + bounds.position, bounds.size)
			texture.filter_clip = true
			textures.append(texture)
	return textures
