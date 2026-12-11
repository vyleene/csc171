extends RefCounted

const DISPLAY_NAME := "Mountain"
const WATER := false
const EDGE_RANK := 8
const TRANSITION_INLAND_SOURCE := false
const LAYERED_GROUND := true
const LAYERED_EDGE_ART := true
const TEXTURE: Texture2D = preload("res://assets/terrain/mountain/ground/terrain_biome_mountain.svg")
const EDGE: Texture2D = preload("res://assets/terrain/mountain/edges/terrain_edges_mountain_4x4.svg")
const LOW_GROUND: Texture2D = preload("res://assets/terrain/mountain/ground/terrain_biome_mountain_low.svg")
const LOW_EDGE: Texture2D = preload("res://assets/terrain/mountain/edges/terrain_edges_mountain_low_4x4.svg")
const HIGH_GROUND: Texture2D = preload("res://assets/terrain/mountain/ground/terrain_biome_mountain_high.svg")
const HIGH_EDGE: Texture2D = preload("res://assets/terrain/mountain/edges/terrain_edges_mountain_high_4x4.svg")
const SNOW_GROUND := [
	preload("res://assets/terrain/mountain/ground/snow/terrain_biome_mountain_snow_low.svg"),
	preload("res://assets/terrain/mountain/ground/snow/terrain_biome_mountain_snow.svg"),
	preload("res://assets/terrain/mountain/ground/snow/terrain_biome_mountain_snow_high.svg"),
]
const SNOW_EDGE := [
	preload("res://assets/terrain/mountain/edges/snow/terrain_edges_mountain_snow_low_4x4.svg"),
	preload("res://assets/terrain/mountain/edges/snow/terrain_edges_mountain_snow_4x4.svg"),
	preload("res://assets/terrain/mountain/edges/snow/terrain_edges_mountain_snow_high_4x4.svg"),
]
const LOW_TERRACE: Texture2D = null
const TINT := Color.WHITE
const QUIET_FRAMES := [0, 4, 5, 8, 9, 12]

const RIPPLE_SHEET: Texture2D = null
const RIPPLE_CHANCE := 0.0
const VEGETATION_PLAN := &""
const TREE_SHARE := 0.0
const BUSH_DENSITY_MIN := 0.0
const BUSH_DENSITY_MAX := 0.0
const GRASS_DENSITY_MIN := 0.0
const GRASS_DENSITY_MAX := 0.0
const GROUND_DECOR_CHANCE := 0.0
const GRASS_SCALE := 1.0
const ROCK_CHANCE_MULTIPLIER := 0.0
const MIN_ROCK_EXPOSURE := 0.0
const FALLEN_WOOD_CHANCE := 0
const CANOPY := []
const UNDERSTORY := []
const GROUND_DECOR := []
const GRASS := []
const FORAGE := []
