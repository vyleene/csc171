extends RefCounted

# Identity
const REGION_NAME := "plains"
const DISPLAY_NAME := "Plains"

# Terrain
const WATER := false
const EDGE_RANK := 4
const TRANSITION_INLAND_SOURCE := false
const LAYERED_GROUND := true
const TEXTURE: Texture2D = preload("res://assets/terrain/plains/ground/terrain_biome_plains.svg")
const TINT := Color.WHITE
const EDGE: Texture2D = preload("res://assets/terrain/plains/edges/terrain_edges_plains_4x4.svg")
const LOW_GROUND: Texture2D = preload("res://assets/terrain/plains/ground/terrain_biome_plains_low.svg")
const LOW_EDGE: Texture2D = preload("res://assets/terrain/plains/edges/terrain_edges_plains_low_4x4.svg")
const HIGH_GROUND: Texture2D = preload("res://assets/terrain/plains/ground/terrain_biome_plains_high.svg")
const HIGH_EDGE: Texture2D = preload("res://assets/terrain/plains/edges/terrain_edges_plains_high_4x4.svg")
const LOW_TERRACE: Texture2D = preload("res://assets/terrain/plains/terrace/terrain_terrace_plains_low_4x4.svg")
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
const DESERT_PLANT_SHARE := 0.0
const BUSH_DENSITY_MIN := 0.024
const BUSH_DENSITY_MAX := 0.060
const GRASS_DENSITY_MIN := 0.22
const GRASS_DENSITY_MAX := 0.88
const GROUND_DECOR_CHANCE := 0.52
const GRASS_SCALE := 2.00
const AUTUMN_PATCH_THRESHOLD := 0.19
const ROCK_CHANCE_MULTIPLIER := 2.0
const MIN_ROCK_EXPOSURE := 0.0
const FALLEN_WOOD_CHANCE := 6
const FORAGE_REGROWTH_SECONDS := 55.0

# Prop palettes: [sheet, min height (tiles), max height (tiles), weight, scale].
const CANOPY := [
	[preload("res://assets/vegetation/trees/oak/veg_trees_oak_4x4.svg"), 1.08, 1.46, 42, 1.0],
	[preload("res://assets/vegetation/trees/oak/veg_trees_oak_ancient_4x4.svg"), 1.78, 1.85, 5, 1.0],
	[preload("res://assets/vegetation/trees/oak/veg_trees_oak_apple_4x4.svg"), 0.94, 1.22, 14, 1.0],
	[preload("res://assets/vegetation/trees/pine/veg_trees_pine_4x4.svg"), 1.27, 1.60, 28, 1.0],
	[preload("res://assets/vegetation/trees/pine/veg_trees_pine_tall_4x4.svg"), 1.66, 1.80, 11, 1.0],
]
const AUTUMN_CANOPY := [
	[preload("res://assets/vegetation/trees/birch/veg_trees_autumn_4x4.svg"), 1.00, 1.34, 42, 1.0],
	[preload("res://assets/vegetation/trees/birch/veg_trees_autumn_crimson_4x4.svg"), 1.29, 1.60, 25, 1.0],
	[preload("res://assets/vegetation/trees/birch/veg_trees_autumn_golden_4x4.svg"), 0.91, 1.19, 23, 1.0],
	[preload("res://assets/vegetation/trees/birch/veg_trees_autumn_twin_4x4.svg"), 1.43, 1.79, 10, 1.0],
]
const UNDERSTORY := [
	[preload("res://assets/vegetation/bushes/veg_bushes_normal_4x4.svg"), 0.38, 0.56, 61, 1.0],
	[preload("res://assets/vegetation/bushes/veg_bushes_fruit_red_4x4.svg"), 0.43, 0.61, 23, 1.0],
	[preload("res://assets/vegetation/bushes/veg_bushes_fruit_blue_4x4.svg"), 0.37, 0.50, 16, 1.0],
]
const AUTUMN_UNDERSTORY := [
	[preload("res://assets/vegetation/bushes/veg_bushes_autumn_4x4.svg"), 0.37, 0.54, 100, 1.0],
]
const GROUND_DECOR := [
	[preload("res://assets/vegetation/ground/plains/veg_grass_plains_meadow_4x4.svg"), 0.29, 0.42, 67, 1.50],
	[preload("res://assets/vegetation/ground/plains/veg_undergrowth_woodland_fern_4x4.svg"), 0.35, 0.50, 18, 1.50],
	[preload("res://assets/vegetation/ground/plains/veg_flowers_plains_wildflower_4x4.svg"), 0.16, 0.22, 15, 1.50],
]
const GRASS := [
	[preload("res://assets/vegetation/grass/plains/veg_grass_plains_sway_4x4.svg"), 0.24, 0.34, 50, 1.0],
	[preload("res://assets/vegetation/grass/plains/veg_grass_plains_tall_4x4.svg"), 0.24, 0.34, 50, 1.25],
]
const FORAGE := []
