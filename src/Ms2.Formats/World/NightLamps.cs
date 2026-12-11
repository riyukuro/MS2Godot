using Ms2.Formats.Model;

namespace Ms2.Formats.World;

/// <summary>
/// The night point lights the day and night cycle (our own graphics option, <see cref="DayNight"/>) gives the lamps of a cycle
/// field that carry no light of their own: a small warm light at the lamp's head, dark by day and faded in with the night
/// (<see cref="DayNight.Glow"/>). The client has no night; the rule is our own:
/// <list type="bullet">
/// <item>A lamp is a placed map model <see cref="NightGlow.LampModel"/> names; its light is warm (<see cref="Colour"/>) and
/// reaches by its head height (<see cref="RangeFor"/>).</item>
/// <item>Any other placed map model with parts that light themselves (a glow map or an additive part,
/// <see cref="NightGlow.LightTexture"/>: the taxi station's sign, lit windows, shop signs, gems, signal lights) gets one
/// too, at the centre of those parts, when they are lit enough (<see cref="GlowColour"/>): its own colour, from the lit
/// texels of their textures (a grey one warm, as a lamp), and a reach by their size (<see cref="RangeForSize"/>).</item>
/// <item>One whose head lies within reach of one of the field's own point or spot lights, or with one of those within its
/// own reach, already has its light and gets none.</item>
/// <item>At most <see cref="CapFor"/> per field (<see cref="Cap"/>, and never into the slots the effect lights keep,
/// <see cref="EffectReserve"/>), picked spread out (farthest point first, from the first lamp in xblock order), so the
/// light count and the per-pixel cost stay bounded whatever the lamp count.</item>
/// <item>A receiver takes at most the <see cref="PerDraw"/> nearest that reach it (<see cref="FieldLightSet.Unlit"/>); an
/// entity outside the relight takes the ones that reach it. They never take a field light's or an effect light's place.</item>
/// </list>
/// Added only when the option is on and the cycle runs on the field, so with it off the field's lights are as the client's.
/// </summary>
public static class NightLamps
{
    /// <summary>One lamp or glowing object: its head (client space, Z up), the light's reach there, its colour (null: the
    /// lamps' warm <see cref="NightLamps.Colour"/>) and the radius of its own lit parts around the head (field units, 0:
    /// not known; the path tracer's light is that size, so the parts are not lit brighter than the light).</summary>
    public readonly record struct Lamp(Vec3 Head, float Range, float[] Colour = null, float Size = 0)
    {
        /// <summary>A glowing object (its own colour, lit day and night), not a lamp (lit at night only).</summary>
        public bool DayLit => Colour != null;
    }

    /// <summary>The most night lamp lights a field gets.</summary>
    public const int Cap = 12;
    /// <summary>The light slots left free for the effect lights (FieldLightSet.Effects).</summary>
    public const int EffectReserve = 12;
    /// <summary>The most night lamp lights one receiver takes.</summary>
    public const int PerDraw = 2;
    /// <summary>The lamp light's colour (warm), before the night share and the HDR light scale.</summary>
    public static readonly float[] Colour = { 1.6f, 1.15f, 0.65f };
    /// <summary>The attenuation's quadratic term times the range squared: the light is 1 / (1 + this) at its range.</summary>
    public const float Falloff = 16f;
    /// <summary>The reach from a lamp's head height: twice it, within these bounds (field units).</summary>
    public const float MinRange = 300f, MaxRange = 900f;

    /// <summary>The light's reach for a head <paramref name="height"/> units over the lamp's base.</summary>
    public static float RangeFor(float height) => Math.Clamp(2f * height, MinRange, MaxRange);

    /// <summary>A glowing object's light reach: this times the radius of its glowing parts, within
    /// <see cref="MinGlowRange"/> and <see cref="MaxRange"/>.</summary>
    public const float GlowReach = 3f, MinGlowRange = 250f;

    /// <summary>The light's reach for glowing parts of <paramref name="radius"/> (field units).</summary>
    public static float RangeForSize(float radius) => Math.Clamp(GlowReach * radius, MinGlowRange, MaxRange);

    /// <summary>The least lit share times brightness (<see cref="Pixels.GlowTexels.Result"/>) a glowing part needs for a light:
    /// a door frame's few lit texels or a shop wall's thin trim give none.</summary>
    public const float MinGlow = 0.005f;
    /// <summary>A glowing object's light at its brightest channel (the lamps' is <see cref="Colour"/>'s 1.6).</summary>
    public const float GlowStrength = 1.6f;
    /// <summary>The saturation ((max - min) / max) below which a glow's light is the lamps' warm colour and above which it is
    /// fully its own (a grey window glow lights warm, a blue gem blue).</summary>
    public const float GreyBelow = 0.15f, OwnAbove = 0.5f;

    /// <summary>Whether a glowing part with these lit texels is lit enough for a light (<see cref="MinGlow"/>).</summary>
    public static bool Glows(Pixels.GlowTexels.Result lit) => lit.Share * MathF.Max(lit.R, MathF.Max(lit.G, lit.B)) >= MinGlow;

