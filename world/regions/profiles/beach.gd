extends RefCounted

# Identity
const REGION_NAME := "beach"
const DISPLAY_NAME := "Beach"

# Terrain
const WATER := false
const EDGE_RANK := 3
const TRANSITION_INLAND_SOURCE := false
const LAYERED_GROUND := false
const TEXTURE: Texture2D = preload("res://assets/terrain/beach/ground/terrain_biome_beach.svg")
const TINT := Color.WHITE
const EDGE: Texture2D = preload("res://assets/terrain/beach/edges/terrain_edges_beach_4x4.svg")
const LOW_GROUND: Texture2D = null
const LOW_EDGE: Texture2D = null
const HIGH_GROUND: Texture2D = null
const HIGH_EDGE: Texture2D = null
const LOW_TERRACE: Texture2D = null
const QUIET_FRAMES := [4, 8, 0, 12, 1, 3]

# Water ripples
const RIPPLE_SHEET: Texture2D = null
const RIPPLE_ORDER := 99
const RIPPLE_CHANCE := 0.0
const RIPPLE_FRAME_SECONDS := 0.15

# Prop placement
const VEGETATION_PLAN := &"beach"
const TREE_SHARE := 0.0
const PALM_SHARE := 0.025
const DESERT_PLANT_SHARE := 0.0
const BUSH_DENSITY_MIN := 0.0
const BUSH_DENSITY_MAX := 0.0
const GRASS_DENSITY_MIN := 0.0
const GRASS_DENSITY_MAX := 0.0
const GROUND_DECOR_CHANCE := 0.0
const GRASS_SCALE := 1.0
const AUTUMN_PATCH_THRESHOLD := 0.0
const ROCK_CHANCE_MULTIPLIER := 1.0
const MIN_ROCK_EXPOSURE := 0.0
const FALLEN_WOOD_CHANCE := 2
const FORAGE_REGROWTH_SECONDS := INF

# Prop palettes: [sheet, min height (tiles), max height (tiles), weight, scale].
const CANOPY := [
	[preload("res://assets/vegetation/trees/palm/veg_trees_palm_4x4.svg"), 1.24, 1.67, 100, 1.0],
]
const AUTUMN_CANOPY := []
const UNDERSTORY := []
const AUTUMN_UNDERSTORY := []
const GROUND_DECOR := []
const GRASS := []
const FORAGE := []
