// The simple ground shadows of a field's dropped items in one draw (DropShadows): blob_shadow.gdshader with the strength of
// each square in its instance's custom data.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled;

uniform sampler2D shadow_tex : filter_linear, repeat_disable;
varying flat float strength;

// The square of an item that lies on the ground shrinks and fades with its bob from here, as DropShadow.Follow has it:
// INSTANCE_CUSTOM y its height over the ground, z the share of the bob's period it came to rest at, w the bob's height (0: the
// square is laid as it is).
uniform float rest_phase = 0.0;             // the share of the period now
uniform vec2 fade = vec2(400.0, 0.5);       // BlobShadow.FadeHeight, FadeScale

void vertex() {
	strength = INSTANCE_CUSTOM.x;
	if (INSTANCE_CUSTOM.w > 0.0) {
		float height = INSTANCE_CUSTOM.y - 0.5 * INSTANCE_CUSTOM.w * sin(TAU * (rest_phase - INSTANCE_CUSTOM.z));
		float left = 1.0 - clamp(height / fade.x, 0.0, 1.0) * (1.0 - fade.y);
		strength *= left;
		VERTEX *= left;
	}
}

void fragment() {
	ALBEDO = vec3(0.0);
	ALPHA = texture(shadow_tex, UV).a * strength;
}
