extends RefCounted

# Identity
const REGION_NAME := "snow"
const DISPLAY_NAME := "Snow / Tundra"

# Terrain
const WATER := false
const EDGE_RANK := 6
const TRANSITION_INLAND_SOURCE := false
const LAYERED_GROUND := true
const TEXTURE: Texture2D = preload("res://assets/terrain/tundra/ground/terrain_biome_snow.svg")
const TINT := Color.WHITE
const EDGE: Texture2D = preload("res://assets/terrain/tundra/edges/terrain_edges_snow_4x4.svg")
const LOW_GROUND: Texture2D = preload("res://assets/terrain/tundra/ground/terrain_biome_snow_low.svg")
const LOW_EDGE: Texture2D = preload("res://assets/terrain/tundra/edges/terrain_edges_snow_low_4x4.svg")
const HIGH_GROUND: Texture2D = preload("res://assets/terrain/tundra/ground/terrain_biome_snow_high.svg")
const HIGH_EDGE: Texture2D = preload("res://assets/terrain/tundra/edges/terrain_edges_snow_high_4x4.svg")
const LOW_TERRACE: Texture2D = preload("res://assets/terrain/tundra/terrace/terrain_terrace_snow_low_4x4.svg")
const QUIET_FRAMES := [8, 4, 0, 1, 9, 5]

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
const GRASS_DENSITY_MIN := 0.12
const GRASS_DENSITY_MAX := 0.60
const GROUND_DECOR_CHANCE := 0.28
const GRASS_SCALE := 1.50
const AUTUMN_PATCH_THRESHOLD := 0.0
const ROCK_CHANCE_MULTIPLIER := 2.0
const MIN_ROCK_EXPOSURE := 0.0
const FALLEN_WOOD_CHANCE := 4
const FORAGE_REGROWTH_SECONDS := INF

# Prop palettes: [sheet, min height (tiles), max height (tiles), weight, scale].
const CANOPY := [
	[preload("res://assets/vegetation/trees/pine/veg_trees_pine_snow_4x4.svg"), 1.18, 1.69, 100, 1.0],
]
const AUTUMN_CANOPY := []
const UNDERSTORY := [
	[preload("res://assets/vegetation/bushes/veg_bushes_snow_4x4.svg"), 0.34, 0.50, 100, 1.0],
]
const AUTUMN_UNDERSTORY := []
const GROUND_DECOR := [
	[preload("res://assets/vegetation/ground/tundra/veg_groundcover_tundra_tussock_4x4.svg"), 0.27, 0.40, 100, 1.50],
]
const GRASS := [
	[preload("res://assets/vegetation/grass/tundra/veg_grass_tundra_sway_4x4.svg"), 0.19, 0.29, 50, 1.0],
	[preload("res://assets/vegetation/grass/tundra/veg_grass_tundra_tall_4x4.svg"), 0.19, 0.29, 50, 1.25],
]
const FORAGE := []
