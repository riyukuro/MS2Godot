namespace Ms2.Ui.ServerWindows;

/// <summary>The line of a window the server opened by itself: it stands while <see cref="ServerWindowState.NoticeVisible"/> says so.</summary>
public sealed class ServerNoticeController : NoticeLineController
{
    public override string TypeName => "ServerNotice";
    protected override int TooltipId => -43;

    public ServerWindowState State;
    /// <summary>The names the title is written with.</summary>
    public IServerWindowNames Names;
    /// <summary>The client's own words by their keys.</summary>
    public Func<string, string> Words = static key => key;

    string from;
    string From => from ??= Words(ServerWindowView.FromKey);

    protected override (string, string) Line() => State is { NoticeVisible: true, Notice: { } window } ? (From, TitleOf(window)) : ("", "");
    protected override void Take() => State?.TakeNotice();
    protected override void Leave() => State?.LeaveNotice();

    /// <summary>What is said aloud of a notice: whose it is, then its title.</summary>
    public string Spoken(HeldWindow window) => $"{From}. {TitleOf(window)}";

    /// <summary>The players' names are drawn in another way: the title is written anew.</summary>
    public void Again() => titled = null;

    HeldWindow titled;
    int titledAt;
    string title = "";
    string TitleOf(HeldWindow window)
    {
        if (titled == window && titledAt == window.Version) return title;
        (titled, titledAt) = (window, window.Version);
        return title = window.Now.Title.Line(Names, WindowLimits.ShortText);
    }
}
