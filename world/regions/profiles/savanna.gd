extends RefCounted

# Identity
const REGION_NAME := "savanna"
const DISPLAY_NAME := "Savanna"

# Terrain
const WATER := false
const EDGE_RANK := 5
const TRANSITION_INLAND_SOURCE := true
const LAYERED_GROUND := true
const TEXTURE: Texture2D = preload("res://assets/terrain/savanna/ground/terrain_biome_savanna.svg")
const TINT := Color.WHITE
const EDGE: Texture2D = preload("res://assets/terrain/savanna/edges/terrain_edges_savanna_4x4.svg")
const LOW_GROUND: Texture2D = preload("res://assets/terrain/savanna/ground/terrain_biome_savanna_low.svg")
const LOW_EDGE: Texture2D = preload("res://assets/terrain/savanna/edges/terrain_edges_savanna_low_4x4.svg")
const HIGH_GROUND: Texture2D = preload("res://assets/terrain/savanna/ground/terrain_biome_savanna_high.svg")
const HIGH_EDGE: Texture2D = preload("res://assets/terrain/savanna/edges/terrain_edges_savanna_high_4x4.svg")
const LOW_TERRACE: Texture2D = preload("res://assets/terrain/savanna/terrace/terrain_terrace_savanna_low_4x4.svg")
const QUIET_FRAMES := [0, 4, 7, 3, 11, 9]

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
const GRASS_DENSITY_MIN := 0.19
const GRASS_DENSITY_MAX := 0.80
const GROUND_DECOR_CHANCE := 0.62
const GRASS_SCALE := 1.50
const AUTUMN_PATCH_THRESHOLD := 0.0
const ROCK_CHANCE_MULTIPLIER := 2.0
const MIN_ROCK_EXPOSURE := 0.0
const FALLEN_WOOD_CHANCE := 5
const FORAGE_REGROWTH_SECONDS := 55.0

# Prop palettes: [sheet, min height (tiles), max height (tiles), weight, scale].
const CANOPY := [
	[preload("res://assets/vegetation/trees/savannah/veg_trees_savanna_acacia_4x4.svg"), 1.04, 1.36, 61, 1.0],
	[preload("res://assets/vegetation/trees/savannah/veg_trees_savanna_baobab_4x4.svg"), 1.55, 1.75, 12, 1.0],
	[preload("res://assets/vegetation/trees/savannah/veg_trees_savanna_thorn_4x4.svg"), 0.73, 1.02, 27, 1.0],
]
const AUTUMN_CANOPY := []
const UNDERSTORY := [
	[preload("res://assets/vegetation/bushes/veg_bushes_savanna_4x4.svg"), 0.33, 0.49, 100, 1.0],
]
const AUTUMN_UNDERSTORY := []
const GROUND_DECOR := [
	[preload("res://assets/vegetation/ground/savannah/veg_grass_savanna_bunchgrass_4x4.svg"), 0.35, 0.52, 100, 1.50],
]
const GRASS := [
	[preload("res://assets/vegetation/grass/savannah/veg_grass_savanna_sway_4x4.svg"), 0.25, 0.37, 50, 1.0],
	[preload("res://assets/vegetation/grass/savannah/veg_grass_savanna_tall_4x4.svg"), 0.25, 0.37, 50, 1.25],
]
const FORAGE := []
