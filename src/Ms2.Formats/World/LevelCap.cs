using Ms2.Formats.Pack;
using Ms2.Formats.Text;

namespace Ms2.Formats.World;

/// <summary>
/// CFeatureManager::GetLevelCap (@0x14036db20, featuremanager.cpp:948; the global client has the same ladder): the highest level a
/// character reaches, by the highest ExtendLevel feature that is on, 50 without one.
/// DEPARTURE: the client never reads constants.xml's characterMaxLevel. The official files have it as a leftover (the global ones
/// say 60 for their region while the ladder is at 99) beside a row for the whole game that says 99; a server's newer game files
/// say 40 in every row, a cap the ladder cannot express. So the cap is held to the highest characterMaxLevel any row gives:
/// 99 with the official global files and no limit with the Korean ones, which have no such row.
/// </summary>
public static class LevelCap
{
    /// <summary>The cap without game data: the ladder's top.</summary>
    public const int Highest = 99;

    static readonly (string Feature, int Level)[] ladder =
    {
        ("ExtendLevel99", 99), ("ExtendLevel90", 90), ("ExtendLevel80", 80), ("ExtendLevel70", 70),
        ("ExtendLevel65", 65), ("ExtendLevel60", 60), ("ExtendLevel55", 55),
    };

    public static int Of(PackSet packs)
    {
        if (packs == null || !packs.Exists("Xml", "table/feature.xml")) return Highest;
        int most = !packs.Exists("Xml", "table/constants.xml") ? 0
            : MostOf(XmlRows.Elements(packs, "Xml", "table/constants.xml", "v").Where(v => v["key"] == "characterMaxLevel").Select(v => v["value"]));
        return Of(f => Ms2.Ui.LobbyFeatures.IsEnabled(packs, f), most);
    }

    /// <summary>The highest number of the rows, 0 when none gives one.</summary>
    public static int MostOf(IEnumerable<string> rows) => rows.Select(v => (int)ArgumentFormat.Atof(v ?? "")).DefaultIfEmpty(0).Max();

    /// <summary>The ladder's cap, held to <paramref name="most"/> when that is above 0.</summary>
    public static int Of(Func<string, bool> featureOn, int most)
    {
        int cap = 50;
        foreach (var (feature, level) in ladder)
            if (featureOn(feature)) { cap = level; break; }
        return most > 0 ? Math.Min(cap, most) : cap;
    }
}
