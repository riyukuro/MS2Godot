using System;
using System.Linq;
using System.Numerics;

namespace Ms2.Formats.World;

/// <summary>
/// Our own day and night cycle, a graphics option with no client counterpart: the client keeps each field's lights as the
/// mapxblock and the server set them, and nothing in it reads the MS2TimeAmbSetting mixin's dayVisibleTiming,
/// nightVisibleTiming, dayAmb or nightAmb (only its timeShowEnabled, as a sound skip, <see cref="EnvironmentSounds"/>).
/// Every field's time comes from the UTC clock over one <see cref="CycleSeconds"/> cycle, so all players see the same hour.
/// The driver sets light, fog and sky values only; it knows nothing of the renderer.
/// </summary>
public static class DayNight
{
    /// <summary>One day and night in real seconds (2 hours).</summary>
    public const double CycleSeconds = 7200;

    /// <summary>The steps of one cycle the driver applies (3.5 s each): a value changes only when the step does.</summary>
    public const int Steps = 2048;

    /// <summary>The time of day of <paramref name="utc"/>, 0 midnight, 0.25 dawn, 0.5 noon, 0.75 dusk.</summary>
    public static double TimeOfDay(DateTime utc)
    {
        double s = (utc.Ticks - DateTime.UnixEpoch.Ticks) / (double)TimeSpan.TicksPerSecond;
        double t = s % CycleSeconds / CycleSeconds;
        return t < 0 ? t + 1 : t;
    }

    /// <summary>The step of <paramref name="timeOfDay"/>, 0 to <see cref="Steps"/> - 1.</summary>
    public static int Step(double timeOfDay) => Math.Clamp((int)(timeOfDay * Steps), 0, Steps - 1);

    /// <summary>The time of day a step stands for (its start).</summary>
    public static double TimeOfStep(int step) => step / (double)Steps;

