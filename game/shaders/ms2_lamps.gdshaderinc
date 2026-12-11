// The raster's lamp lights (Ms2.Formats.World.LampGrid, set by FieldLights.SetLamps): the field's lamps and glowing
// objects as the path tracer's physical lights, each the sphere of its lit parts falling off by the inverse square outside
// it, to the engine's omni range window (1 - (d / range)^4)^2. A cell of the grid over the field's ground names the four
// lamps that light it most, so each pixel takes the lamps nearest to it, at most four, however many the field has.
// ms2_lamp_table: one texel column a lamp, row 0 its place (y-up) and reach, row 1 the brightness it gives a white surface
// facing it one field unit away (linear rgb, at full night) and its lit parts' radius. ms2_lamp_grid: a texel a cell, its
// bytes lamp indices plus one (0: none), brightest first. ms2_lamp_cells: the grid's corner (x, z) and 1 / cell size.
// ms2_lamp_dim: the night share (times the HDR light scale) to the power 2.2, as the tracer's lamps take it; 0 by day and
// without lamps, which skips every lamp.
global uniform sampler2D ms2_lamp_table : filter_nearest;
global uniform sampler2D ms2_lamp_grid : filter_nearest;
global uniform vec3 ms2_lamp_cells;
global uniform float ms2_lamp_dim;

// One lamp's light at p for unit normal n (LampGrid.At).
vec3 ms2_lamp_at(vec4 a, vec4 b, vec3 p, vec3 n) {
	vec3 to = a.xyz - p;
	float d2 = dot(to, to), r2 = a.w * a.w;
	if (d2 >= r2) { return vec3(0.0); }
	float x = d2 / r2, w = 1.0 - x * x;
	float ndl = max(dot(to, n), 0.0) / max(sqrt(d2), 1e-6);
	return b.rgb * (w * w * ndl / max(d2, b.w * b.w));
}

// The lamps' light at p for unit normal n (linear, the white surface's), the lamps of p's grid cell.
vec3 ms2_lamps(vec3 p, vec3 n) {
	vec3 sum = vec3(0.0);
	if (ms2_lamp_dim <= 0.0) { return sum; }
	ivec2 c = ivec2(floor((p.xz - ms2_lamp_cells.xy) * ms2_lamp_cells.z));
	if (any(lessThan(c, ivec2(0))) || any(greaterThanEqual(c, textureSize(ms2_lamp_grid, 0)))) { return sum; }
	vec4 ids = texelFetch(ms2_lamp_grid, c, 0) * 255.0;
	for (int k = 0; k < 4; k++) {
		int id = int(ids[k] + 0.5) - 1;
		if (id < 0) { break; }
		sum += ms2_lamp_at(texelFetch(ms2_lamp_table, ivec2(id, 0), 0), texelFetch(ms2_lamp_table, ivec2(id, 1), 0), p, n);
	}
	return sum * ms2_lamp_dim;
}

// The sRGB decode and encode the tracer's forms and PtEncode use: the lamps add in linear light to the client's gamma colour.
vec3 ms2_lamp_lin(vec3 c) {
	c = max(c, vec3(0.0));
	return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}
vec3 ms2_lamp_gamma(vec3 c) {
	c = max(c, vec3(0.0));
	return mix(c * 12.92, 1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055, step(vec3(0.0031308), c));
}
