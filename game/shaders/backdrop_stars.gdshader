// The field backdrop picture (backdrop.gdshader) with the day and night cycle's stars (FieldBackdrop.Stars), used only on a
// field the cycle runs on, from its first night. Small soft points on a fixed grid in the picture's texels, so they stay with
// the picture as it slides; only over the picture's light upper part (its sky, not its hills and towers), scaled by the
// night. Added before the gamma encode, as the picture's own colour.
shader_type canvas_item;

uniform float stars = 0.0;
// grid cell in picture texels, share of the cells holding a star, the point's radius range in cells
const float CELL = 26.0;
const float DENSITY = 0.22;
const vec2 RADIUS = vec2(0.035, 0.085);

float hash(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

void fragment() {
	vec3 g = COLOR.rgb;
	if (stars > 0.0) {
		vec3 pic = texture(TEXTURE, UV).rgb;
		float sky = smoothstep(0.35, 0.65, dot(pic, vec3(0.299, 0.587, 0.114))) * (1.0 - smoothstep(0.45, 0.75, UV.y));
		vec2 p = UV / TEXTURE_PIXEL_SIZE / CELL;
		vec2 id = floor(p);
		float h = hash(id);
		if (h < DENSITY && sky > 0.0) {
			vec2 c = vec2(hash(id + 1.7), hash(id + 9.3)) * 0.7 + 0.15;
			float r = mix(RADIUS.x, RADIUS.y, hash(id + 4.1));
			float s = smoothstep(r, 0.0, length(fract(p) - c)) * mix(0.45, 1.0, hash(id + 6.9));
			g += vec3(0.85, 0.9, 1.0) * (s * stars * sky);
		}
	}
	COLOR.rgb = mix(g * 12.92, 1.055 * pow(g, vec3(1.0 / 2.4)) - 0.055, step(vec3(0.0031308), g));
}