    /// <summary>A forced time of day ("0.5" noon, "0.75" dusk), or null when the text is no number in 0..1.</summary>
    public static double? Forced(string text) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var t)
        && t >= 0 && t <= 1 ? t % 1 : null;

    // The night, dusk and moon targets as multipliers of the field's own colours (linear, per channel). The dusk warms the
    // sun more than the ambient, and its ambient keeps blue near green, so dawn reads warm, not mauve. The night's own
    // values are a <see cref="NightLook"/>, by the night brightness option.
    static readonly Vector3 DuskAmbient = new(0.96f, 0.82f, 0.78f);
    static readonly Vector3 DuskSun = new(1.00f, 0.58f, 0.34f);
    static readonly Vector3 DuskSky = new(1.00f, 0.60f, 0.46f);

    /// <summary>The night's own values: the ambient, moon and sky multipliers at midnight, the moon's share of the sun's
    /// dimmer, how far the night takes the field's colours towards grey before the tint (0 none, 1 grey), and the most the
    /// fill for the missing moonlight adds to the ambient (<see cref="MoonFill"/>).</summary>
    public readonly record struct NightLook(Vector3 Ambient, Vector3 Moon, Vector3 Sky, float MoonStrength, float Desaturate, float Fill)
    {
        public static NightLook Lerp(in NightLook a, in NightLook b, float t) => new(
            Vector3.Lerp(a.Ambient, b.Ambient, t), Vector3.Lerp(a.Moon, b.Moon, t), Vector3.Lerp(a.Sky, b.Sky, t),
            a.MoonStrength + (b.MoonStrength - a.MoonStrength) * t, a.Desaturate + (b.Desaturate - a.Desaturate) * t,
            a.Fill + (b.Fill - a.Fill) * t);
    }

    /// <summary>The night brightness option's range and default (the [render] night_brightness setting).</summary>
    public const int DarkestNight = 0, BrightestNight = 100, DefaultBrightness = 50;

    /// <summary>Brightness 0: the night colours the cycle had before the option (midnight a quarter to a third of noon). The
    /// cycle around them is today's (the luma floor, the moon fill, the hand rows), so 0 is darker, not the old night exactly.</summary>
    public static readonly NightLook DarkNight = new(new(0.44f, 0.50f, 0.76f), new(0.55f, 0.66f, 1.00f), new(0.10f, 0.13f, 0.28f), 0.30f, 0.35f, 0.25f);

    /// <summary>The default (brightness 50), tuned on Tria, Ellinia and Kerning (midnight about 55% of the noon brightness),
    /// checked on Lith Harbor, Rudelhi, Kritias and Nazkar. It reads from colour, not darkness: the ambient turns blue (its
    /// blue over one, which costs next to no brightness) and only a little darker, and the moon is a cool key that keeps
    /// the shadows, so the scene keeps its contrast; the lamps stand out warm against it.</summary>
    public static readonly NightLook DefaultNight = new(new(0.84f, 0.98f, 1.46f), new(0.60f, 0.72f, 1.00f), new(0.36f, 0.42f, 0.70f), 0.82f, 0.25f, 0.45f);

    /// <summary>Brightness 100: the brightest night that still reads as night (a full moon: blue, starry, lamps lit). Its
    /// ambient stays under the noon's by luma (<see cref="Ambient"/> floors every hour at the night's), so the extra light
    /// is the moon's key, the sky's and a little less grey.</summary>
    public static readonly NightLook BrightNight = new(new(0.84f, 0.98f, 1.52f), new(0.66f, 0.78f, 1.00f), new(0.50f, 0.56f, 0.84f), 1.00f, 0.15f, 0.50f);

    /// <summary>The night at a brightness (clamped to 0..100): 0 <see cref="DarkNight"/>, 50 <see cref="DefaultNight"/>,
    /// 100 <see cref="BrightNight"/>, straight between.</summary>
    public static NightLook Look(int brightness)
    {
        int b = Math.Clamp(brightness, DarkestNight, BrightestNight);
        return b <= DefaultBrightness
            ? NightLook.Lerp(DarkNight, DefaultNight, (b - DarkestNight) / (float)(DefaultBrightness - DarkestNight))
            : NightLook.Lerp(DefaultNight, BrightNight, (b - DefaultBrightness) / (float)(BrightestNight - DefaultBrightness));
    }

    /// <summary>The stored night brightness: a whole number 0..100 (out of range clamped, a fraction rounded); anything else,
    /// or nothing, is the default.</summary>
    public static int ParseBrightness(string text) =>
        double.TryParse(text?.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)
        && double.IsFinite(v)
            ? (int)Math.Clamp(Math.Round(v, MidpointRounding.AwayFromZero), DarkestNight, BrightestNight)
            : DefaultBrightness;

    /// <summary>The night brightness as stored (<see cref="ParseBrightness"/> reads it back).</summary>
    public static string FormatBrightness(int brightness) =>
        Math.Clamp(brightness, DarkestNight, BrightestNight).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The field's point and spot lights at full night, times their own dimmer.</summary>
    public const float NightLampBoost = 1.6f;
    /// <summary>The sun's swing either side of the field's own direction over a half cycle, and its lowest elevation.</summary>
    const float SwingDeg = 70f, LowestDeg = 8f, MoonPeakDeg = 50f;
    /// <summary>The moon's swing either side of the view's facing (<see cref="Direction"/>): it crosses the backdrop's sky in
    /// front of the camera, where its disc can be seen.</summary>
    const float MoonSwingDeg = 25f;
    /// <summary>The moon's lowest and highest elevation (degrees).</summary>
    public const float MoonLowDeg = LowestDeg, MoonHighDeg = MoonPeakDeg;
    /// <summary>The sun heights (sine of the cycle angle) over which the day turns into the night, the twilight colours
    /// fade, and the sun's (or the moon's) dimmer rises from the horizon: the low sun stays strong, so the dusk keeps its
    /// long warm shadows, and fades only just above the horizon where it turns into the moon.</summary>
    const float Edge = 0.3f, TwilightEdge = 0.45f, SunEdge = 0.12f;

    /// <summary>The blend at one time of day: <see cref="Day"/> 1 full day, 0 full night; <see cref="Twilight"/> 1 at sunrise
    /// and sunset; <see cref="SunStrength"/> the directional light's dimmer share, 0 at the horizon where the sun turns into
    /// the moon so the direction swap shows no shadow jump.</summary>
    public readonly struct State
    {
        public readonly float Day, Twilight, SunStrength;
        public readonly bool Moon;
        /// <summary>The share of the half cycle the light has crossed (0 rising, 0.5 highest, 1 setting).</summary>
        public readonly float Arc;
        /// <summary>The sun's height, the sine of the cycle angle: 1 noon, -1 midnight, 0 at the swap.</summary>
        public readonly float Height;

        /// <summary>The night's own values, by the night brightness.</summary>
        public readonly NightLook Look;

        public State(float day, float twilight, float sunStrength, bool moon, float arc, float height, in NightLook look)
        { Day = day; Twilight = twilight; SunStrength = sunStrength; Moon = moon; Arc = arc; Height = height; Look = look; }

        /// <summary>The field's own look: noon.</summary>
        public static State Noon => At(0.5);

        public float Night => 1f - Day;
    }

    /// <summary>The blend at <paramref name="timeOfDay"/>, with the night at <paramref name="brightness"/> (0..100).</summary>
    public static State At(double timeOfDay, int brightness = DefaultBrightness) => At(timeOfDay, Look(brightness));

    /// <summary>The blend at <paramref name="timeOfDay"/>, with the night's own values <paramref name="look"/>.</summary>
    public static State At(double timeOfDay, in NightLook look)
    {
        double t = timeOfDay - Math.Floor(timeOfDay);
        float h = (float)Math.Sin(2 * Math.PI * (t - 0.25));   // 1 noon, -1 midnight, 0 dawn and dusk
        float day = SmoothStep(-Edge, Edge, h);
        float twilight = 1f - SmoothStep(0f, TwilightEdge, MathF.Abs(h));
        bool moon = h < 0;
        float strength = moon ? look.MoonStrength * SmoothStep(0f, SunEdge, -h) : SmoothStep(0f, SunEdge, h);
        double half = moon ? (t + 0.25) % 1 : t - 0.25;   // dusk .. dawn, or dawn .. dusk, as 0 .. 0.5
        return new State(day, twilight, strength, moon, (float)(half * 2), h, look);
    }

    /// <summary>The ambient colour multiplier (ambient light, the sun's ambient term, the Godot environment's ambient), with
    /// the field's <paramref name="night"/> (<see cref="DayNightFields.Night"/>) scaling the night's light. The night's blue
    /// over one fades out through the twilight, so dawn and dusk read warm; never dimmer (by luma) than the night's own (the
    /// dusk tint fades after the day, and would take the ambient under it); plus <see cref="MoonFill"/>; and never brighter
    /// (by luma) than noon's, one, while the sun is up: the fill is full at the horizon swap, so dusk and dawn would light the
    /// shadowed ground more than noon. Under the moon the cap rises from one at the swap to one plus the fill past the edge,
    /// so the ambient stays continuous and the low moon's hour keeps its fill (its key lands flat, Kritias).</summary>
    public static Vector3 Ambient(in State s, float night = 1f)
    {
        var n = s.Look.Ambient * night;
        var capped = Vector3.Min(n, Vector3.One);
        var a = Vector3.Lerp(capped + (n - capped) * (1f - s.Twilight), Vector3.One, s.Day)
              * Vector3.Lerp(Vector3.One, DuskAmbient, s.Twilight);
        float la = Luma(a), ln = Luma(n);
        if (la < ln) a *= ln / la;
        a *= 1f + MoonFill(s);
        float l = Luma(a), cap = s.Moon ? 1f + s.Look.Fill * SmoothStep(0f, Edge, -s.Height) : 1f;
        return l > cap ? a * (cap / l) : a;
    }

    /// <summary>The brightness of a linear colour (Rec. 709 weights).</summary>
    public static float Luma(Vector3 c) => 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;

    /// <summary>The fill for the moonlight the ground misses: the low moon lights open ground less than the high one (the
    /// sine of its elevation), and around the swap at the horizon the key fades out altogether, so the hour after sunset (and
    /// the sunset itself, under the bright moon) fell below the midnight (Kritias, Aurora Lake, Tria). The ambient takes back
    /// the share of the midnight moon's light the ground misses, times the look's <see cref="NightLook.Fill"/>: full at the swap, zero by day
    /// (the sun's dimmer full) and at midnight.</summary>
    public static float MoonFill(in State s)
    {
        // the key's share over the day and night edge (wider than the dimmer's, so the fill moves slowly): zero at the swap,
        // one past the edge; the moon's times its elevation's
        float share = SmoothStep(0f, Edge, MathF.Abs(s.Height));
        if (s.Moon)
        {
            float arc = Math.Clamp(s.Arc, 0f, 1f);
            float elev = Deg(LowestDeg) + (Deg(MoonPeakDeg) - Deg(LowestDeg)) * MathF.Sin(MathF.PI * arc);
            share *= MathF.Sin(elev) / MathF.Sin(Deg(MoonPeakDeg));
        }
        return s.Look.Fill * Math.Clamp(1f - share, 0f, 1f);
    }

    /// <summary>The sun's colour multiplier, its dimmer share folded in; the moon's times the field's <paramref name="night"/>.</summary>
    public static Vector3 Sun(in State s, float night = 1f) =>
        s.Moon ? s.Look.Moon * (s.SunStrength * night) : Vector3.Lerp(Vector3.One, DuskSun, s.Twilight) * s.SunStrength;

    /// <summary>The fog, clear and backdrop colour multiplier, never below the night's own.</summary>
    public static Vector3 Sky(in State s) =>
        Vector3.Max(Vector3.Lerp(s.Look.Sky, Vector3.One, s.Day) * Vector3.Lerp(Vector3.One, DuskSky, s.Twilight), s.Look.Sky);

    /// <summary>The environment map highlight's tone where no light scales it (field_lit ms2_env_tone: glass and painted
    /// highlights on per-vertex lit and unlit copies, which the client adds at full whatever the light): the sky's multiplier,
    /// as the map pictures the sky, so it dims and warms with the backdrop and the fog. One at noon.</summary>
    public static Vector3 EnvTone(in State s) => Sky(s);

    /// <summary>The lamp parts' night glow share (World.NightGlow) and the night lamp lights' dimmer (World.NightLamps): none
    /// by day, full at night, rising through dusk.</summary>
    public static float Glow(in State s) => s.Night;

    /// <summary>The own character's night light (our addition, not the client's: the game's Field.DayNight and FieldLights.SetOwnLight):
    /// its dimmer, none by day, rising through dusk with the night share.</summary>
    public static float OwnLight(in State s) => s.Night;

    /// <summary>The own character's night light: a soft warm white (linear rgb, diffuse only), this far above the character's
    /// feet, reaching this far (field units), fading to none at the reach.</summary>
    public static readonly Vector3 OwnLightColour = new(0.30f, 0.28f, 0.24f);
    public const float OwnLightHeight = 160f, OwnLightReach = 420f;

    /// <summary>The backdrop's star layer (game/shaders/backdrop_stars.gdshader): none until the night share passes one half,
    /// full at midnight, so the stars come out after the sky has darkened.</summary>
    public static float Stars(in State s) => SmoothStep(0.5f, 1f, s.Night);

    /// <summary>The moon disc's strength on the backdrop (FieldBackdrop.Moon): 0 by day, faded in with the night and with the
    /// moonlight's own dimmer, so it rises and sets as the light does.</summary>
    public static float MoonDisc(in State s) =>
        s.Moon ? SmoothStep(0.3f, 0.8f, s.Night) * Math.Clamp(s.SunStrength / s.Look.MoonStrength, 0f, 1f) : 0f;

    /// <summary>The field's point and spot lights' dimmer multiplier.</summary>
    public static float Lamps(in State s) => 1f + (NightLampBoost - 1f) * s.Night;

    /// <summary><paramref name="colour"/> (linear rgb) at the blend: greyed by the night, then times <paramref name="mul"/>.
    /// At noon (the multiplier one, no night) it is the colour itself.</summary>
    public static Vector3 Apply(Vector3 colour, Vector3 mul, in State s)
    {
        float grey = s.Night * s.Look.Desaturate;
        if (grey > 0f)
        {
            float l = 0.2126f * colour.X + 0.7152f * colour.Y + 0.0722f * colour.Z;
            colour = Vector3.Lerp(colour, new Vector3(l), grey);
        }
        return colour * mul;
    }

    /// <summary>Whether a colour is the field's own as near as the server's bytes carry it (a field property colour is a byte
    /// per channel): every channel within 1/255.</summary>
    public static bool SameColour(Vector3 a, Vector3 own)
    {
        const float Byte = 1f / 255f + 1e-5f;
        var d = Vector3.Abs(a - own);
        return d.X <= Byte && d.Y <= Byte && d.Z <= Byte;
    }

    /// <summary>
    /// The direction the light shines (Godot space, Y up, unit) at the blend, from the field's own sun direction: the light
    /// swings <see cref="SwingDeg"/> about the vertical either side of the field's azimuth over its half cycle, with its
    /// elevation rising from <see cref="LowestDeg"/> (or the field's own, when that is lower) to the field's own and back, so
    /// noon is the field's own direction; the moon rises from <see cref="LowestDeg"/> to <see cref="MoonPeakDeg"/>. With a
    /// <paramref name="viewAzimuth"/> (the field camera's default facing, Atan2(z, x) of its forward vector) the moon swings
    /// <see cref="MoonSwingDeg"/> either side of it instead, so it hangs in the sky in front of the camera, where its disc is
    /// drawn on the backdrop, and its shadows fall towards the viewer.
    /// </summary>
    public static Vector3 Direction(Vector3 fieldDir, in State s, float viewAzimuth = float.NaN)
    {
        var to = -Vector3.Normalize(fieldDir);   // towards the light
        float elev0 = MathF.Asin(Math.Clamp(to.Y, -1f, 1f));
        bool view = s.Moon && !float.IsNaN(viewAzimuth);
        float az0 = view ? viewAzimuth : MathF.Atan2(to.Z, to.X);
        float low = s.Moon ? Deg(LowestDeg) : MathF.Min(Deg(LowestDeg), elev0);
        float peak = s.Moon ? Deg(MoonPeakDeg) : elev0;
        float arc = Math.Clamp(s.Arc, 0f, 1f);
        float elev = low + (peak - low) * MathF.Sin(MathF.PI * arc);
        float az = az0 + Deg(view ? MoonSwingDeg : SwingDeg) * (2f * arc - 1f);
        float c = MathF.Cos(elev);
        return Vector3.Normalize(-new Vector3(c * MathF.Cos(az), MathF.Sin(elev), c * MathF.Sin(az)));
    }

    /// <summary>The moon disc's height in the backdrop picture (its v, 0 top, 1 bottom) at its lowest and highest elevation:
    /// the picture is no sky dome, so the moon's elevation maps onto the band of it the follow camera shows over the scene,
    /// and the disc slides up and down with the picture as the camera pitches.</summary>
    public const float MoonLowV = 0.55f, MoonHighV = 0.36f;

    /// <summary>The moon disc's picture v for a moon at <paramref name="elevation"/> (radians).</summary>
    public static float MoonPictureV(float elevation)
    {
        float k = Math.Clamp((elevation - Deg(LowestDeg)) / (Deg(MoonPeakDeg) - Deg(LowestDeg)), 0f, 1f);
        return MoonLowV + (MoonHighV - MoonLowV) * k;
    }

    /// <summary>The moon disc's place across the screen (0 left edge, 1 right) for the direction <paramref name="towards"/> the
    /// moon, seen by a camera with these <paramref name="right"/> and <paramref name="forward"/> vectors and this tangent of
    /// its half horizontal field of view; false when the moon is beside or behind the camera.</summary>
    public static bool MoonScreenX(Vector3 towards, Vector3 right, Vector3 forward, float tanHalfFovX, out float x)
    {
        var fh = new Vector3(forward.X, 0f, forward.Z);
        var rh = new Vector3(right.X, 0f, right.Z);
        x = 0f;
        if (fh.LengthSquared() < 1e-8f || rh.LengthSquared() < 1e-8f || tanHalfFovX <= 0f) return false;
        // the camera's level facing and right (a pitched camera's forward is shorter than one when made level)
        fh = Vector3.Normalize(fh); rh = Vector3.Normalize(rh);
        var th = new Vector3(towards.X, 0f, towards.Z);
        float z = Vector3.Dot(th, fh), r = Vector3.Dot(th, rh);
        if (z <= 1e-4f) return false;
        x = 0.5f + 0.5f * (r / z) / tanHalfFovX;
        return true;
    }

    static float Deg(float d) => d * MathF.PI / 180f;

    static float SmoothStep(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}

