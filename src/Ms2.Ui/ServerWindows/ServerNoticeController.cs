using Ms2.Avm2;

namespace Ms2.Ui.ServerWindows;

/// <summary>
/// The dialog of <see cref="NativeServerNotice"/> (ours): a part of the field's display that stands while
/// <see cref="ServerWindowState.NoticeVisible"/> says so, at the ticker's place or below it. It borrows the ticker's movie for its
/// panel, and has no form of its own as a movie.
/// </summary>
public sealed class ServerNoticeController : UiController
{
    public const string MovieName = "uicommunitypopup";
    /// <summary>The ticker's place from the top, and the step below it while the ticker shows a line.</summary>
    public const int Top = -200, Below = 49;

    public override string Movie => MovieName;
    protected override string EntityMethod => "";
    protected override bool IsDialog => false;
    public override int LoadLayer => CommonDepth.Damage;
    public override string TypeName => "ServerNotice";

    public override AsObject FindEntity() => PartHost?.Placed();

    public ServerWindowState State;
    /// <summary>The names the title is written with.</summary>
    public IServerWindowNames Names;
    /// <summary>The client's own words by their keys.</summary>
    public Func<string, string> Words = static key => key;
    /// <summary>The ticker shows a line of its own.</summary>
    public Func<bool> TickerShown = () => false;

    public NativeServerNotice Native { get; private set; }

    bool lower;

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        Native = PartHost == null ? null : new NativeServerNotice(Host, PartHost.Entity) { Taken = () => State?.TakeNotice(), Left = () => State?.LeaveNotice(), From = From };
        Tick();
    }

    /// <summary>Once a frame while the part stands.</summary>
    public void Tick()
    {
        if (Native is not { } part) return;
        part.Say(State is { NoticeVisible: true, Notice: { } window } ? TitleOf(window) : "");
        if (TickerShown() == lower) return;
        lower = !lower;
        Place();
    }

    /// <summary>The name of the server the player is on, as the player's own list has it.</summary>
    public Func<string> Server = static () => "";

    string From => ServerWindowView.FromLine(Words, Server());
    /// <summary>What is said aloud of a notice: whose it is, then its title.</summary>
    public string Spoken(HeldWindow window) => $"{From}. {TitleOf(window)}";

    /// <summary>The players' names and the server's are drawn in another way: both lines are written anew.</summary>
    public void Again()
    {
        titled = null;
        if (Native is { } part) part.From = From;
    }

    HeldWindow titled;
    int titledAt;
    string title = "";
    string TitleOf(HeldWindow window)
    {
        if (titled == window && titledAt == window.Version) return title;
        (titled, titledAt) = (window, window.Version);
        return title = window.Now.Title.Line(Names, WindowLimits.ShortText);
    }

    public override void Layout(double stageW, double stageH) => Place();
    void Place()
    {
        if (Host?.Entity != null) Host.Align(Host.Entity, 3, 0, Top + (lower ? Below : 0));
    }

    /// <summary>The part goes with the field's display.</summary>
    public void Gone() => Native = null;
}
