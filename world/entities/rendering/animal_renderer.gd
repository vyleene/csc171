extends Node2D

const GroundAnimalRenderer = preload("res://world/entities/rendering/ground_animal_renderer.gd")
const FlyingAnimalRenderer = preload("res://world/entities/rendering/flying_animal_renderer.gd")
const EggRenderer = preload("res://world/entities/rendering/egg_renderer.gd")

@onready var _ground: GroundAnimalRenderer = $GroundAnimals
@onready var _flying: FlyingAnimalRenderer = $FlyingAnimals
@onready var _eggs: EggRenderer = $Eggs


func sync(ground: Dictionary, flying: Dictionary, eggs: Dictionary, tile_size: float, animation_speed := 1.0) -> void:
	_ground.sync(ground, tile_size, animation_speed)
	_flying.sync(flying, tile_size, animation_speed)
	_eggs.sync(eggs, tile_size)
