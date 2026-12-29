using Ms2.Formats.World;
using Ms2.Net.Extended;

namespace Ms2.Ui.Extended;

/// <summary>The bag's side of <see cref="ExtendedTabs"/>: the two tabs' buttons, texts and pictures.</summary>
public static class ExtendedBag
{
    /// <summary>The buttons right after the life tab (its client's tab list hook, @0x180016fd0 of its client DLL).</summary>
    public static readonly IReadOnlyList<(string Name, int Tab)> Buttons = [("instrument", ExtendedTabs.Instrument), ("score", ExtendedTabs.Score)];

    /// <summary>The frames of the menu's pictures the phone bag shows for them.</summary>
    public static readonly (int Tab, int Frame)[] Pictures = [(ExtendedTabs.Instrument, 460), (ExtendedTabs.Score, 299)];

    /// <summary>The label of a button on data without that server's strings; null for a stock tab.</summary>
    public static string PlainLabel(string name) => name switch
    {
        "instrument" => OwnWords.Of("Instruments"),
        "score" => OwnWords.Of("Music Scores"),
        _ => null,
    };

    /// <summary>The tab's name in a sentence (its client's hook of GetInventoryTabName, @0x180016750 of its client DLL); null for a stock tab.</summary>
    public static string TabName(GameTables t, int tab)
    {
        foreach (var (name, own) in Buttons) if (own == tab) return t.Common("s_inventory_tab_" + name) ?? PlainLabel(name);
        return null;
    }

    /// <summary>The login's server files the bag under tabs of its own, for an item table that has no session.</summary>
    public static bool MoreTabs(Ms2.Formats.Pack.PackSet packs) =>
        Ms2.Net.ServerDialects.Current == Ms2.Net.ServerDialect.Extended && ExtendedData.Has(packs, ExtendedFeature.BagTabs);
}
