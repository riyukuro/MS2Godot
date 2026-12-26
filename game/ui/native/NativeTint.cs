using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The colour offset of a movie's colour transform (Scaleform's Render::Cxform, a factor and an added part): the texel times the factor, plus the offset. A canvas
/// item has no second colour, so the offset travels in the first one, as two for each step of 255 over a factor of at most 1; the
/// material takes them apart again. A colour without an offset passes through it unchanged.
/// </summary>
static class NativeTint
{
    const string Code = """
        global uniform float ms2_hdr_2d;
        varying flat vec3 plus;

        vec3 to_linear(vec3 c) { return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(0.04045, c)); }
        vec3 to_srgb(vec3 c) { return mix(c * 12.92, 1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055, step(0.0031308, c)); }

        // 2D in linear light: the engine made the packed value linear, and what is added counts in the movie's own colours
        void vertex() {
            vec3 both = ms2_hdr_2d > 0.5 ? to_srgb(COLOR.rgb) : COLOR.rgb;
            vec3 steps = floor(both * 0.5 + 0.001);
            plus = steps / 255.0;
            vec3 factor = max(both - steps * 2.0, 0.0);
            COLOR.rgb = ms2_hdr_2d > 0.5 ? to_linear(factor) : factor;
        }
        void fragment() { COLOR.rgb = ms2_hdr_2d > 0.5 ? to_linear(to_srgb(COLOR.rgb) + plus) : COLOR.rgb + plus; }
        """;
    static ShaderMaterial normal, light;

    public static ShaderMaterial Normal => normal ??= new() { Shader = new Shader { Code = "shader_type canvas_item;\n" + Code } };
    public static ShaderMaterial Light => light ??= new() { Shader = new Shader { Code = "shader_type canvas_item;\nrender_mode blend_add;\n" + Code } };

    public static Color Pack(Color factor, Color plus) =>
        new(Pack(factor.R, plus.R), Pack(factor.G, plus.G), Pack(factor.B, plus.B), factor.A);

    static float Pack(float factor, float plus) => Mathf.Clamp(factor, 0, 1) + 2 * MathF.Round(Mathf.Clamp(plus, 0, 1) * 255);
}
