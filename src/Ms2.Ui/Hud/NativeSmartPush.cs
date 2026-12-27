using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>One offer of the strip as it stands: what the client said, its places in the strip's own space, and how far each of its
/// motions is. It is itself what the mouse hits on its button; <see cref="Words"/> is hit on its caption and its bubble, which take a
/// press as well but do not light the button.</summary>
public sealed class SmartPushButton
{
    /// <summary>The frames it comes in, and the one it stands at.</summary>
    public const int Standing = 14;
    /// <summary>The light that crosses the button every two seconds is seen in the first half of them.</summary>
    public const int SweepFrames = 120, SweepSeen = 60;
    public const int GlowFrames = 90, BubbleFrames = 40, TurnFrames = 120;

    public int Id { get; internal init; }
    public string Text { get; internal set; } = "";
    public string Icon { get; internal set; } = "";
    public string Popup { get; internal set; } = "";
    /// <summary>What stands for a running offer: the movie's own turning picture by its name (<see cref="Turning"/>), or the image
    /// that is shown in a light. Without a name there is nothing.</summary>
    public string ActiveMovie { get; internal set; } = "";
    public const string Turning = "UISmartPush_autofish";
    public bool Toggle { get; internal set; }
    public bool Active { get; internal set; }
    public bool SmallIcon { get; internal set; }

    /// <summary>A running offer shows its picture in the button's place and cannot be pressed; a switch stays a button.</summary>
    public bool HasButton => !Active || Toggle;
    /// <summary>The light round the icon of a running offer, or round a switch that is on.</summary>
    public bool Glows => Active && (Toggle || ActiveMovie.Length > 0 && ActiveMovie != Turning);
    public bool Turns => Active && !Toggle && ActiveMovie == Turning;
    /// <summary>What a press would cost less stands over the button.</summary>
    public bool HasBubble => Popup.Length > 0 && HasButton;

    /// <summary>The left edge and the width of its caption; the button stands in the middle over it.</summary>
    public double X { get; internal set; }
    public double W { get; internal set; }
    public double ButtonX => X + (W - NativeSmartPush.Button) / 2;
    public double BubbleW { get; internal set; }

    public int Come { get; internal set; }
    /// <summary>The frames the light over its button and its bubble have run; as in the movie each stands still while it is not
    /// shown, and goes on from there.</summary>
    public int Swept { get; internal set; }
    public int Bobbed { get; internal set; }
    /// <summary>The frames its light or its turning picture has run.</summary>
    public int Lit { get; internal set; }
    public bool Over { get; internal set; }
    public bool Down { get; internal set; }
    /// <summary>Counts up with every change of what it says.</summary>
    public int Version { get; internal set; }

    internal double TextDrawn, PopupDrawn;
    internal readonly OfferWords Words;

    internal SmartPushButton() => Words = new(this);

    internal sealed class OfferWords(SmartPushButton of) { public readonly SmartPushButton Of = of; }
    internal static SmartPushButton Hit(object hit) => hit as SmartPushButton ?? (hit as OfferWords)?.Of;

    /// <summary>The next frame looks another way than this one.</summary>
    internal bool Moves => Come < Standing || Active || HasBubble || HasButton && Swept % SweepFrames is < SweepSeen or SweepFrames - 1;
}

/// <summary>
/// The strip of offers without its movie (ours): <see cref="SmartPushStripController"/> says which offers there are, a canvas draws
/// them. They stand side by side in the order they came, round the middle of the screen's width counted from the strip's own left
/// edge. Two fields that are on no stage measure the captions in the size their letters are drawn in.
/// </summary>
public sealed class NativeSmartPush : NativeHudPart
{
    /// <summary>The button's edge, where the caption begins below it, and the caption's height.</summary>
    public const double Button = 64, LabelY = 64, LabelH = 28;
    public const double LeastLabel = 100, Gap = 5;
    public const double BubbleY = -35, BubbleH = 25;
    /// <summary>The bubble's tail, below its top.</summary>
    public const double TailY = 22, TailW = 13, TailH = 9;
    const double LabelMore = 5, BubbleMore = 13;
    const double LabelSize = 15, BubbleSize = 12, Leading = 2;

