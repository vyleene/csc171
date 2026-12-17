extends SceneTree

const Checks = preload("res://tests/TreeCycleChecks.cs")
const Catalog = preload("res://world/regions/region_catalog.gd")


func _initialize() -> void:
	var catalog := Catalog.new()
	var passed := Checks.new().Check(catalog.profiles, catalog.props.configuration())
	if not passed:
		push_error("Tree cycle check failed.")
	quit(0 if passed else 1)
