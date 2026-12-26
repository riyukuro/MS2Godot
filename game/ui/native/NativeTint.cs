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
        varying flat vec3 plus;
        void vertex() {
            vec3 steps = floor(COLOR.rgb * 0.5);
            plus = steps / 255.0;
            COLOR.rgb -= steps * 2.0;
        }
        void fragment() { COLOR.rgb += plus; }
        """;
    static ShaderMaterial normal, light;

    public static ShaderMaterial Normal => normal ??= new() { Shader = new Shader { Code = "shader_type canvas_item;\n" + Code } };
    public static ShaderMaterial Light => light ??= new() { Shader = new Shader { Code = "shader_type canvas_item;\nrender_mode blend_add;\n" + Code } };

    public static Color Pack(Color factor, Color plus) =>
        new(Pack(factor.R, plus.R), Pack(factor.G, plus.G), Pack(factor.B, plus.B), factor.A);

    static float Pack(float factor, float plus) => Mathf.Clamp(factor, 0, 1) + 2 * MathF.Round(Mathf.Clamp(plus, 0, 1) * 255);
}