    readonly Func<uint> now;
    readonly Action<int> clicked;
    readonly TextRuler label, bubble;
    readonly List<SmartPushButton> buttons = [];
    NoticeClock clock;
    double middle;
    object hover, held, let;

    public IReadOnlyList<SmartPushButton> Buttons => buttons;

    /// <summary>A finger presses the caption as well.</summary>
    public bool Finger
    {
        get => finger;
        set { if (finger != value) { finger = value; HitsChanged(); } }
    }
    bool finger;

    /// <summary>What the strip takes, from the bubbles' top to the captions' foot; no width while there is no offer.</summary>
    public RectD Room { get; private set; }

    protected override int TooltipId => -27;

    public NativeSmartPush(UiHost host, AsDisplayObject clip, Func<uint> now, Action<int> clicked) : base(host, clip)
    {
        (this.now, clock, this.clicked) = (now, new(now()), clicked);
        label = new(host, new RectD(0, 4, LeastLabel, 24), LabelSize, Leading);
        bubble = new(host, new RectD(4, 3, LeastLabel, 19), BubbleSize, Leading);
        middle = host.Player.StageW / 2;
        Listen("mouseDown", () => { held = UnderMouse(); Looks(); });
        host.Player.Stage.addEventListener("mouseUp", new AsPlainFunction(host.RT, new NativeMethod("offer let go", (_, _) =>
        {
            (let, held) = (held, null);
            Looks();
            return Rt.Undef;
        })));
    }

    /// <summary>The strip's place goes by a strip without offers, as the movie's does when it is loaded.</summary>
    public static NativePartHost NewHost(SmartPushStripController c)
    {
        var host = new NativePartHost(c, NativeSystemText.StageW, NativeSystemText.StageH);
        host.SetArea(new RectD(0, 0, 0, 0));
        return host;
    }

    /// <summary>A new offer comes in at the end; one that is there already says something else.</summary>
    internal void Add(SmartPushView v)
    {
        var b = buttons.Find(o => o.Id == v.Id);
        bool anew = b == null;
        if (anew) buttons.Add(b = new SmartPushButton { Id = v.Id });
        var (text, icon, popup, movie) = (v.Text ?? "", v.Icon ?? "", v.EventPopup ?? "", v.ActiveMovie ?? "");
        // the picture of a running offer is made anew each time; the light of a switch only stands still while it is off
        if (!v.IsToggle && v.Active && b.Lit != 0) { b.Lit = 0; Mark(); }
        if (!anew && (b.Text, b.Icon, b.Popup, b.ActiveMovie, b.Toggle, b.Active, b.SmallIcon)
            == (text, icon, popup, movie, v.IsToggle, v.Active, v.IsSmallActiveIcon)) return;
        if (b.Text != text) b.TextDrawn = 0;
        if (b.Popup != popup) b.PopupDrawn = 0;
        (b.Text, b.Icon, b.Popup, b.ActiveMovie, b.Toggle, b.Active, b.SmallIcon) = (text, icon, popup, movie, v.IsToggle, v.Active, v.IsSmallActiveIcon);
        b.Version++;
        if (buttons.Count == 1 && anew) clock.Rest(now());
        Arrange();
    }

    internal void Take(int id)
    {
        int i = buttons.FindIndex(o => o.Id == id);
        if (i < 0) return;
        if (SmartPushButton.Hit(held) == buttons[i]) held = null;
        if (SmartPushButton.Hit(let) == buttons[i]) let = null;
        buttons.RemoveAt(i);
        Arrange();
    }

    /// <summary>The screen has another width.</summary>
    internal void Fit()
    {
        double to = Host.Player.StageW / 2;
        if (to == middle) return;
        middle = to;
        Arrange();
    }

    /// <summary>The sizes the canvas draws the letters in.</summary>
    public void Letters(double labelSize, double bubbleSize)
    {
        if (!label.Letters(labelSize) & !bubble.Letters(bubbleSize)) return;
        foreach (var b in buttons) b.TextDrawn = b.PopupDrawn = 0;
        Arrange();
    }

    /// <summary>The widths the canvas laid the two texts of an offer out in. They count where they are more than measured.</summary>
    public void Holds(SmartPushButton b, double text, double popup)
    {
        if (text <= b.TextDrawn && popup <= b.PopupDrawn) return;
        (b.TextDrawn, b.PopupDrawn) = (Math.Max(b.TextDrawn, text), Math.Max(b.PopupDrawn, popup));
        Arrange();
    }

