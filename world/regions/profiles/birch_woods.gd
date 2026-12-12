extends RefCounted

# Identity
const DISPLAY_NAME := "Birch Woods"

# Terrain
const WATER := false
const EDGE_RANK := 7
const TRANSITION_INLAND_SOURCE := false
const LAYERED_GROUND := true
const TEXTURE: Texture2D = preload("res://assets/terrain/birch/ground/terrain_biome_birch.svg")
const TINT := Color.WHITE
const EDGE: Texture2D = preload("res://assets/terrain/birch/edges/terrain_edges_birch_4x4.svg")
const LOW_GROUND: Texture2D = preload("res://assets/terrain/birch/ground/terrain_biome_birch_low.svg")
const LOW_EDGE: Texture2D = preload("res://assets/terrain/birch/edges/terrain_edges_birch_low_4x4.svg")
const HIGH_GROUND: Texture2D = preload("res://assets/terrain/birch/ground/terrain_biome_birch_high.svg")
const HIGH_EDGE: Texture2D = preload("res://assets/terrain/birch/edges/terrain_edges_birch_high_4x4.svg")
const LOW_TERRACE: Texture2D = preload("res://assets/terrain/birch/terrace/terrain_terrace_birch_low_4x4.svg")
const QUIET_FRAMES := [4, 0, 8, 3, 7, 5]

# Water ripples
const RIPPLE_SHEET: Texture2D = null
const RIPPLE_ORDER := 99
const RIPPLE_CHANCE := 0.0
const RIPPLE_FRAME_SECONDS := 0.15

# Prop placement
const VEGETATION_PLAN := &"woodland"
const TREE_SHARE := 0.25
const PALM_SHARE := 0.0
const BUSH_DENSITY_MIN := 0.024
const BUSH_DENSITY_MAX := 0.060
const GRASS_DENSITY_MIN := 0.14
const GRASS_DENSITY_MAX := 0.96
const GROUND_DECOR_CHANCE := 0.90
const GRASS_SCALE := 2.30
const ROCK_CHANCE_MULTIPLIER := 2.0
const MIN_ROCK_EXPOSURE := 0.0
const FALLEN_WOOD_CHANCE := 6

# Prop palettes: [sheet, min height (tiles), max height (tiles), weight, scale].
const CANOPY := [
	[preload("res://assets/vegetation/trees/birch/veg_trees_autumn_4x4.svg"), 1.00, 1.34, 42, 1.0,
		preload("res://assets/vegetation/trees/birch/hit/veg_trees_autumn_chop_hit_4x4.svg"),
		preload("res://assets/vegetation/trees/birch/hit/veg_trees_autumn_fall_4x4.svg")],
	[preload("res://assets/vegetation/trees/birch/veg_trees_autumn_crimson_4x4.svg"), 1.29, 1.60, 25, 1.0,
		preload("res://assets/vegetation/trees/birch/hit/veg_trees_autumn_crimson_chop_hit_4x4.svg"),
		preload("res://assets/vegetation/trees/birch/hit/veg_trees_autumn_crimson_fall_4x4.svg")],
	[preload("res://assets/vegetation/trees/birch/veg_trees_autumn_golden_4x4.svg"), 0.91, 1.19, 23, 1.0,
		preload("res://assets/vegetation/trees/birch/hit/veg_trees_autumn_golden_chop_hit_4x4.svg"),
		preload("res://assets/vegetation/trees/birch/hit/veg_trees_autumn_golden_fall_4x4.svg")],
	[preload("res://assets/vegetation/trees/birch/veg_trees_autumn_twin_4x4.svg"), 1.43, 1.79, 10, 1.0,
		preload("res://assets/vegetation/trees/birch/hit/veg_trees_autumn_twin_chop_hit_4x4.svg"),
		preload("res://assets/vegetation/trees/birch/hit/veg_trees_autumn_twin_fall_4x4.svg")],
]
const UNDERSTORY := [
	[preload("res://assets/vegetation/bushes/veg_bushes_autumn_4x4.svg"), 0.37, 0.54, 100, 1.0],
]
const GROUND_DECOR := [
	[preload("res://assets/vegetation/ground/birch/veg_grass_birch_meadow_4x4.svg"), 0.32, 0.48, 49, 1.50],
	[preload("res://assets/vegetation/ground/birch/veg_undergrowth_birch_fern_4x4.svg"), 0.40, 0.57, 21, 1.50],
	[preload("res://assets/vegetation/ground/birch/veg_flowers_birch_wildflower_4x4.svg"), 0.24, 0.35, 30, 1.50],
]
const GRASS := [
	[preload("res://assets/vegetation/grass/birch/veg_grass_birch_sway_4x4.svg"), 0.24, 0.34, 60, 1.0],
	[preload("res://assets/vegetation/grass/birch/veg_grass_birch_tall_4x4.svg"), 0.24, 0.34, 40, 1.25],
]
const FORAGE := []
