extends RefCounted

# Identity
const DISPLAY_NAME := "Forest"

# Terrain
const WATER := false
const EDGE_RANK := 4
const TRANSITION_INLAND_SOURCE := false
const LAYERED_GROUND := true
const TEXTURE: Texture2D = preload("res://assets/terrain/forest/ground/terrain_biome_forest.svg")
const TINT := Color.WHITE
const EDGE: Texture2D = preload("res://assets/terrain/forest/edges/terrain_edges_forest_4x4.svg")
const LOW_GROUND: Texture2D = preload("res://assets/terrain/forest/ground/terrain_biome_forest_low.svg")
const LOW_EDGE: Texture2D = preload("res://assets/terrain/forest/edges/terrain_edges_forest_low_4x4.svg")
const HIGH_GROUND: Texture2D = preload("res://assets/terrain/forest/ground/terrain_biome_forest_high.svg")
const HIGH_EDGE: Texture2D = preload("res://assets/terrain/forest/edges/terrain_edges_forest_high_4x4.svg")
const LOW_TERRACE: Texture2D = preload("res://assets/terrain/forest/terrace/terrain_terrace_forest_low_4x4.svg")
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
const GRASS_DENSITY_MIN := 0.16
const GRASS_DENSITY_MAX := 0.98
const GROUND_DECOR_CHANCE := 0.84
const GRASS_SCALE := 2.35
const ROCK_CHANCE_MULTIPLIER := 2.0
const MIN_ROCK_EXPOSURE := 0.0
const FALLEN_WOOD_CHANCE := 6

# Prop palettes: [sheet, min height (tiles), max height (tiles), weight, scale].
const CANOPY := [
	[preload("res://assets/vegetation/trees/oak/veg_trees_oak_4x4.svg"), 1.08, 1.46, 42, 1.0,
		preload("res://assets/vegetation/trees/oak/hit/veg_trees_oak_chop_hit_4x4.svg"),
		preload("res://assets/vegetation/trees/oak/hit/veg_trees_oak_fall_4x4.svg")],
	[preload("res://assets/vegetation/trees/oak/veg_trees_oak_ancient_4x4.svg"), 1.78, 1.85, 5, 1.0,
		preload("res://assets/vegetation/trees/oak/hit/veg_trees_oak_ancient_chop_hit_4x4.svg"),
		preload("res://assets/vegetation/trees/oak/hit/veg_trees_oak_ancient_fall_4x4.svg")],
	[preload("res://assets/vegetation/trees/oak/veg_trees_oak_apple_4x4.svg"), 0.94, 1.22, 14, 1.0,
		preload("res://assets/vegetation/trees/oak/hit/veg_trees_oak_apple_chop_hit_4x4.svg"),
		preload("res://assets/vegetation/trees/oak/hit/veg_trees_oak_apple_fall_4x4.svg")],
	[preload("res://assets/vegetation/trees/pine/veg_trees_pine_4x4.svg"), 1.27, 1.60, 28, 1.0,
		preload("res://assets/vegetation/trees/pine/hit/veg_trees_pine_chop_hit_4x4.svg"),
		preload("res://assets/vegetation/trees/pine/hit/veg_trees_pine_fall_4x4.svg")],
	[preload("res://assets/vegetation/trees/pine/veg_trees_pine_tall_4x4.svg"), 1.66, 1.80, 11, 1.0,
		preload("res://assets/vegetation/trees/pine/hit/veg_trees_pine_tall_chop_hit_4x4.svg"),
		preload("res://assets/vegetation/trees/pine/hit/veg_trees_pine_tall_fall_4x4.svg")],
]
const UNDERSTORY := [
	[preload("res://assets/vegetation/bushes/veg_bushes_normal_4x4.svg"), 0.38, 0.56, 61, 1.0],
	[preload("res://assets/vegetation/bushes/veg_bushes_fruit_red_4x4.svg"), 0.43, 0.61, 23, 1.0],
	[preload("res://assets/vegetation/bushes/veg_bushes_fruit_blue_4x4.svg"), 0.37, 0.50, 16, 1.0],
]
const GROUND_DECOR := [
	[preload("res://assets/vegetation/ground/forest/veg_grass_forest_meadow_4x4.svg"), 0.33, 0.48, 55, 1.50],
	[preload("res://assets/vegetation/ground/forest/veg_undergrowth_woodland_fern_4x4.svg"), 0.42, 0.58, 28, 1.50],
	[preload("res://assets/vegetation/ground/forest/veg_flowers_forest_wildflower_4x4.svg"), 0.23, 0.33, 17, 1.50],
]
const GRASS := [
	[preload("res://assets/vegetation/grass/forest/veg_grass_forest_sway_4x4.svg"), 0.24, 0.34, 60, 1.0],
	[preload("res://assets/vegetation/grass/forest/veg_grass_forest_tall_4x4.svg"), 0.24, 0.34, 40, 1.25],
]
const FORAGE := []
