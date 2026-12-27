using Godot;

namespace Ms2Godot.Ui;

/// <summary>
/// The movies' "multiply" as the client draws it: the target times 1 + a·(c - 1), so a picture darkens what is under it by as much as
/// it covers and leaves it as it was where it is transparent. The client multiplies the target with the source colour (HAL::applyBlendMode
/// @0x142736ac0, sfr_d3d9_01e.cpp:762-797: source DESTCOLOR, destination ZERO, and device flag 1), and that flag takes the multiply form
/// of the picture's pixel shader (render_staticshader.h:92), which first mixes the colour with white by its alpha (shader types 0x2 and
/// 0x22 of the descriptors @0x143a30c50: r0.w * (r0 - 1) + 1). The engine's own multiply has no such step: what is transparent in a
/// picture would blacken the target. The mix is made on the colours as they are shown, also when the 2D target is linear.
/// </summary>
public static class MultiplyBlend
{
    const string Code = @"shader_type canvas_item;
render_mode blend_mul;
global uniform float ms2_hdr_2d;
vec3 mb_to_srgb(vec3 x) { x = max(x, vec3(0.0)); return mix(x * 12.92, 1.055 * pow(x, vec3(1.0 / 2.4)) - 0.055, step(vec3(0.0031308), x)); }
vec3 mb_to_lin(vec3 x) { x = max(x, vec3(0.0)); return mix(x / 12.92, pow((x + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), x)); }
void fragment() {
	vec3 c = COLOR.rgb;
	if (ms2_hdr_2d > 0.5) c = mb_to_srgb(c);
	c = mix(vec3(1.0), c, clamp(COLOR.a, 0.0, 1.0));
	if (ms2_hdr_2d > 0.5) c = mb_to_lin(c);
	COLOR = vec4(c, 1.0);
}";

    static ShaderMaterial material;

    /// <summary>The one material of it, so that what multiplies batches. Nobody may free it.</summary>
    public static ShaderMaterial Material => material ??= new ShaderMaterial { Shader = new Shader { Code = Code } };

    /// <summary>Whether <paramref name="m"/> is that material.</summary>
    public static bool Is(Material m) => m != null && m == material;

    /// <summary>Every form of this class's shader, for the compile check.</summary>
    internal static System.Collections.Generic.IEnumerable<(string Name, string Code)> ShaderForms() { yield return ("MultiplyBlend", Code); }
}