/// <summary>
/// Which fields the day and night cycle runs on: the outdoor towns and fields of the five home continents. A field of the
/// 02xxxxxx world range (the quest, cutscene, guild, wedding and other instanced families have their own ranges), of
/// continent 101 to 105 (not the shadow world, 202), of map type 1, 2 or 4 (town and quest field, life, field; not the home,
/// dungeon, pocket realm, event, pvp, Alikar, shadow, shelter, arcade or survival types), whose bgDay backdrop is an open sky
/// (not the indoor, cave, night, dark or shadow world pictures, nor none), minus the <see cref="Misfits"/>.
/// KMS2: 221 of 1285 fields, GMS2: 214 of 1574 (DayNightTests). The <see cref="Table"/> holds the hand rows: the misfits the
/// rule takes but the cycle must skip, and the fields whose night needs its own strength.
/// </summary>
public static class DayNightFields
{
    /// <summary>One field's own row: <see cref="Night"/> 0 the cycle is off there, else the night's light (the night ambient
    /// and the moon) times it. <see cref="Reason"/> says why, in one line.</summary>
    public readonly record struct Tuning(int Field, float Night, string Reason)
    {
        public bool Off => Night == 0f;
    }

    /// <summary>The hand rows, by field id. Only for fields no rule covers.</summary>
    public static readonly Tuning[] Table =
    {
        new(2000127, 0f, "an interior with a sky picture through its windows"),
        new(2000144, 0f, "a boss room"),
        new(2000203, 0f, "an interior with a sky picture through its windows"),
        new(2000001, 0.8f, "Tria: the white stone plaza and its painted light stay pale at night"),
        new(2000062, 0.8f, "Lith Harbor: white stone streets and quays stay pale at night, brighter than Tria before its row"),
        new(2010002, 0.8f, "Ludari: the pale sandstone squares stay as bright at night as Lith Harbor"),
        new(2000100, 0.8f, "Kerning City: its street lamps light the streets, so the moon and the night ambient are kept lower"),
    };

