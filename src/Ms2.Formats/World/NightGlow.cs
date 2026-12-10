using System.Text.RegularExpressions;
using Ms2.Formats.Model;

namespace Ms2.Formats.World;

/// <summary>How a field model's mesh lights up at night under the day and night cycle (<see cref="NightGlow"/>).</summary>
public enum NightGlowForm : byte
{
    /// <summary>Not a lamp part: the mesh draws as it does by day.</summary>
    None,
    /// <summary>A lamp's own head (its glass or lit shade): the whole surface glows.</summary>
    Whole,
    /// <summary>A lamp made of one body with the lit panes painted in: only its bright texels glow.</summary>
    Bright,
}

/// <summary>
/// The lamp parts that glow at night under the day and night cycle (our own graphics option, <see cref="DayNight"/>; the
/// client has no night and draws every field at its one hour). The rule is our own, read from the map models' data:
/// <list type="bullet">
/// <item>A lamp model is a map model whose file name says so: "lamp" or "lantern" anywhere in it, or "light" as its own
/// word ("_light_", "_whitelight_", "_streetlight_", "_drilllight_"; not "sunlight", "spotlight", "torchlight").</item>
/// <item>In a lamp model, a head is a mesh drawn with the glass material, or an alpha-blended (not additive) mesh with its
/// own emissive colour and no glow map (the Kerning street lamp's globe). Its whole surface glows.</item>
/// <item>A lamp model with no head that already lights itself (a glow map, an additive halo or flame plane) is left as it is:
/// those parts draw unlit, so they already stand out at night.</item>
/// <item>A lamp model with none of these (one body with the panes painted in, the Tria lantern) glows on its bright texels.</item>
/// </list>
/// Windows, signs and screens are left alone: a lit window or screen carries a glow map (it already glows), and the ones
/// without are painted wall tiles where no texel tells the glass from the frame. Every part that lights itself, lamp or not,
/// can still give its surroundings a night light (<see cref="LightTexture"/>, <see cref="NightLamps"/>).
/// </summary>
public static class NightGlow
{
    /// <summary>The map model archive: only its models are lamps.</summary>
    public const string Archive = "Resource/Model/Map";

    static readonly Regex LampName = new(@"lamp|lantern|(^|_)(street|white|drill)?light(_|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Whether a map model (its entry in <see cref="Archive"/>, e.g. "kerningcity/field/ke_fi_prop_light_a01.nif")
    /// is a lamp by its file name.</summary>
    public static bool LampModel(string archive, string entry)
    {
        if (entry == null || !string.Equals(archive, Archive, StringComparison.OrdinalIgnoreCase)) return false;
        return LampName.IsMatch(Path.GetFileNameWithoutExtension(entry.AsSpan()));
    }

    /// <summary>A lamp head: the glass material, or an alpha-blended (not additive) mesh with an emissive colour and no glow map.</summary>
    public static bool Head(ModelMesh m) =>
        !m.Textures.ContainsKey("glow") && m.Blend is not (BlendForm.Add or BlendForm.AddUnweighted)
        && (m.ActiveMaterial == "MS2GlassMaterial" || m.Blend == BlendForm.Mix && Lit(m.Emissive));

    /// <summary>A part that lights itself already: a glow map or an additive mesh.</summary>
    public static bool SelfLit(ModelMesh m) =>
        m.Textures.ContainsKey("glow") || m.Blend is BlendForm.Add or BlendForm.AddUnweighted;

    /// <summary>The texture a part's night light (<see cref="NightLamps"/>) takes its colour from, and whether its alpha counts:
    /// a glow map (its colour is added, the alpha unread), else an additive part's own texture (its alpha counts); null for a
    /// part that does not light itself, or a glow slot holding a specular map ("_sp": the asphalt floor's).</summary>
    public static (string Texture, bool Alpha)? LightTexture(ModelMesh m)
    {
        if (m.Textures.TryGetValue("glow", out var g) && !string.IsNullOrEmpty(g))
            return Path.GetFileNameWithoutExtension(g).EndsWith("_sp", StringComparison.OrdinalIgnoreCase) ? null : (g, false);
        if (m.Blend is BlendForm.Add or BlendForm.AddUnweighted && m.Textures.TryGetValue("base", out var b) && !string.IsNullOrEmpty(b))
            return (b, true);
        return null;
    }

    static bool Lit(float[] c) => c != null && (c[0] > 0 || c[1] > 0 || c[2] > 0);

    /// <summary>Each mesh's form in one model (<paramref name="archive"/>/<paramref name="entry"/>); every mesh of a model that
    /// is no lamp is <see cref="NightGlowForm.None"/>.</summary>
    public static NightGlowForm[] Forms(string archive, string entry, IReadOnlyList<ModelMesh> meshes)
    {
        var f = new NightGlowForm[meshes.Count];
        if (!LampModel(archive, entry)) return f;
        bool head = false, self = false;
        foreach (var m in meshes)
        {
            head |= Head(m);
            self |= SelfLit(m);
        }
        for (int i = 0; i < meshes.Count; i++)
            f[i] = head ? (Head(meshes[i]) ? NightGlowForm.Whole : NightGlowForm.None)
                 : self ? NightGlowForm.None
                 : meshes[i].Blend == BlendForm.Opaque ? NightGlowForm.Bright : NightGlowForm.None;
        return f;
    }

    /// <summary>A whole head's night emissive: the texel's own colour times this at full night.</summary>
    public const float WholeStrength = 1.0f;
    /// <summary>A painted lamp's night emissive on its bright texels, and the brightness (the texel's largest channel) the
    /// glow starts at and is full at: the painted panes are the body's brightest texels.</summary>
    public const float BrightStrength = 1.2f, BrightLow = 0.5f, BrightHigh = 0.8f;

    /// <summary>The shader's per-material night glow (field_lit night_glow): strength, then the brightness mask's low and high
    /// end (low below zero: the whole surface); zero strength for <see cref="NightGlowForm.None"/>.</summary>
    public static (float Strength, float Low, float High) Param(NightGlowForm f) => f switch
    {
        NightGlowForm.Whole => (WholeStrength, -1f, 0f),
        NightGlowForm.Bright => (BrightStrength, BrightLow, BrightHigh),
        _ => (0f, 0f, 0f),
    };

    /// <summary>Sets <see cref="ModelMesh.NightGlow"/> on a lamp model's meshes (at load), only where the day and night cycle
    /// runs (<paramref name="dayNight"/>): with it off, or for a model that is no lamp, nothing is read or made.</summary>
    public static void Mark(string archive, string entry, ModelData md, bool dayNight)
    {
        if (!dayNight || !LampModel(archive, entry)) return;
        var f = Forms(archive, entry, md.Meshes);
        for (int i = 0; i < f.Length; i++) md.Meshes[i].NightGlow = f[i];
    }
}
