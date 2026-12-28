// The field backdrop picture (FieldBackdrop), drawn on the canvas layer the environment uses as its background.
// The field's colour buffer holds gamma values (field_lit.gdshader), but Godot converts the background canvas from sRGB
// to linear when it copies it under the 3D scene. So the canvas carries the picture's gamma value encoded once more
// (linear -> sRGB), and the copy leaves the gamma value itself in the buffer.
// A world drawn in display colours (RendererSettings.SetDisplayColours) takes the canvas as it is, so there the picture
// needs no encoding; float_buffer is set on the copies of this layer in viewports that keep the float buffer.
// The picture is opaque: the client blends it by its alpha into a texture it never clears (GFxMovieBackground::vfunc_9
// @0x14127a3a0, with background alpha 0), so after a few frames a see-through border has the picture's own colour. That
// texture has no alpha and covers the scene's clear colour. The shipped pictures are see-through only at the border, and nowhere empty.
shader_type canvas_item;

global uniform float ms2_hdr_2d;
global uniform float ms2_display_colours;
uniform bool float_buffer = false;

void fragment() {
	vec3 g = COLOR.rgb;
	if (ms2_display_colours < 0.5 || ms2_hdr_2d > 0.5 || float_buffer)
		COLOR.rgb = mix(g * 12.92, 1.055 * pow(g, vec3(1.0 / 2.4)) - 0.055, step(vec3(0.0031308), g));
	COLOR.a = 1.0;
}
