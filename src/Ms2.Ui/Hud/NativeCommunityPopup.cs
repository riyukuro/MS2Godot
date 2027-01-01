using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// The one-line ticker without its movie (ours): <see cref="CommunityPopupController"/> lays the line out and scrolls it as the client
/// does, a canvas draws it. A field that is on no stage measures the line in the size its letters are drawn in, so the copies of the
/// text follow each other without a gap at every text size.
/// </summary>
public sealed class NativeCommunityPopup : NativeHudPart
{
    /// <summary>The movie's bounds, which place it, and in them the panel that takes the click.</summary>
    static readonly RectD Bounds = new(-198, 0, 576, 123);
    public static readonly RectD Panel = new(0, 0, 275, 45);
    /// <summary>The part of the panel the line shows in, and the text's field in it.</summary>
    public static readonly RectD Lane = new(8.9, 0, 255, 45);
    static readonly RectD Field = new(-2, -2, 290, 26);
    /// <summary>The y the movie's field stands at.</summary>
    public const int FieldY = 13;
    /// <summary>The frames of the light that runs over the panel, round and round.</summary>
    public const int GlowFrames = 120;
    const double LetterSize = 16, Leading = 2;

    static readonly object Whole = new();
    readonly Func<uint> now;
    readonly AsTextFormat format;
    NoticeClock clock;
    double letters = LetterSize, reach;

    /// <summary>The field that measures the line; the controller sets its text and reads its width.</summary>
    public AsTextField Ruler { get; }
    /// <summary>The line with its copies, html.</summary>
    public string Text { get; private set; } = "";
    /// <summary>The pixel the line starts at, from the panel's left edge.</summary>
    public int X { get; private set; }
    /// <summary>The frame of the light, from 0.</summary>
    public int Glow { get; private set; }
    /// <summary>The panel was pressed.</summary>
    public Action Pressed;
    /// <summary>The letters are drawn in another size: the line is to be laid out again.</summary>
    public Action Resized;

    protected override int TooltipId => -22;

    public NativeCommunityPopup(UiHost host, AsDisplayObject clip, Func<uint> now) : base(host, clip)
    {
        (this.now, clock) = (now, new(now()));
        Ruler = (AsTextField)host.RT.GetClass("flash.text.TextField").Construct();
        Ruler.Box = Field;
        format = (AsTextFormat)host.RT.GetClass("flash.text.TextFormat").Construct();
        (format.font, format.size, format.leading) = ("$Font_SD_Neo_1", Rt.Num(LetterSize), Rt.Num(Leading));
        Ruler.Format = format;
        HitsChanged();
    }

    public static NativePartHost NewHost(CommunityPopupController c)
    {
        var host = new NativePartHost(c, NativeSystemText.StageW, NativeSystemText.StageH);
        host.SetArea(Bounds);
        return host;
    }

    internal void Say(string html)
    {
        Root.visible = html.Length > 0;
        if (html == Text) return;
        Text = html;
        MarkAll();
    }

    internal void Move(int x)
    {
        if (x == X) return;
        X = x;
        Mark();
    }

    /// <summary>The size the canvas draws the letters in.</summary>
    public void Letters(double size)
    {
        if (size == letters) return;
        letters = size;
        format.size = Rt.Num(size);
        Ruler.Format = format;
        Resized?.Invoke();
    }

    /// <summary>The least height the panel takes a finger in, in its own units; 0: the panel's own.</summary>
    public double Reach
    {
        get => reach;
        set
        {
            if (value == reach) return;
            reach = value;
            HitsChanged();
        }
    }

    bool anew;
    public override void MarkAll() { anew = true; Mark(); }

    /// <summary>The line is to be written again (once).</summary>
    public bool TakeAnew() { bool was = anew; anew = false; return was; }

    /// <summary>A frame of the display.</summary>
    public void Step()
    {
        for (int n = clock.Frames(now(), PicturesComing); n > 0; n--) Turn();
    }

    internal void Turn()
    {
        Glow = (Glow + 1) % GlowFrames;
        Mark();
    }

    RectD Taps
    {
        get
        {
            double more = Math.Max(0, reach - Panel.H) / 2;
            return new(Panel.X, Panel.Y - more, Panel.W, Panel.H + 2 * more);
        }
    }

    protected override void AddHits(AsGraphics g) => g.drawRect(Taps.X, Taps.Y, Taps.W, Taps.H);
    public override object At(double x, double y)
    {
        var r = Taps;
        return x >= r.X && y >= r.Y && x < r.X + r.W && y < r.Y + r.H ? Whole : null;
    }
    public override void Press(object hit) => Pressed?.Invoke();
    public override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => Panel;
}
