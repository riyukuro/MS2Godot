using Ms2.Ui.Hud;

namespace Ms2.Ui.Extended;

/// <summary>A game menu entry no stock client has: the name the data's table/gamemenu.xml gives it, its definition, and the movie its window
/// needs (null: none). <paramref name="Feature"/> is null for an entry whose window every client has: it follows the data alone.</summary>
public sealed record ExtendedMenuEntry(ExtendedFeature? Feature, string XmlName, GameMenuDef Def, string Movie = null);

/// <summary>
/// The game menu entries of an extended server. Its data names them and brings their icons and texts; <see cref="GameMenuTable"/> takes one
/// only when the table names it, so stock data keeps the stock list, and every menu shows one with a feature only while that is on.
/// </summary>
public static class ExtendedMenu
{
    /// <summary>The entries' <see cref="GameMenuDef.EnabledBy"/>: the menus ask <see cref="Shown"/>.</summary>
    public const string EnabledBy = "ExtendedMenu";
    public const int FieldRewardsId = 900, FishingBookId = 901;
    /// <summary>The field rewards window toggled; it has no dialog id of its own here.</summary>
    public const string ToggleFieldRewards = "ToggleFieldRewards";

    public static readonly IReadOnlyList<ExtendedMenuEntry> Entries =
    [
        new(ExtendedFeature.FieldRewards, "FieldRewards", new(FieldRewardsId, "fieldrewards", "$s_gamemenu_btn_fieldrewards", "s_tooltip_gamemenu_fieldrewards", "",
            0, 0, 0, Action: ToggleFieldRewards, EnabledBy: EnabledBy), RewardDashboardDialogController.MovieName),
        new(null, "FishingBook", new(FishingBookId, "fishingbook", "$s_fishingbook_title", "s_tooltip_gamemenu_fishingbook", "",
            0, 0x4ee6, 0)),
    ];

    /// <summary>The actions the entries bring, which the HUD answers.</summary>
    public static IEnumerable<string> Actions => Entries.Select(static e => e.Def.Action).Where(static a => a != null);

    public static ExtendedMenuEntry Find(int id)
    {
        foreach (var e in Entries) if (e.Def.Id == id) return e;
        return null;
    }

    public static ExtendedMenuEntry Find(string xmlName)
    {
        foreach (var e in Entries) if (e.XmlName == xmlName) return e;
        return null;
    }

    /// <summary>Whether a menu shows the entry now; true for one that is not of this list.</summary>
    public static bool Shown(ExtendedMenuEntry entry, ExtendedFeatures features) => entry?.Feature is not { } feature || features.On(feature);
}
