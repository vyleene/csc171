extends RefCounted

const ChunkLayout = preload("res://world/chunks/chunk_layout.gd")
const PropCatalog = preload("res://world/regions/prop_catalog.gd")
const DETAIL_SIZE_MULTIPLIER := 0.75
const TREE_SIZE_MULTIPLIER := 1.75
const GRASS_OPACITY := 0.65
# Keep the packed record layout aligned with VegetationDrawPlan.cs.
enum Field { CELL, KIND, PALETTE, PROP, FRAME, HEIGHT, PROGRESS, JITTER_X, JITTER_Y, VISIBLE, STRIDE }
const ANCHORS := [
	Vector2(0.5, 0.24), Vector2(0.5, 0.61), Vector2(0.5, 0.625),
	Vector2(0.68, 0.44), Vector2(0.55, 0.72), Vector2(0.24, 0.51), Vector2(0.5, 0.66),
]

var _catalog: PropCatalog


func _init(catalog: PropCatalog) -> void:
	_catalog = catalog


func build_chunk(plan: PackedFloat32Array, tile_size: float, animate: bool) -> Node2D:
	if plan.is_empty():
		return null
	var foliage := Node2D.new()
	foliage.name = "Vegetation"
	foliage.y_sort_enabled = true
	for index in range(0, plan.size(), Field.STRIDE):
		if plan[index + Field.VISIBLE] == 0.0:
			continue
		var cell := ChunkLayout.cell_at(int(plan[index + Field.CELL]))
		var kind := int(plan[index + Field.KIND])
		var palette := int(plan[index + Field.PALETTE])
		var prop := _catalog.get_prop(kind, palette, int(plan[index + Field.PROP]))
		var sprite := _make_sprite(prop, kind, cell, tile_size, plan, index, animate)
		if kind == PropCatalog.Kind.GRASS:
			sprite.self_modulate.a = GRASS_OPACITY
		foliage.add_child(sprite)
	return foliage


func _make_sprite(prop: PropCatalog.Prop, kind: int, cell: Vector2i, tile_size: float, plan: PackedFloat32Array,
		index: int, animate: bool) -> Node2D:
	var frame := int(plan[index + Field.FRAME])
	var size := prop.textures[frame].get_size()
	var offset := Vector2(0.0, -size.y * 0.5)
	var sprite: Node2D
	if animate and prop.sway != null:
		var animated := AnimatedSprite2D.new()
		animated.sprite_frames = prop.sway
		animated.offset = offset
		animated.play(PropCatalog.SWAY_ANIMATION)
		animated.set_frame_and_progress(frame, plan[index + Field.PROGRESS])
		sprite = animated
	else:
		var still := Sprite2D.new()
		still.texture = prop.textures[frame]
		still.offset = offset
		sprite = still
	var scale_reference := prop.reference_extent if prop.reference_extent > 0.0 else size.y
	var size_multiplier := TREE_SIZE_MULTIPLIER if kind == PropCatalog.Kind.TREE else DETAIL_SIZE_MULTIPLIER
	sprite.scale = Vector2.ONE * (plan[index + Field.HEIGHT] * tile_size * size_multiplier / scale_reference)
	var jitter := Vector2(plan[index + Field.JITTER_X], plan[index + Field.JITTER_Y])
	sprite.position = (Vector2(cell) + ANCHORS[kind] + jitter) * tile_size
	return sprite
