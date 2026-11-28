// The client's heat shimmer, per shimmer mesh (ModelMesh.Shimmer: a subtree tagged "shimmer", FUN_1415681c0).
// The client never draws these meshes in its scene list (ms2renderlistprocessor.cpp:198, :693). With the shimmer option on,
// MS2ShimmerSortProcessor::PreRenderProcessList (unit_14150c5e0.cpp:86-185) draws them with MS2ShimmerMaterial into a
// separate full-screen target, texture 6 (PostProcessingService::CreateShimmerClick, postprocessingservice.cpp:2776-2805).
// That target is cleared to (0.5, 0.5, 0) and the meshes blend into it with their own NiAlphaProperty (the haze boxes:
// SRCALPHA / INVSRCALPHA), writing their colour (the material colour times the base map, fog off) and their opacity.
// In the field's fastshimmer mode 0 the scene's other objects draw (0.5, 0.5, 0) there too, as occluders
// (MS2DefaultShimmerValueMaterial). The final post-process pass then reads it (postprocessing.fxo, the bloom final
// pixel shader and HeatShimmer):
//   s = tex6(uv); uv2 = uv + (2 s.rg - 1) * g_fPerturbationMultiplier; s2 = tex6(uv2)
//   bent = (|s.r - 0.5| > 0.03 || |s.g - 0.5| > 0.03) && (|s2.r - 0.5| > 0.03 || |s2.g - 0.5| > 0.03)
//   out = scene(bent ? uv2 : uv) * (1 + g_fShimmerBrightness * s.b)       (with the bloom added at the same uv)
// with gfEnableShimmerRender set only while at least one shimmer object is drawn.
// Here each shimmer fragment blends the same value over (0.5, 0.5, 0) and adds the difference that pass makes to the
// pixel: scene(uv') * bright - scene(uv), read from the copy of the opaque scene (hint_screen_texture), so the
// transparent objects drawn before it stay as they are. A pixel where the scene at uv2 is nearer than the haze is not
// bent (the occluder's (0.5, 0.5, 0) at uv2). The pass reads no depth buffer of its own: the haze tests the opaque depth by
// hand in mode 0, and not at all in modes 1 and 2, where the client draws no occluders.
// Only the first shimmer fragment that changes a pixel adds its difference (the stencil below; a discarded fragment leaves
// it free): the front and back faces of a haze box (drawn with no culling) and overlapping boxes bend the pixel once.
// STILL-OPEN: the transparent objects behind the haze and the bloom are not bent; where uv2 falls outside the haze the
// client keeps the pixel (s2 neutral) and this bends it; where hazes overlap the client blends the layers into one value
// before the offset, this takes the first layer drawn.

stencil_mode read, write, compare_not_equal, 64;

// x: the field's fastshimmer mode (FieldData.FastShimmer: 0 every shimmer object with the occluders, 1 those near the
// local player, 2 every one), y, z: FastShimmerRadius and FastShimmerHeight (table constants).
// STILL-OPEN: the client scales both by the near value (FUN_14150cce0: the m_nearValue constant while an actor of the
// world service's near list is within m_nearDistance, else 1; worldservice_1.cpp:9800-9813); here the scale stays 1
global uniform vec4 ms2_shimmer;
global uniform vec3 ms2_shimmer_player;   // the local player's position (mode 1)
uniform sampler2D ms2_shimmer_screen : hint_screen_texture, filter_linear, repeat_disable;
uniform sampler2D ms2_shimmer_depth : hint_depth_texture, filter_nearest, repeat_disable;

// the composite's constants: postprocessing.fxo defaults g_fPerturbationMultiplier 0.01, g_fShimmerBrightness 1
const float SHIMMER_PERTURB = 0.01;
const float SHIMMER_BRIGHT = 1.0;
const float SHIMMER_DEAD = 0.03;

varying float shimmer_far;

// 1 when mode 1 leaves the object out: its world position is not within FastShimmerHeight above or below the local
// player and FastShimmerRadius of it across (MS2ShimmerSortProcessor, unit_14150c5e0.cpp:100-128)
float ms2_shimmer_far(vec3 origin) {
	if (ms2_shimmer.x != 1.0) {
		return 0.0;
	}
	vec3 d = origin - ms2_shimmer_player;
	return abs(d.y) < ms2_shimmer.z && length(d.xz) < ms2_shimmer.y ? 0.0 : 1.0;
}

// The colour to add for a shimmer fragment of colour c and opacity a at screen uv suv and depth fz (rgb), and 1 in alpha
// when the fragment changes the pixel at all.
vec4 ms2_shimmer_out(vec3 c, float a, vec2 suv, float fz) {
	a = clamp(a, 0.0, 1.0);
	vec3 s = mix(vec3(0.5, 0.5, 0.0), clamp(c, 0.0, 1.0), a);
	bool bent = abs(s.r - 0.5) > SHIMMER_DEAD || abs(s.g - 0.5) > SHIMMER_DEAD;
	vec2 uv2 = suv + (2.0 * s.rg - 1.0) * SHIMMER_PERTURB;
	if (ms2_shimmer.x == 0.0) {
		// the occluders: the scene in front of the haze here hides it; nearer at uv2, it holds that pixel at no offset
		// (reversed z: a larger depth is nearer)
		if (texture(ms2_shimmer_depth, suv).r > fz) {
			return vec4(0.0);
		}
		bent = bent && texture(ms2_shimmer_depth, uv2).r <= fz;
	}
	float bright = 1.0 + SHIMMER_BRIGHT * s.b;
	if (!bent && s.b <= 0.0) {
		return vec4(0.0);
	}
	vec3 here = texture(ms2_shimmer_screen, suv).rgb;
	vec3 there = bent ? texture(ms2_shimmer_screen, uv2).rgb : here;
	return vec4(there * bright - here, 1.0);
}
