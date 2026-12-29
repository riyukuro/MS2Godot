namespace Ms2.Formats.Options;

/// <summary>The sun's map at one quality. The default value is the client's.</summary>
/// <param name="Square">The one square for all views, by its map at the client's texel; 0: as large as the view needs.</param>
/// <param name="SquareSide">The map of that square in texels a side, a power of two as every map of the engine.</param>
/// <param name="Shift">The other maps have half the client's texels a side, this many times over.</param>
public readonly record struct SunMapLevel(int Square, int SquareSide, int Shift)
{
    /// <summary>The map's side in texels for a square of this size, or for the fitted map of this side.</summary>
    public int MapSide(int full) => Square > 0 && full == Square ? SquareSide : full >> Shift;
    /// <summary>The map is the client's.</summary>
    public bool Full => Square == 0 && Shift == 0;
}

/// <summary>
/// The shadow rows of the graphics page, ours. The client has one list, "none", "simple" and "real time", for its shadowLevel
/// 0, 2 and 3. By its table (graphicoption.xml, the same rows in every data set) those are two things in one: whether the sun casts
/// (from 2 on, for "simple" too, whose houses and trees have the same shadow as "real time"), and whether characters have the round
/// shadow in place of their own (1 and 2). Ours asks them one by one: the list says how fine the sun's shadows are, the switch
/// under it is the round shadow. The stored shadowLevel keeps its values and what they look like, so the client's file stays the
/// client's; only how fine is a value of ours (<see cref="Key"/>), and High is the client's.
/// </summary>
public static class ShadowOptions
{
    /// <summary>How fine the sun's shadows are: a value of ours, shown by the client's list.</summary>
    public const string Key = "shadow_quality";
    public const int Low = 1, Medium = 2, High = 3;

    /// <summary>The client's list, and the switch of the round shadows under it.</summary>
    public const string List = "m_shadow", RoundKey = "round_shadows", RoundControl = "m_roundShadows";

    /// <summary>The list's entries: none, then the qualities by their number. The first is the client's word where its data has it.</summary>
    public static readonly string[] Labels = { "No shadows", "Shadows: Low", "Shadows: Medium", "Shadows: High" };
    public const string RoundLabel = "Simple round shadows under characters", Name = "Shadow quality";

    /// <summary>The hover text of the client's list, which had none.</summary>
    public static string ListTip => OptionTooltips.Of(Key);

    /// <summary>The sun casts at this shadowLevel (the table's mapObject row).</summary>
    public static bool SunCasts(int level) => level >= 2;
    /// <summary>Characters have the round shadow at this shadowLevel (the table's myPC, PC, monster and bossMonster rows).</summary>
    public static bool Round(int level) => level is 1 or 2;

    /// <summary>The list's entry for the stored values.</summary>
    public static int EntryOf(int level, int quality) => SunCasts(level) ? Clamp(quality) : 0;

    /// <summary>The shadowLevel of the two rows. <paramref name="stored"/> stays when it says the same: 4, which no list ever set, is
    /// 3 with round shadows under dropped items.</summary>
    public static int LevelOf(bool sun, bool round, int stored) =>
        SunCasts(stored) == sun && Round(stored) == round ? stored : sun ? round ? 2 : 3 : round ? 1 : 0;

    /// <summary>
    /// What a quality asks of the sun's map. High is the client's texel over all that the view shows. Medium shows the same on a map of
    /// half the side, which takes about half of what the shadow costs the graphics card. Low has one map of 512, over a square of 3000
    /// units that lies nearer the character than the client's 4000 and ends in a long soft border: the shape of a character's shadow
    /// is still seen, which the whole view on that map does not leave. A map of 8192 for the widest views, in place of the fitted
    /// one, costs four to five times as much as that and is in no quality. (tests/SunLevelCostCheck.cs measures them.)
    /// </summary>
    public static SunMapLevel MapOf(int quality) => quality switch
    {
        Low => new(1536, 512, 2),
        Medium => new(0, 0, 1),
        _ => default,
    };

    public static int Clamp(int quality) => quality is Low or Medium ? quality : High;

    /// <summary>The value a setting's text names; an unknown text gives High with <paramref name="known"/> false.</summary>
    public static int Parse(string text, out bool known)
    {
        known = true;
        switch (text?.Trim().ToLowerInvariant())
        {
            case null or "" or "high": return High;
            case "medium": return Medium;
            case "low": return Low;
        }
        known = false;
        return High;
    }

    public static string ConfigName(int quality) => quality switch { Low => "low", Medium => "medium", _ => "high" };
}
