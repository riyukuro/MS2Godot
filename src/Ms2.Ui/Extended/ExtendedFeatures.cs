using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Extended;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Extended;

/// <summary>What only a server of the extended dialect has (<see cref="Ms2.Net.ServerDialect.Extended"/>), each on or off by itself.</summary>
public enum ExtendedFeature
{
    /// <summary>The field rewards window and its menu entry.</summary>
    FieldRewards,
    /// <summary>The bag's own tabs for instruments and music scores.</summary>
    BagTabs,
    /// <summary>Charges given back to a recharge skill.</summary>
    SkillCharges,
    /// <summary>The wanted board: a talk to its npc opens the board's window.</summary>
    WantedBoard,
    /// <summary>The damage meters as the server counts them, with the window that takes a value apart.</summary>
    SnapshotMeter,
    /// <summary>The trophy window's button that takes every waiting reward in one send.</summary>
    ClaimAll,
    /// <summary>The guild member list's order by when a member was last in the game.</summary>
    GuildLastSeen,
    /// <summary>The salon's search of the looks by name, and the box that lets the figure's face rest in the fighting pose.</summary>
    SalonExtras,
    /// <summary>The chat lines that come translated, with the original in a link: shown on hover, or in place of the words.</summary>
    TranslatedChat,
}

/// <summary>
/// The one place that answers whether a feature of an extended server is on: the server has to be one, and the data has to have what the
/// feature needs. Shared code never asks for a feature by its name; it asks the hooks of this folder (<see cref="ExtendedMenu"/>,
/// <see cref="ExtendedBag"/>, <see cref="ExtendedSession"/>), which ask here.
/// </summary>
public sealed class ExtendedFeatures
{
    /// <summary>Whether the game connection is one to an extended server; null without a session.</summary>
    public Func<bool?> Connected = static () => null;
    /// <summary>Whether the login went to one. It differs from <see cref="Connected"/> only between two connections.</summary>
    public Func<bool> LoggedIn = static () => false;
    /// <summary>Whether the data has what the feature needs (<see cref="ExtendedData.Has"/>).</summary>
    public Func<ExtendedFeature, bool> Data = static _ => false;

    public bool On(ExtendedFeature feature) => Server(feature) && Data(feature);

    /// <summary>The server's half of the answer.</summary>
    public bool Server(ExtendedFeature feature) => feature switch
    {
        // a window or an entry of the data can be looked at without a server; a stock server has nothing to put in it
        ExtendedFeature.FieldRewards or ExtendedFeature.WantedBoard or ExtendedFeature.SnapshotMeter => Connected() != false,
        // the bag is filed by the login's dialect: it is read before the first field and kept over a server move
        ExtendedFeature.BagTabs => LoggedIn(),
        _ => Connected() == true,
    };
}

/// <summary>What of the features a data set has, looked up once.</summary>
public static class ExtendedData
{
    static readonly PackCache<bool[]> known = new();
    static readonly HashSet<string> MeterText = ["s_dps_type_rdps"];

    public static bool Has(PackSet packs, ExtendedFeature feature) => packs != null && known.GetValue(packs, Look)[(int)feature];

    static bool[] Look(PackSet packs)
    {
        var has = new bool[Enum.GetValues<ExtendedFeature>().Length];
        has[(int)ExtendedFeature.FieldRewards] = packs.Exists("Resource/Gfx", RewardDashboardDialogController.MovieName + ".gfx");
        has[(int)ExtendedFeature.BagTabs] = LobbyFeatures.LocaleOf(packs) == "NA";     // the item files that carry the global tab rule
        has[(int)ExtendedFeature.SkillCharges] = true;
        has[(int)ExtendedFeature.WantedBoard] = packs.Exists("Xml", WantedBoardTable.File) && packs.Exists("Resource/Gfx", WantedBoardDialogController.MovieName + ".gfx");
        has[(int)ExtendedFeature.SnapshotMeter] = packs.Exists("Xml", "string/en/stringcommon.xml")
            && new GameStrings(packs, "en").Table("stringcommon", "value", only: MeterText).Count > 0;      // the names of the values only that server counts
        has[(int)ExtendedFeature.ClaimAll] = true;
        has[(int)ExtendedFeature.GuildLastSeen] = true;
        has[(int)ExtendedFeature.SalonExtras] = true;
        has[(int)ExtendedFeature.TranslatedChat] = true;
        return has;
    }
}
