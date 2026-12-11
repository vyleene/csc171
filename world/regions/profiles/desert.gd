extends RefCounted

# Identity
const REGION_NAME := "desert"
const DISPLAY_NAME := "Desert"

# Terrain
const WATER := false
const EDGE_RANK := 7
const TRANSITION_INLAND_SOURCE := false
const LAYERED_GROUND := true
const TEXTURE: Texture2D = preload("res://assets/terrain/desert/terrain_biome_desert.svg")
const TINT := Color(0.94, 0.85, 0.75)
const EDGE: Texture2D = preload("res://assets/terrain/desert/terrain_edges_desert_4x4.svg")
const LOW_GROUND: Texture2D = preload("res://assets/terrain/desert/terrain_biome_desert_low.svg")
const LOW_EDGE: Texture2D = preload("res://assets/terrain/desert/terrain_edges_desert_low_4x4.svg")
const HIGH_GROUND: Texture2D = preload("res://assets/terrain/desert/terrain_biome_desert_high.svg")
const HIGH_EDGE: Texture2D = preload("res://assets/terrain/desert/terrain_edges_desert_high_4x4.svg")
const LOW_TERRACE: Texture2D = preload("res://assets/terrain/desert/terrain_terrace_desert_low_4x4.svg")
const QUIET_FRAMES := [4, 8, 0, 12, 1, 3]

# Water ripples
const RIPPLE_SHEET: Texture2D = null
const RIPPLE_ORDER := 99
const RIPPLE_CHANCE := 0.0
const RIPPLE_FRAME_SECONDS := 0.15

# Prop placement
const VEGETATION_PLAN := &"desert"
const TREE_SHARE := 0.0
const PALM_SHARE := 0.0
const DESERT_PLANT_SHARE := 0.025
const BUSH_DENSITY_MIN := 0.0
const BUSH_DENSITY_MAX := 0.0
const GRASS_DENSITY_MIN := 0.0
const GRASS_DENSITY_MAX := 0.0
const GROUND_DECOR_CHANCE := 0.22
const GRASS_SCALE := 1.0
const AUTUMN_PATCH_THRESHOLD := 0.0
const ROCK_CHANCE_MULTIPLIER := 1.0
const MIN_ROCK_EXPOSURE := 0.0
const FALLEN_WOOD_CHANCE := 0
const FORAGE_REGROWTH_SECONDS := INF

# Prop palettes: [sheet, min height (tiles), max height (tiles), weight, scale].
const CANOPY := []
const AUTUMN_CANOPY := []
const UNDERSTORY := [
	[preload("res://assets/vegetation/desert/veg_desert_cactus_saguaro_4x4.svg"), 0.79, 1.17, 20, 1.0],
	[preload("res://assets/vegetation/desert/veg_desert_cactus_cluster_4x4.svg"), 0.42, 0.60, 38, 1.0],
	[preload("res://assets/vegetation/desert/veg_desert_agave_4x4.svg"), 0.33, 0.47, 34, 1.0],
	[preload("res://assets/vegetation/desert/veg_desert_scrub_4x4.svg"), 0.26, 0.38, 6, 1.0],
	[preload("res://assets/vegetation/bushes/veg_bushes_desert_4x4.svg"), 0.34, 0.50, 2, 1.0],
]
const AUTUMN_UNDERSTORY := []
const GROUND_DECOR := [
	[preload("res://assets/vegetation/ground/desert/veg_groundcover_desert_dry_stems_4x4.svg"), 0.27, 0.38, 100, 1.50],
]
const GRASS := []
const FORAGE := []
