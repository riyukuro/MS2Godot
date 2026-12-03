// Baked skinning (AnimBake): a model's clips sampled once into a pose texture, the vertex moved here instead of by a
// Skeleton3D and its skin. Only in the BAKED_SKIN form, which is also an INSTANCE_PARAMS form (the clip state is per instance).
//
// The texture holds one row per clip frame; a row holds two RGBA16 texels per palette entry (an entry is a bone with one
// bind: its skinning transform global * bind, a rotation, a uniform scale and a translation):
//   texel 0: the rotation quaternion, xyzw * 0.5 + 0.5
//   texel 1: the translation, (t - bake_lo) / bake_span, and the scale, s / bake_span.w * 0.5 + 0.5 (negative: mirrored)
// Rows past bake_block_rows go to the next block of columns (bake_width texels each).
// The vertex's BONE_INDICES are palette entries; a rigid mesh hung on a bone has every vertex on its one entry.
//
// Per instance: bake_a the playing clip, bake_b the clip it fades from, as (first row * 4 + loop mode, frames, frame at t0,
// frames per second); bake_t (t0 of a, t0 of b, fade start, fade length; length <= 0: no fade). Times are on
// ms2_anim_clock (seconds, wrapped at BAKE_WRAP). Loop mode: 0 loop, 1 hold the last frame, 2 ping-pong.
uniform highp sampler2D bake_tex : filter_nearest, repeat_disable;
uniform vec4 bake_lo;
uniform vec4 bake_span;
uniform int bake_width;
uniform int bake_block_rows;
global uniform float ms2_anim_clock;
instance uniform vec4 bake_a = vec4(0.0, 1.0, 0.0, 0.0);
instance uniform vec4 bake_b = vec4(0.0, 1.0, 0.0, 0.0);
instance uniform vec4 bake_t = vec4(0.0, 0.0, 0.0, 0.0);

const float BAKE_WRAP = 4096.0;

// the frame position of a clip state at the clock: (row of the frame below, row of the frame above, fraction)
vec3 bake_frames(vec4 c, float t0) {
	float code = floor(c.x + 0.5);
	float mode = mod(code, 4.0);
	float row0 = floor(code / 4.0);
	float last = max(c.y - 1.0, 0.0);
	float p = c.z + c.w * mod(ms2_anim_clock - t0 + BAKE_WRAP, BAKE_WRAP);
	if (last <= 0.0) p = 0.0;
	else if (mode < 0.5) p = mod(p, last);
	else if (mode < 1.5) p = clamp(p, 0.0, last);
	else { float q = mod(p, 2.0 * last); p = last - abs(q - last); }
	float f0 = floor(p);
	return vec3(row0 + f0, row0 + min(f0 + 1.0, last), p - f0);
}

ivec2 bake_texel(float row, int entry) {
	int r = int(row);
	int block = r / bake_block_rows;
	return ivec2(block * bake_width + entry * 2, r - block * bake_block_rows);
}

vec4 bake_qmul(vec4 a, vec4 b) {
	return vec4(a.w * b.xyz + b.w * a.xyz + cross(a.xyz, b.xyz), a.w * b.w - dot(a.xyz, b.xyz));
}

// q/tp blended toward q1/tp1 by w: the rotation and translation as a dual quaternion (a screw motion: a bone turning about
// a joint stays on the arc where a blend of the translations cuts across it), the scale linearly
void bake_blend(inout vec4 q, inout vec4 tp, vec4 q1, vec4 tp1, float w) {
	if (dot(q, q1) < 0.0) q1 = -q1;
	// the dual part, twice over (t q): the half cancels in t = 2 d q*
	vec4 d = mix(bake_qmul(vec4(tp.xyz, 0.0), q), bake_qmul(vec4(tp1.xyz, 0.0), q1), w);
	vec4 r = mix(q, q1, w);
	float inv = inversesqrt(dot(r, r));
	r *= inv;
	d *= inv;
	q = r;
	tp = vec4(bake_qmul(d, vec4(-r.xyz, r.w)).xyz, mix(tp.w, tp1.w, w));
}

vec4 bake_decode(vec4 t) {
	return vec4(bake_lo.xyz + t.xyz * bake_span.xyz, (t.w * 2.0 - 1.0) * bake_span.w);
}

// one entry at a frame position: rotation (q), translation (xyz) and scale (w)
void bake_entry(vec3 fr, int entry, out vec4 q, out vec4 tp) {
	ivec2 a = bake_texel(fr.x, entry), b = bake_texel(fr.y, entry);
	q = texelFetch(bake_tex, a, 0) * 2.0 - 1.0;
	tp = bake_decode(texelFetch(bake_tex, a + ivec2(1, 0), 0));
	if (fr.z > 0.0) bake_blend(q, tp, texelFetch(bake_tex, b, 0) * 2.0 - 1.0, bake_decode(texelFetch(bake_tex, b + ivec2(1, 0), 0)), fr.z);
	else q = normalize(q);
}

vec3 bake_rotate(vec4 q, vec3 v) {
	vec3 u = 2.0 * cross(q.xyz, v);
	return v + q.w * u + cross(q.xyz, u);
}

// moves VERTEX, NORMAL, TANGENT and BINORMAL (all in the skeleton's space) by the instance's clip state
void bake_skin(inout vec3 vertex, inout vec3 normal, inout vec3 tangent, inout vec3 binormal, uvec4 bones, vec4 weights) {
	vec3 fa = bake_frames(bake_a, bake_t.x);
	float w = 1.0;
	vec3 fb = vec3(0.0);
	if (bake_t.w > 0.0) {
		w = clamp(mod(ms2_anim_clock - bake_t.z + BAKE_WRAP, BAKE_WRAP) / bake_t.w, 0.0, 1.0);
		if (w < 1.0) fb = bake_frames(bake_b, bake_t.y);
	}
	vec3 v = vec3(0.0), n = vec3(0.0), tg = vec3(0.0), bn = vec3(0.0);
	for (int i = 0; i < 4; i++) {
		float wi = weights[i];
		if (wi <= 0.0) continue;
		int e = int(bones[i]);
		vec4 q, tp;
		bake_entry(fa, e, q, tp);
		if (w < 1.0) {
			vec4 qb, tpb;
			bake_entry(fb, e, qb, tpb);
			bake_blend(qb, tpb, q, tp, w);
			q = qb;
			tp = tpb;
		}
		v += wi * (bake_rotate(q, vertex) * tp.w + tp.xyz);
		// as the skeleton's skinning: the directions by the scaled matrix (a zero scale adds nothing, a mirror flips)
		n += wi * tp.w * bake_rotate(q, normal);
		tg += wi * tp.w * bake_rotate(q, tangent);
		bn += wi * tp.w * bake_rotate(q, binormal);
	}
	vertex = v;
	// every weight on a zero scale: the vertex is collapsed and the directions are kept finite
	normal = dot(n, n) > 0.0 ? normalize(n) : normal;
	tangent = dot(tg, tg) > 0.0 ? normalize(tg) : tangent;
	binormal = dot(bn, bn) > 0.0 ? normalize(bn) : binormal;
}
