using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>The dungeon lobby's title and the line below it without their movie: <see cref="DungeonLobbyController"/> says the texts, a
/// canvas draws them.</summary>
public sealed class NativeLobbyTitle : NativeShownPart
{
    /// <summary>The band's size, and how far below the stage's upper edge it stands (the running movie, at every stage size).</summary>
    public const double Wide = 914, High = 81, FromTop = 100;

    public string Title { get; private set; } = "";
    public string Line { get; private set; } = "";
    /// <summary>The band's width: a phone gives it what lies between the parts beside it.</summary>
    public double Width { get; private set; } = Wide;

    public NativeLobbyTitle(UiHost host, object clip) : base(host, clip) { }

    public static NativePartHost NewHost(DungeonLobbyController c) => HostOf(c, new(0, 0, Wide, High));

    public void Set(string title, string line)
    {
        (title, line) = (title ?? "", line ?? "");
        if (title == Title && line == Line) return;
        (Title, Line) = (title, line);
        Mark();
    }

    public void SetWidth(double width)
    {
        if (width == Width) return;
        Width = width;
        Mark();
    }
}
