using System.Collections.Generic;
using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The colour a clip adds to one of its pictures, for a clip the renderer plays. A canvas item's colour only multiplies, and a material's
/// colour would have to be set in every frame; so the picture is drawn twice: as it is, and over it its shape alone in the added colour, as a
/// light. Both are slices of the renderer's own animation.
/// </summary>
static class AddedColour
{
    const string Code = """
        shader_type canvas_item;
        render_mode blend_add;
        varying vec4 tone;
        void vertex() { tone = COLOR; }
        void fragment() { COLOR = vec4(tone.rgb, texture(TEXTURE, UV).a * tone.a); }
        """;

    static ShaderMaterial material;

    /// <summary>The material of the layer the added part is drawn on.</summary>
    public static ShaderMaterial Material => material ??= new() { Shader = new Shader { Code = Code } };

    /// <summary>This class's shader, for the compile check.</summary>
    internal static IEnumerable<(string Name, string Code)> ShaderForms() { yield return ("AddedColour", Code); }

    /// <summary>Whether what the part adds changes while the clip plays.</summary>
    public static bool Changes(NativeSweep.Part part)
    {
        if (part.Adds != null) foreach (var plus in part.Adds) if (plus != part.Adds[0]) return true;
        return false;
    }

    /// <summary>The two drawings of the part. What it takes away goes into the colour the picture is multiplied with, which is the same where
    /// the picture is white.</summary>
    public static (NativeSweep.Part Picture, NativeSweep.Part Added) Split(NativeSweep.Part part)
    {
        var picture = new (Transform2D, Color)[part.Frames.Length];
        var added = new (Transform2D, Color)[part.Frames.Length];
        for (int i = 0; i < picture.Length; i++)
        {
            var (xf, mul) = part.Frames[i];
            var plus = part.Adds[i];
            float alpha = mul.A <= 0 && plus.A <= 0 ? 0 : Mathf.Clamp(mul.A + plus.A, 0, 1);
            picture[i] = (xf, new(Less(mul.R, plus.R), Less(mul.G, plus.G), Less(mul.B, plus.B), alpha));
            bool lights = plus.R > 0 || plus.G > 0 || plus.B > 0;
            added[i] = (xf, lights ? new(Math.Max(0, plus.R), Math.Max(0, plus.G), Math.Max(0, plus.B), alpha) : Colors.Transparent);
        }
        return (With(picture), With(added));

        static float Less(float mul, float plus) => Math.Max(0, mul + Math.Min(0, plus));
        NativeSweep.Part With((Transform2D, Color)[] frames) => new() { Name = part.Name, Depth = part.Depth, Mask = part.Mask, Pictures = part.Pictures, First = part.First, Add = part.Add, Frames = frames };
    }
}
