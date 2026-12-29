using Ms2.Formats.Pack;
using Ms2.Ui.Extended;
using Ms2Godot.Net;

namespace Ms2Godot.Ui;

/// <summary>The game's one <see cref="ExtendedFeatures"/>, over the session's connection and the data folder in use.</summary>
public static class ExtendedHost
{
    public static readonly ExtendedFeatures Features = new()
    {
        Connected = static () => LiveSession.Instance?.ExtendedServer,
        LoggedIn = static () => Ms2.Net.ServerDialects.Current == Ms2.Net.ServerDialect.Extended,
        Data = static f => ExtendedData.Has(PackSet.Shared(Settings.DataDir), f),
    };

    /// <summary>The bag has that server's own tabs (<see cref="ExtendedBag"/>).</summary>
    public static bool MoreTabs => Features.On(ExtendedFeature.BagTabs);

    /// <summary>Whether a menu shows the entry now; true for an entry every client has.</summary>
    public static bool MenuShows(int id) => ExtendedMenu.Shown(ExtendedMenu.Find(id), Features);
    /// <summary>The same by the name in the data's menu table.</summary>
    public static bool MenuShows(string xmlName) => ExtendedMenu.Shown(ExtendedMenu.Find(xmlName), Features);
}
