namespace Ms2.Ui.Launch;

/// <summary>
/// What a server tells of itself for the list, before anybody logs in. All of it is a stranger's: it was checked and cut to these
/// limits before it came here, and is shown as plain text.
/// </summary>
public sealed record ServerInfo
{
    /// <summary>The longest description and link address, in characters.</summary>
    public const int TextLength = 160, LinkLength = 200;

    /// <summary>Who plays there right now, and how many fit in; null when the server does not say.</summary>
    public int? Players { get; init; }
    public int? Most { get; init; }
    public string Text { get; init; } = "";
    /// <summary>Addresses that begin with https, "" for none.</summary>
    public string Discord { get; init; } = "";
    public string Web { get; init; } = "";
    /// <summary>The hash of its picture, by which the page finds it, and its size; "" for none.</summary>
    public string Picture { get; init; } = "";
    public int PictureWidth { get; init; }
    public int PictureHeight { get; init; }
}
