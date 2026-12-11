extends RefCounted

# Identity
const REGION_NAME := "deep_ocean"
const DISPLAY_NAME := "Deep Ocean"

# Terrain
const WATER := true
const EDGE_RANK := 0
const TRANSITION_INLAND_SOURCE := false
const LAYERED_GROUND := false
const TEXTURE: Texture2D = preload("res://assets/terrain/water/very_deep/terrain_water_very_deep_4x4.svg")
const TINT := Color.WHITE
const EDGE: Texture2D = null
const LOW_GROUND: Texture2D = null
const LOW_EDGE: Texture2D = null
const HIGH_GROUND: Texture2D = null
const HIGH_EDGE: Texture2D = null
const LOW_TERRACE: Texture2D = null
const QUIET_FRAMES := []

# Water ripples
const RIPPLE_SHEET: Texture2D = preload("res://assets/terrain/water/very_deep/terrain_water_very_deep_ripples_4x4.svg")
const RIPPLE_ORDER := 2
const RIPPLE_CHANCE := 0.34
const RIPPLE_FRAME_SECONDS := 0.15

# Prop placement
const VEGETATION_PLAN := &""
const TREE_SHARE := 0.0
const PALM_SHARE := 0.0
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
const FALLEN_WOOD_CHANCE := 0
const FORAGE_REGROWTH_SECONDS := INF

# Prop palettes: [sheet, min height (tiles), max height (tiles), weight, scale].
const CANOPY := []
const AUTUMN_CANOPY := []
const UNDERSTORY := []
const AUTUMN_UNDERSTORY := []
const GROUND_DECOR := []
const GRASS := []
const FORAGE := []
