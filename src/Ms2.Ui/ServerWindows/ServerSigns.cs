namespace Ms2.Ui.ServerWindows;

/// <summary>
/// The game's own small pictures a server can name. "movie#symbol" is a symbol of a movie, as a phone page names them; the star has a
/// picture file, which the data's table names.
/// </summary>
public static class ServerSigns
{
    const string Shared = "component_v1#";
    public const string Clock = Shared + "export_icon_timer";
    public const string StarKey = "star_point_icon_path";
    /// <summary>Every sign that is a symbol, for a window that makes its pictures ready ahead.</summary>
    public static readonly (ServerSign Sign, string Symbol)[] Symbols =
    [
        (ServerSign.Quest, Shared + "export_icon_quest_beginable"),
        (ServerSign.Done, Shared + "export_check"),
        (ServerSign.Gift, "uimaillistdialog#maillist_renderer_mail/m_content/m_attachment"),
        (ServerSign.Mesos, Shared + "export_icon_meso"),
        (ServerSign.Merets, Shared + "export_icon_merat"),
        (ServerSign.Lock, Shared + "export_common_icon_lock"),
        (ServerSign.Clock, Clock),
    ];

    /// <summary>The symbol of a sign, null for one that has none.</summary>
    public static string Of(ServerSign sign)
    {
        foreach (var (s, symbol) in Symbols) if (s == sign) return symbol;
        return null;
    }
}
