extends RefCounted

const PropCatalog = preload("res://world/regions/prop_catalog.gd")
const DeepOcean = preload("res://world/regions/profiles/deep_ocean.gd")
# Indices match RegionType.cs and the base TileSet source IDs.
const PROFILES := [
	preload("res://world/regions/profiles/plains.gd"),
	preload("res://world/regions/profiles/savanna.gd"),
	preload("res://world/regions/profiles/tundra.gd"),
	preload("res://world/regions/profiles/desert.gd"),
	preload("res://world/regions/profiles/ocean.gd"),
	preload("res://world/regions/profiles/coast.gd"),
	preload("res://world/regions/profiles/beach.gd"),
	DeepOcean,
]

var profiles: Array[Dictionary] = []
var props: PropCatalog


func _init() -> void:
	for profile: GDScript in PROFILES:
		profiles.append(profile.get_script_constant_map())
	props = PropCatalog.new(profiles)
