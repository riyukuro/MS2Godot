namespace Ms2.Formats.Options;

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

    /// <summary>The list's entries: none, then the qualities by their number.</summary>
    public static readonly string[] Labels = { "No shadows", "Shadows: Low", "Shadows: Medium", "Shadows: High" };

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

    /// <summary>The side of the sun's map: <paramref name="full"/> with the client's texel, or half of it.</summary>
    public static int MapSide(int quality, int full) => quality is Low or Medium ? full / 2 : full;
    /// <summary>Whether the shadowed square grows to all ground in the picture. At low quality it keeps the client's size and fades out
    /// at its border.</summary>
    public static bool CoversView(int quality) => quality != Low;

    static int Clamp(int quality) => quality is Low or Medium ? quality : High;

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
