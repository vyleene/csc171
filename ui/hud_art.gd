extends RefCounted

const SpriteSheets = preload("res://world/entities/rendering/animal_sprite_sheets.gd")
const ICONS := preload("res://assets/ui/hud/icons.svg")
enum Icon { CLOCK, PEOPLE, SPROUT, BOOK, PAUSE, PLAY, FAST, FASTEST, HEART, STAR, HAMMER, SCROLL, SUN, MOON, PINE, PAW }


static func icon(index: int) -> AtlasTexture:
	var icon := AtlasTexture.new()
	icon.atlas = ICONS
	var cell := ICONS.get_width() / 4
	icon.region = Rect2i(index % 4 * cell, index / 4 * cell, cell, cell)
	icon.filter_clip = true
	return icon


static func portrait(path: String) -> Texture2D:
	var sheet := load(path) as Texture2D
	var cell := Rect2i(Vector2i.ZERO, Vector2i(sheet.get_size()) / SpriteSheets.SHEET_SIDE)
	var occupied := sheet.get_image().get_region(cell).get_used_rect()
	var portrait := AtlasTexture.new()
	portrait.atlas = sheet
	portrait.region = occupied if occupied.has_area() else cell
	portrait.filter_clip = true
	return portrait
