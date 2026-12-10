using Ms2.Formats.Model;

namespace Ms2.Formats.World;

/// <summary>
/// The night point lights the day and night cycle (our own graphics option, <see cref="DayNight"/>) gives the lamps of a cycle
/// field that carry no light of their own: a small warm light at the lamp's head, dark by day and faded in with the night
/// (<see cref="DayNight.Glow"/>). The client has no night; the rule is our own:
/// <list type="bullet">
/// <item>A lamp is a placed map model <see cref="NightGlow.LampModel"/> names; one whose head lies within reach of one of
/// the field's own point or spot lights already has its light and gets none.</item>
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
    /// <summary>One lamp: its head (client space, Z up) and the light's reach there.</summary>
    public readonly record struct Lamp(Vec3 Head, float Range);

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

    /// <summary>How many night lamp lights <paramref name="set"/> can take.</summary>
    public static int CapFor(FieldLightSet set) => Math.Clamp(FieldLightSet.MaskBits - EffectReserve - set.Lights.Count, 0, Cap);

    /// <summary>Whether one of the field's own lights reaches the lamp head at <paramref name="head"/>.</summary>
    public static bool HasOwnLight(FieldLightSet set, Vec3 head)
    {
        foreach (var l in set.Lights)
            if (!l.Night && Distance(l.Position, head) < l.Range) return true;
        return false;
    }

    /// <summary>Adds the night lamp lights of <paramref name="lamps"/> (in xblock order) to <paramref name="set"/>, after its own
    /// lights; returns how many. Each starts at full dimmer; FieldLights scales it by the night share.</summary>
    public static int Add(FieldLightSet set, IReadOnlyList<Lamp> lamps)
    {
        if (set.NightLights != 0) throw new InvalidOperationException("night lamps already added");
        int cap = CapFor(set);
        var free = new List<Lamp>();
        foreach (var l in lamps)
            if (!HasOwnLight(set, l.Head)) free.Add(l);
        if (cap == 0 || free.Count == 0) return 0;
        // farthest point first: each next lamp the one farthest from those picked (the first in order on a tie)
        var near = new float[free.Count];
        Array.Fill(near, float.MaxValue);
        int pick = 0;
        for (int n = 0; n < cap && n < free.Count; n++)
        {
            var lamp = free[pick];
            set.Lights.Add(new FieldLight
            {
                Index = set.Lights.Count, Night = true, Position = lamp.Head, Direction = new Vec3(1, 0, 0), Range = lamp.Range,
                Dimmer = 1f, Diffuse = (float[])Colour.Clone(), Ambient = new float[3], Specular = new float[3],
                Constant = 1f, Linear = 0f, Quadratic = Falloff / (lamp.Range * lamp.Range), OuterCos = -1f, InnerCos = -1f, Exponent = 1f,
            });
            set.NightLights++;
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
        return set.NightLights;
    }

    static float Distance(Vec3 a, Vec3 b)
    {
        float dx = (float)(a.X - b.X), dy = (float)(a.Y - b.Y), dz = (float)(a.Z - b.Z);
        return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}
