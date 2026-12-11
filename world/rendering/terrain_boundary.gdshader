shader_type canvas_item;

uniform sampler2D boundary_cells : filter_nearest, repeat_disable;
uniform sampler2D rounded_sheet : filter_nearest, repeat_disable;
uniform vec2 chunk_origin;
uniform float tile_size;
uniform int frame_size;
varying vec2 world_position;
// Keep in sync with draw_chunk.gd.
const int INLAND_EDGE_FLAG = 32;
const int SOUTH_ELEVATION_SHADOW = 128;

float south_edge_shadow(ivec2 offset, ivec2 pixel) {
	ivec2 next = pixel + ivec2(0, 1);
	ivec2 farther = pixel + ivec2(0, 2);
	if (next.y >= frame_size || texelFetch(rounded_sheet, offset + next, 0).a < 0.99) {
		return 0.16;
	}
	if (farther.y >= frame_size || texelFetch(rounded_sheet, offset + farther, 0).a < 0.99) {
		return 0.07;
	}
	return 0.0;
}

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
}

void fragment() {
	vec2 local = (world_position - chunk_origin) / tile_size;
	// Identify the drawn quad by its center. At a shared edge, flooring the
	// fragment's world position can select the adjacent tile's mask instead.
	vec2 tile_uv = (UV - REGION_RECT.xy) / REGION_RECT.zw;
	ivec2 tile = ivec2(floor(local - tile_uv + vec2(0.5)));
	ivec2 bounds = textureSize(boundary_cells, 0);
	if (all(greaterThanEqual(tile, ivec2(0))) && all(lessThan(tile, bounds))) {
		int encoded = int(round(texelFetch(boundary_cells, tile, 0).r * 255.0));
		int frame = encoded % INLAND_EDGE_FLAG - 1;
		if (frame >= 0) {
			ivec2 pixel = clamp(ivec2(floor((local - vec2(tile)) * float(frame_size))),
				ivec2(0), ivec2(frame_size - 1));
			ivec2 offset = ivec2(frame % 4, frame / 4) * frame_size;
			float coverage = texelFetch(rounded_sheet, offset + pixel, 0).a;
			// Inland ground uses only the opaque silhouette, not the faint outer shadow pixels.
			if ((encoded & INLAND_EDGE_FLAG) != 0) {
				coverage = step(0.99, coverage);
			}
			if (coverage >= 0.99 && (encoded & SOUTH_ELEVATION_SHADOW) != 0) {
				COLOR.rgb *= 1.0 - south_edge_shadow(offset, pixel);
			}
			COLOR.a *= coverage;
		}
	}
}
