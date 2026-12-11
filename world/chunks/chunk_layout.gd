extends RefCounted

# Keep in sync with TerrainGrid.ChunkSize.
const SIDE := 16


static func cell_at(index: int) -> Vector2i:
	@warning_ignore("integer_division")
	return Vector2i(index % SIDE, index / SIDE)
