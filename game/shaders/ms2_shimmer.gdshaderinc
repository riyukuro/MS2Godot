// The client's heat shimmer, per shimmer mesh (ModelMesh.Shimmer: a subtree tagged "shimmer", FUN_1415681c0).
// The client never draws these meshes in its scene list (ms2renderlistprocessor.cpp:198, :693). With the shimmer option on,
// MS2ShimmerSortProcessor::PreRenderProcessList (unit_14150c5e0.cpp:86-185) draws them with MS2ShimmerMaterial into a
// separate full-screen target, texture 6 (PostProcessingService::CreateShimmerClick, postprocessingservice.cpp:2776-2805).
// That target is cleared to (0.5, 0.5, 0) and the meshes blend into it with their own NiAlphaProperty (the haze boxes:
// SRCALPHA / INVSRCALPHA), writing their colour (the material colour times the base map, fog off) and their opacity.
// In the field's fastshimmer mode 0 the scene's other objects draw (0.5, 0.5, 0) there first, with depth, as occluders
// (MS2DefaultShimmerValueMaterial, ms2defaultshimmervaluematerial.cpp:208-216).
// Here these meshes draw only in ShimmerPass, a viewport that follows the field camera and clears to (0.5, 0.5, 0); each
// fragment blends its colour and opacity in as the client's (render_mode blend_mix). Ms2Bloom's final pass reads that
// target after the transparents and the bloom (the bloom final pixel shader and HeatShimmer, postprocessing.fxo).
// The occluders of mode 0: a haze fragment behind the scene's depth is left out (the client's z test against them). The
// depth is the field camera's of the frame before (Ms2Bloom writes its view depth after the scene), reprojected with that
// frame's camera (ms2_shimmer_px / py / pw); an orthogonal camera has none (pw zero) and nothing is left out.

// x: the field's fastshimmer mode (FieldData.FastShimmer: 0 every shimmer object with the occluders, 1 those near the
// local player, 2 every one), y, z: FastShimmerRadius and FastShimmerHeight (table constants).
// STILL-OPEN: the client scales both by the near value (FUN_14150cce0: the m_nearValue constant while an actor of the
// world service's near list is within m_nearDistance, else 1; worldservice_1.cpp:9800-9813); here the scale stays 1
global uniform vec4 ms2_shimmer;
global uniform vec3 ms2_shimmer_player;   // the local player's position (mode 1)
// mode 0: the field camera's view depth of the frame before (1e30 where nothing was drawn) and rows 0, 1 and 3 of that
// frame's projection times view
global uniform sampler2D ms2_shimmer_depth;
global uniform vec4 ms2_shimmer_px;
global uniform vec4 ms2_shimmer_py;
global uniform vec4 ms2_shimmer_pw;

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

// mode 0: true when the scene is in front of the haze fragment at view position vertex (the occluders' depth test)
bool ms2_shimmer_hidden(vec3 vertex, mat4 inv_view) {
	if (ms2_shimmer.x != 0.0) {
		return false;
	}
	vec4 world = inv_view * vec4(vertex, 1.0);
	float cw = dot(ms2_shimmer_pw, world);
	if (cw <= 0.0) {
		return false;
	}
	vec2 uv = vec2(dot(ms2_shimmer_px, world) / cw * 0.5 + 0.5, 0.5 - dot(ms2_shimmer_py, world) / cw * 0.5);
	if (any(lessThan(uv, vec2(0.0))) || any(greaterThanEqual(uv, vec2(1.0)))) {
		return false;
	}
	ivec2 size = textureSize(ms2_shimmer_depth, 0);
	return texelFetch(ms2_shimmer_depth, ivec2(uv * vec2(size)), 0).r < cw * (1.0 - 1e-3);
}