    /// <summary>The light colour of a glowing part from its lit texels, or null when too little of it is lit
    /// (<see cref="Glows"/>).</summary>
    public static float[] GlowColour(Pixels.GlowTexels.Result lit)
    {
        float max = MathF.Max(lit.R, MathF.Max(lit.G, lit.B)), min = MathF.Min(lit.R, MathF.Min(lit.G, lit.B));
        if (max <= 0f || !Glows(lit)) return null;
        float sat = (max - min) / max;
        float own = Math.Clamp((sat - GreyBelow) / (OwnAbove - GreyBelow), 0f, 1f);
        own = own * own * (3f - 2f * own);
        float warmMax = MathF.Max(Colour[0], MathF.Max(Colour[1], Colour[2]));
        var c = new float[3];
        Span<float> rgb = stackalloc float[] { lit.R, lit.G, lit.B };
        for (int k = 0; k < 3; k++)
            c[k] = GlowStrength * ((1f - own) * Colour[k] / warmMax + own * rgb[k] / max);
        return c;
    }

    /// <summary>How many night lamp lights <paramref name="set"/> can take.</summary>
    public static int CapFor(FieldLightSet set) => Math.Clamp(FieldLightSet.MaskBits - EffectReserve - set.Lights.Count, 0, Cap);

    /// <summary>Whether one of the field's own lights reaches the lamp head at <paramref name="head"/>, or lies within the
    /// lamp's own <paramref name="range"/>.</summary>
    public static bool HasOwnLight(FieldLightSet set, Vec3 head, float range = 0f)
    {
        foreach (var l in set.Lights)
            if (!l.Night && Distance(l.Position, head) < MathF.Max(l.Range, range)) return true;
        return false;
    }

    /// <summary>Adds the night lamp lights of <paramref name="lamps"/> (in xblock order) to <paramref name="set"/>, after its own
    /// lights; returns how many. Each starts at full dimmer; FieldLights scales it by the night share.</summary>
    public static int Add(FieldLightSet set, IReadOnlyList<Lamp> lamps)
    {
        if (set.NightLights != 0) throw new InvalidOperationException("night lamps already added");
        int cap = CapFor(set);
        if (cap == 0) return 0;
        foreach (var lamp in Spread(Free(set, lamps), cap))
        {
            set.Lights.Add(Light(lamp, set.Lights.Count));
            set.NightLights++;
        }
        return set.NightLights;
    }

    /// <summary>The lamps of <paramref name="lamps"/> (in xblock order) that get a light: those without one of the field's own
    /// (<see cref="HasOwnLight"/>).</summary>
    public static List<Lamp> Free(FieldLightSet set, IReadOnlyList<Lamp> lamps)
    {
        var free = new List<Lamp>();
        foreach (var l in lamps)
            if (!HasOwnLight(set, l.Head, l.Range)) free.Add(l);
        return free;
    }

    /// <summary>At most <paramref name="cap"/> of <paramref name="free"/>, picked spread out: farthest point first, each next
    /// lamp the one farthest from those picked (the first in order on a tie), from the first.</summary>
    public static List<Lamp> Spread(List<Lamp> free, int cap)
    {
        var picked = new List<Lamp>(Math.Min(cap, free.Count));
        if (free.Count == 0) return picked;
        var near = new float[free.Count];
        Array.Fill(near, float.MaxValue);
        int pick = 0;
        for (int n = 0; n < cap && n < free.Count; n++)
        {
            var lamp = free[pick];
            picked.Add(lamp);
            near[pick] = -1f;
            int next = -1;
            for (int i = 0; i < free.Count; i++)
            {
                if (near[i] < 0f) continue;
                near[i] = MathF.Min(near[i], Distance(free[i].Head, lamp.Head));
                if (next < 0 || near[i] > near[next]) next = i;
            }
            if (next < 0) break;
            pick = next;
        }
        return picked;
    }

    /// <summary>A lamp's light row in slot <paramref name="index"/>: a point light at its head, its colour at full dimmer, and
    /// the attenuation that falls to 1 / (1 + <see cref="Falloff"/>) at its reach.</summary>
    public static FieldLight Light(Lamp lamp, int index) => new()
    {
        Index = index, Night = true, Position = lamp.Head, Direction = new Vec3(1, 0, 0), Range = lamp.Range,
        Dimmer = 1f, Diffuse = (float[])(lamp.Colour ?? Colour).Clone(), Ambient = new float[3], Specular = new float[3],
        Constant = 1f, Linear = 0f, Quadratic = Falloff / (lamp.Range * lamp.Range), OuterCos = -1f, InnerCos = -1f, Exponent = 1f,
    };

    /// <summary>
    /// The path tracer's form (our own optional path traced mode): every lamp and glowing object without a field light of its
    /// own gets its light, up to <paramref name="cap"/> rather than <see cref="Cap"/> (the tracer samples its lights rather
    /// than looping over them per pixel, and has no light mask whose slots the effect lights need, but its light buffer has a
    /// size), from the same candidates, rule and light as the raster's, picked spread out as <see cref="Add"/> picks
    /// (<see cref="Spread"/>). A glowing object's glow map is lit by day as by night, so its light is too
    /// (<see cref="Lamp.DayLit"/>); a lamp's head lights only at night, so its light takes the night share as the raster's.
    /// </summary>
    public static List<Lamp> Traced(FieldLightSet set, IReadOnlyList<Lamp> lamps, int cap) => Spread(Free(set, lamps), cap);

    static float Distance(Vec3 a, Vec3 b)
    {
        float dx = (float)(a.X - b.X), dy = (float)(a.Y - b.Y), dz = (float)(a.Z - b.Z);
        return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}
