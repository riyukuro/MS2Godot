namespace Ms2.Formats.World;

/// <summary>When a timeShowEnabled effect model shows under the day and night cycle (<see cref="TimeShow"/>).</summary>
public enum TimeShowKind
{
    /// <summary>Shown at every hour (smoke, torches, water, fish, leaves).</summary>
    Always,
    /// <summary>Shown only at night (fireflies, the milky way).</summary>
    Night,
    /// <summary>Shown only by day (sun shafts, rainbows, butterflies, heat shimmer).</summary>
    Day,
}

/// <summary>
/// The effect models whose flat sets timeShowEnabled (the MS2TimeShowSetting mixin) under the day and night cycle (our own
/// graphics option, <see cref="DayNight"/>). The client never reads timeShowEnabled, dayVisibleTiming or nightVisibleTiming to
/// draw (only the sound skip, <see cref="EnvironmentSounds"/>), so with the option off they all show as today. The flag alone
/// is no night sign: the 48 flats that set it are fireflies and the milky way, but also sun shafts, rainbows and butterflies,
/// and smoke, torches and water that belong to every hour; every placement keeps the flat's timings (both 0, the one
/// firefly flat's nightVisibleTiming 0.7 aside, a flat no field places with the flag on), and none of them sets dayAmb or
/// nightAmb (KMS and GMS2 alike), so the data holds no night colour or hour to take over. So the kind comes from the
/// flat's name (<see cref="Kind"/>), and with the option on a night kind shows only once the night share reaches
/// <see cref="Threshold"/>, a day kind only below it.
/// </summary>
public static class TimeShow
{
    /// <summary>The night share (<see cref="DayNight.State.Night"/>) at which the night kinds show and the day kinds hide.</summary>
    public const float Threshold = 0.5f;

    static readonly string[] NightNames = { "firefly", "firfly", "milkyway" };
    static readonly string[] DayNames = { "sunlight", "sunline", "rainbow", "butterfly", "shimmer" };

    /// <summary>Whether the entity's model sets timeShowEnabled.</summary>
    public static bool Enabled(FieldEntity e) => e.Bool(EnvironmentSounds.TimeShow);

    /// <summary>The kind of a timeShowEnabled flat, by its name.</summary>
    public static TimeShowKind Kind(string flatName)
    {
        if (string.IsNullOrEmpty(flatName)) return TimeShowKind.Always;
        foreach (var n in NightNames)
            if (flatName.Contains(n, StringComparison.OrdinalIgnoreCase)) return TimeShowKind.Night;
        foreach (var n in DayNames)
            if (flatName.Contains(n, StringComparison.OrdinalIgnoreCase)) return TimeShowKind.Day;
        return TimeShowKind.Always;
    }

    /// <summary>The kind of <paramref name="e"/>: <see cref="TimeShowKind.Always"/> unless its model sets timeShowEnabled.</summary>
    public static TimeShowKind Kind(FieldEntity e) => Enabled(e) ? Kind(e.Flat?.Name ?? e.ModelName) : TimeShowKind.Always;

    /// <summary>Whether a <paramref name="kind"/> shows at night share <paramref name="night"/>.</summary>
    public static bool Shown(TimeShowKind kind, float night) => kind switch
    {
        TimeShowKind.Night => night >= Threshold,
        TimeShowKind.Day => night < Threshold,
        _ => true,
    };
}
