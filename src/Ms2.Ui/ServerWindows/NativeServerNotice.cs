using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;

namespace Ms2.Ui.ServerWindows;

/// <summary>The spots of <see cref="NativeServerNotice"/>.</summary>
public enum ServerNoticeSpot { None, Line, Leave }

/// <summary>
/// A line of the server's (ours), on the panel of the one-line ticker: in small letters the client's own words, and under them a text of
/// the server's. It says that a server has a window to show (<see cref="ServerNoticeController"/>), or that it restarts soon
/// (<see cref="RestartNoticeController"/>), or that its rates are not 1x (<see cref="RatesNoticeController"/>). A press on it takes it, the cross at its right end puts it away.
/// </summary>
public sealed class NativeServerNotice : NativeHudPart
{
    /// <summary>The ticker's bounds, which place it, and in them the panel.</summary>
    static readonly RectD Bounds = new(-198, 0, 576, 123);
    public static readonly RectD Panel = new(0, 0, 275, 45);
    /// <summary>The y the text's field stands at.</summary>
    public const int FieldY = 13;
    /// <summary>Where the texts begin, and the room between them and the cross.</summary>
    public const double TextX = 12, TextGap = 4;
    const double Cross = 45;

    static readonly object line = ServerNoticeSpot.Line, leave = ServerNoticeSpot.Leave;
    double reach;
    bool anew = true;

    /// <summary>The large line, plain.</summary>
    public string Text { get; private set; } = "";
    /// <summary>The client's own words above it, which a server cannot change, and the name the player's list has for it; empty: the large
    /// line stands alone.</summary>
    public string From { get; private set; } = "";
    /// <summary>What the mouse stands on.</summary>
    public ServerNoticeSpot Lit { get; private set; }
    /// <summary>The line, or its cross, was pressed.</summary>
    public Action Taken, Left;

    readonly int tooltipId;
    protected override int TooltipId => tooltipId;

    public NativeServerNotice(UiHost host, AsDisplayObject clip, int tooltipId) : base(host, clip)
    {
        this.tooltipId = tooltipId;
        Root.visible = false;
        HitsChanged();
    }

    public static NativePartHost NewHost(NoticeLineController c)
    {
        var host = new NativePartHost(c, NativeSystemText.StageW, NativeSystemText.StageH);
        host.SetArea(Bounds);
        return host;
    }

    internal void Say(string from, string text)
    {
        (from, text) = (from ?? "", text ?? "");
        Root.visible = text.Length > 0;
        if (from == From && text == Text) return;
        if (text != Text) Lit = ServerNoticeSpot.None;
        (From, Text) = (from, text);
        MarkAll();
    }

    /// <summary>The least height, and for the cross the least width, that takes a finger, in the panel's own units; 0: the panel's own.</summary>
    public double Reach
    {
        get => reach;
        set
        {
            if (value == reach) return;
            reach = value;
            HitsChanged();
            MarkAll();
        }
    }

    /// <summary>The place of the cross.</summary>
    public RectD LeaveBox
    {
        get
        {
            var r = Taps;
            double w = Math.Min(Math.Max(Cross, reach), Panel.W / 2);
            return new(r.X + r.W - w, r.Y, w, r.H);
        }
    }

    /// <summary>The room of each of the two lines.</summary>
    public double TextRoom => LeaveBox.X - TextGap - TextX;

    public override void MarkAll() { anew = true; Mark(); }

    /// <summary>The line is to be drawn again (once).</summary>
    public bool TakeAnew() { bool was = anew; anew = false; return was; }

    RectD Taps
    {
        get
        {
            double more = Math.Max(0, reach - Panel.H) / 2;
            return new(Panel.X, Panel.Y - more, Panel.W, Panel.H + 2 * more);
        }
    }

    static bool Within(in RectD r, double x, double y) => x >= r.X && y >= r.Y && x < r.X + r.W && y < r.Y + r.H;

    protected override void AddHits(AsGraphics g) => g.drawRect(Taps.X, Taps.Y, Taps.W, Taps.H);
    public override object At(double x, double y) => !Within(Taps, x, y) ? null : Within(LeaveBox, x, y) ? leave : line;

    public override void Press(object hit)
    {
        if (Text.Length == 0 || hit is not ServerNoticeSpot spot) return;
        UiSound.Play(UiSound.ButtonClick);
        (spot == ServerNoticeSpot.Leave ? Left : Taken)?.Invoke();
    }

    protected override void HoverChanged(object hit)
    {
        var now = hit is ServerNoticeSpot spot ? spot : ServerNoticeSpot.None;
        if (now == Lit) return;
        Lit = now;
        MarkAll();
    }

    public override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => hit is ServerNoticeSpot.Leave ? LeaveBox : Panel;
}
