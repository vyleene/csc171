extends Node2D

const WorldAnimals = preload("res://world/entities/WorldAnimals.cs")
const GroundAnimalRenderer = preload("res://world/entities/rendering/ground_animal_renderer.gd")
const FlyingAnimalRenderer = preload("res://world/entities/rendering/flying_animal_renderer.gd")
const EggRenderer = preload("res://world/entities/rendering/egg_renderer.gd")

@onready var _ground: GroundAnimalRenderer = $GroundAnimals
@onready var _flying: FlyingAnimalRenderer = $FlyingAnimals
@onready var _eggs: EggRenderer = $Eggs


func sync(world: WorldAnimals, tile_size: float, animation_speed := 1.0) -> void:
	_ground.sync(world.GetGroundRenderState(), tile_size, animation_speed)
	_flying.sync(world.GetFlyingRenderState(), tile_size, animation_speed)
	_eggs.sync(world.GetEggRenderState(), tile_size)