    /// <summary>Fields the rule takes that are not outdoors (the table's off rows).</summary>
    public static readonly int[] Misfits = Array.FindAll(Table, t => t.Off).Select(t => t.Field).ToArray();

    /// <summary>The field's night strength (<see cref="DayNight.Ambient"/>, <see cref="DayNight.Sun"/>): its row's, else 1.</summary>
    public static float Night(int fieldId)
    {
        foreach (var t in Table)
            if (t.Field == fieldId) return t.Off ? 1f : t.Night;
        return 1f;
    }

    /// <summary>Whether the cycle runs on the field (<paramref name="bgDay"/>: the mapxblock clientProperty bgDay).</summary>
    public static bool Applies(FieldData fd, string bgDay) =>
        fd != null && Applies(fd.Id, fd.ContinentCode, fd.MapType, bgDay);

    public static bool Applies(int fieldId, int continent, int mapType, string bgDay) =>
        fieldId / 1_000_000 == 2 && continent is >= 101 and <= 105 && mapType is 1 or 2 or 4
        && OpenSky(bgDay) && Array.IndexOf(Misfits, fieldId) < 0;

    /// <summary>Whether a bgDay value names an open sky picture (the first of a comma separated list).</summary>
    public static bool OpenSky(string bgDay)
    {
        if (string.IsNullOrWhiteSpace(bgDay)) return false;
        var first = bgDay.Split(',')[0].Trim();
        if (first.Length == 0) return false;
        if (first.StartsWith("SW_", StringComparison.OrdinalIgnoreCase)) return false;
        foreach (var w in NotSky)
            if (first.Contains(w, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    static readonly string[] NotSky = { "indoor", "cave", "night", "dark" };
}
