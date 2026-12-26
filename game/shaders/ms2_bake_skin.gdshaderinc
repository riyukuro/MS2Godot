// Skinning from the engine's pose texture (NativePoses, AnimBake): the vertex moved here instead of by a Skeleton3D and its
// skin. Only in the BAKED_SKIN form, which is also an INSTANCE_PARAMS form (the body's row is per instance).
//
// A row of the texture holds one body's pose of the frame, two RGBA16F texels per palette entry (an entry is a bone with one
// bind: its skinning transform global * bind, a rotation, a uniform scale and a translation):
//   texel 0: the rotation quaternion, xyzw * 0.5 + 0.5
//   texel 1: the translation and the scale * 0.5 + 0.5 (negative: mirrored)
// Rows past bake_block_rows go to the next block of columns (bake_width texels each).
// The vertex's BONE_INDICES are palette entries; a rigid mesh hung on a bone has every vertex on its one entry.
//
// Per instance: bake_a, the row its table is in times 4 (as the engine gives it, SlotAdd).
uniform highp sampler2D bake_tex : filter_nearest, repeat_disable;
uniform int bake_width;
uniform int bake_block_rows;
instance uniform float bake_a = 0.0;

vec3 bake_rotate(vec4 q, vec3 v) {
	vec3 u = 2.0 * cross(q.xyz, v);
	return v + q.w * u + cross(q.xyz, u);
}

// moves VERTEX, NORMAL, TANGENT and BINORMAL (all in the skeleton's space) by the instance's pose
void bake_skin(inout vec3 vertex, inout vec3 normal, inout vec3 tangent, inout vec3 binormal, uvec4 bones, vec4 weights) {
	int row = int(bake_a + 0.5) / 4;
#ifdef POSE_TRACED
	// The path tracer keeps the geometry a vertex() gives until something it reads changes: uniforms, the node, TIME. The pose
	// texture is written in place, which is none of these, so a body would stay in its first pose. TIME makes it new each frame.
	if (TIME < 0.0) {
		row = 0;
	}
#endif
	int block = row / bake_block_rows;
	ivec2 at = ivec2(block * bake_width, row - block * bake_block_rows);
	vec3 v = vec3(0.0), n = vec3(0.0), tg = vec3(0.0), bn = vec3(0.0);
	for (int i = 0; i < 4; i++) {
		float wi = weights[i];
		if (wi <= 0.0) continue;
		ivec2 e = at + ivec2(int(bones[i]) * 2, 0);
		vec4 q = normalize(texelFetch(bake_tex, e, 0) * 2.0 - 1.0);
		vec4 tp = texelFetch(bake_tex, e + ivec2(1, 0), 0);
		float s = tp.w * 2.0 - 1.0;
		v += wi * (bake_rotate(q, vertex) * s + tp.xyz);
		// as the skeleton's skinning: the directions by the scaled matrix (a zero scale adds nothing, a mirror flips)
		n += wi * s * bake_rotate(q, normal);
		tg += wi * s * bake_rotate(q, tangent);
		bn += wi * s * bake_rotate(q, binormal);
	}
	vertex = v;
	// every weight on a zero scale: the vertex is collapsed and the directions are kept finite
	normal = dot(n, n) > 0.0 ? normalize(n) : normal;
	tangent = dot(tg, tg) > 0.0 ? normalize(tg) : tangent;
	binormal = dot(bn, bn) > 0.0 ? normalize(bn) : binormal;
}