    void Arrange()
    {
        double wide = -Gap;
        foreach (var b in buttons)
        {
            b.W = Math.Max(LeastLabel, Math.Max(label.WidthOfPlain(b.Text), b.TextDrawn) + LabelMore);
            b.BubbleW = b.HasBubble ? Math.Max(bubble.WidthOf(b.Popup), b.PopupDrawn) + BubbleMore : 0;
            wide += b.W + Gap;
        }
        double x = middle - wide / 2, left = double.MaxValue, right = double.MinValue;
        foreach (var b in buttons)
        {
            b.X = x;
            x += b.W + Gap;
            double over = Math.Max(0, (b.BubbleW - b.W) / 2);
            (left, right) = (Math.Min(left, b.X - over), Math.Max(right, b.X + b.W + over));
        }
        Room = buttons.Count == 0 ? default : new RectD(left, BubbleY, right - left, LabelY + LabelH - BubbleY);
        HitsChanged();
        Mark();
    }

    bool anew = true;
    public override void MarkAll() { anew = true; Mark(); }

    /// <summary>All texts are to be written again (once).</summary>
    public bool TakeAnew() { bool was = anew; anew = false; return was; }

    /// <summary>A frame of the display.</summary>
    public void Step()
    {
        if (buttons.Count == 0) { clock.Rest(now()); return; }
        for (int n = clock.Frames(now()); n > 0; n--) Turn();
    }

    internal void Turn()
    {
        bool moves = false;
        foreach (var b in buttons)
        {
            moves |= b.Moves;
            if (b.Come < SmartPushButton.Standing) b.Come++;
            if (b.HasButton) b.Swept++;
            if (b.HasBubble) b.Bobbed++;
            if (b.Active) b.Lit++;
        }
        if (moves) Mark();
    }

    protected override void HoverChanged(object hit) { hover = hit; Looks(); }

    void Looks()
    {
        foreach (var b in buttons)
        {
            bool over = b == hover, down = over && b == held;
            if (b.Over == over && b.Down == down) continue;
            (b.Over, b.Down) = (over, down);
            Mark();
        }
    }

    // pressed and let go on the same one
    protected override void Clicked(object hit)
    {
        bool same = hit == let;
        let = null;
        if (same) Press(hit);
    }

    public override void Press(object hit)
    {
        if (SmartPushButton.Hit(hit) is { HasButton: true } b && buttons.Contains(b)) clicked(b.Id);
    }

    protected override void AddHits(AsGraphics g)
    {
        foreach (var b in buttons)
        {
            if (!b.HasButton) continue;
            Add(PlaceOf(b));
            if (finger) continue;
            Add(CaptionOf(b));
            if (!b.HasBubble) continue;
            Add(BubbleOf(b));
            Add(TailOf(b));
        }
        void Add(RectD at) => g.drawRect(at.X, at.Y, at.W, at.H);
    }

    public override object At(double x, double y)
    {
        foreach (var b in buttons)
        {
            if (!b.HasButton) continue;
            if (Has(PlaceOf(b))) return b;
            if (!finger && (Has(CaptionOf(b)) || b.HasBubble && (Has(BubbleOf(b)) || Has(TailOf(b))))) return b.Words;
        }
        return null;
        bool Has(RectD at) => x >= at.X && x < at.X + at.W && y >= at.Y && y < at.Y + at.H;
    }

    static RectD CaptionOf(SmartPushButton b) => new(b.X, LabelY, b.W, LabelH);
    static RectD BubbleOf(SmartPushButton b) => new(b.X + (b.W - b.BubbleW) / 2, BubbleY, b.BubbleW, BubbleH);
    // the bubble bobs by a few units; what is pressed stands still
    static RectD TailOf(SmartPushButton b) => new(b.X + (b.W - TailW) / 2, BubbleY + TailY, TailW, TailH);

    public override AsTooltip TooltipOf(object hit) => null;

    public override RectD PlaceOf(object hit)
    {
        if (SmartPushButton.Hit(hit) is not { } b) return Room;
        return finger ? new(b.X, 0, b.W, LabelY + LabelH) : new(b.ButtonX, 0, Button, Button);
    }
}
