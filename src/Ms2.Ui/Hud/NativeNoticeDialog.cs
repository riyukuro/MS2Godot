using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// The notice tab at the left edge without its movie (ours): <see cref="NoticeDialogController"/> opens and closes it, a canvas draws
/// it. The panel is made for a stage of about 1000 units and more; on a lower one, where the movie's title and the page's end stand
/// outside the screen, the title moves down to the top of the stage and the page is as high as there is room.
/// </summary>
public sealed class NativeNoticeDialog : NativeHudPart
{
    /// <summary>The movie's bounds, which place it: the stage's middle is <see cref="Middle"/> of it.</summary>
    static readonly RectD Bounds = new(0, 0, 469, 1599.95);
    internal const double Middle = 1599.95 / 2;
    /// <summary>The panel, its handle and the web button in the movie, in the panel's own space.</summary>
    public static readonly RectD Panel = new(0, 0, 442, 1600), Handle = new(438, 748, 31, 104);
    static readonly RectD MovieWeb = new(407, 326, 26, 27);
    const double MovieTitleY = 331, MoviePageX = 30, MoviePageY = 360, PageW = 408 * .993, MoviePageH = 921 * .993;
    /// <summary>The room above the web button and below the page on a low stage.</summary>
    const double Margin = 12, LeastPage = 120;
    /// <summary>The part of the panel whose press gives the page the keyboard focus (the movie's m_hitArea).</summary>
    const double FocusLeft = 30, FocusRight = 435, FocusTop = 300, FocusBottom = 1305;

    /// <summary>The panel's x in each frame of the movie's slide, from away to open; it closes the same way back.</summary>
    static readonly float[] Slide = [-442, -339.8f, -251.25f, -176.3f, -115, -67.3f, -33.25f, -12.8f, -6, -6.55f, -8.2f, -11, -14.9f, -19.9f, -26];

    /// <summary>The panel's x while it is away.</summary>
    public static float AwayX => Slide[0];

    public static readonly object HandleHit = new(), WebHit = new();
    static readonly object PanelHit = new();

    readonly Func<uint> now;
    NoticeClock clock;
    int frame = Slide.Length - 1;
    double stage = NativeSystemText.StageH, room, reach, down;
    bool anew;

    /// <summary>The handle, the web button and the head of the panel were pressed; the page got (true) or lost the focus.</summary>
    public Action Toggled, WebPressed;
    public Action<bool> Focused;
    /// <summary>The page has another size.</summary>
    public Action Resized;

    protected override int TooltipId => -13;

    public NativeNoticeDialog(UiHost host, AsDisplayObject clip, Func<uint> now) : base(host, clip)
    {
        (this.now, clock) = (now, new(now()));
        Listen("focusIn", () => Focused?.Invoke(true));
        Listen("focusOut", () => Focused?.Invoke(false));
        Listen("mouseDown", MouseDown);
        Listen("mouseUp", () => Hold(null));
        HitsChanged();
    }

    public static NativePartHost NewHost(NoticeDialogController c)
    {
        var host = new NativePartHost(c, NativeSystemText.StageW, NativeSystemText.StageH);
        host.SetArea(Bounds);
        return host;
    }

    /// <summary>The panel is out, or on its way.</summary>
    public bool Open { get; private set; }
    /// <summary>The panel's x now.</summary>
    public float X => Slide[Open ? frame : Slide.Length - 1 - frame];
    /// <summary>Nothing of the panel but its handle shows.</summary>
    public bool Away => !Open && frame == Slide.Length - 1;
    public object Hovered { get; private set; }
    public object Held { get; private set; }

    /// <summary>The address of the page's picture, null while there is no page.</summary>
    public string Page { get; private set; }

    public float TitleY => (float)(MovieTitleY + Down);
    public RectD Web => MovieWeb with { Y = MovieWeb.Y + Down };
    public RectD PageArea
    {
        get
        {
            double y = MoviePageY + Down;
            return new(MoviePageX, y, PageW, Math.Max(LeastPage, Math.Min(MoviePageH, Middle + Free / 2 - Margin - y)));
        }
    }

    /// <summary>How far the head stands below its place in the movie.</summary>
    double Down => Math.Max(0, Middle - Free / 2 + Margin - MovieWeb.Y);

    double Free => room > 0 ? room : stage;

    /// <summary>The height of the stage the panel stands in the middle of.</summary>
    public double StageHeight
    {
        get => stage;
        set { if (value > 0) Fit(ref stage, value); }
    }

    /// <summary>The height the panel has on a phone, where it is drawn larger; 0: the stage's.</summary>
    public double Room
    {
        get => room;
        set => Fit(ref room, value);
    }

    void Fit(ref double height, double to)
    {
        if (to == height) return;
        var was = PageArea;
        height = to;
        if (PageArea.Equals(was)) return;
        HitsChanged();
        MarkAll();
        Resized?.Invoke();
    }

    /// <summary>How far the handle stands below its place in the movie: on a touch screen another part may have that one.</summary>
    public double HandleDown
    {
        get => down;
        set
        {
            if (value == down) return;
            down = value;
            HitsChanged();
            Mark();
        }
    }

    /// <summary>The handle on the panel.</summary>
    public RectD HandleArea => Handle with { Y = Handle.Y + down };

    /// <summary>The least size a finger finds the two buttons in, in the panel's units; 0: their own.</summary>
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

    internal void Put(bool open)
    {
        Open = open;
        frame = 0;
        HitsChanged();
        Mark();
    }

    /// <summary>Open or away without the slide.</summary>
    internal void Stand(bool open)
    {
        Put(open);
        frame = Slide.Length - 1;
        HitsChanged();
    }

    internal void ShowPage(string address)
    {
        if (address == Page) return;
        Page = address;
        MarkAll();
    }

    public override void MarkAll() { anew = true; Mark(); }

    /// <summary>The words and the page are to be placed again (once).</summary>
    public bool TakeAnew() { bool was = anew; anew = false; return was; }

    /// <summary>A frame of the display.</summary>
    public void Step()
    {
        if (frame == Slide.Length - 1) { clock.Rest(now()); return; }
        for (int n = clock.Frames(now()); n > 0; n--) Turn();
    }

    internal void Turn()
    {
        if (frame == Slide.Length - 1) return;
        frame++;
        HitsChanged();
        Mark();
    }

    void Hold(object hit)
    {
        if (ReferenceEquals(hit, PanelHit)) hit = null;
        if (ReferenceEquals(hit, Held)) return;
        Held = hit;
        Mark();
    }

    protected override void HoverChanged(object hit)
    {
        if (ReferenceEquals(hit, PanelHit)) hit = null;
        if (ReferenceEquals(hit, Hovered)) return;
        Hovered = hit;
        if (hit == null) Held = null;
        Mark();
    }

    /// <summary>One on the page's place gives the part the focus, one on its buttons or its frame takes it away; one beside the
    /// part does so by itself.</summary>
    void MouseDown()
    {
        var (x, y) = Root.GlobalToLocal(Host.Player.MouseX, Host.Player.MouseY);
        object hit = At(x, y);
        Hold(hit);
        x -= X;
        if (ReferenceEquals(hit, PanelHit) && x >= FocusLeft && x < FocusRight && y >= FocusTop && y < FocusBottom)
            Host.Player.SetFocus(Root, "mouse");
        else if (ReferenceEquals(Host.Player.Focus, Root)) Host.Player.SetFocus(null, "mouse");
    }

    RectD Wide(RectD r)
    {
        double w = Math.Max(0, reach - r.W) / 2, h = Math.Max(0, reach - r.H) / 2;
        return new(X + r.X - w, r.Y - h, r.W + 2 * w, r.H + 2 * h);
    }

    /// <summary>The handle is at the edge of the stage: a finger finds it further in.</summary>
    RectD HandleTaps => new(X + Handle.X, HandleArea.Y - Math.Max(0, reach - Handle.H) / 2, Math.Max(Handle.W, reach), Math.Max(Handle.H, reach));

    static bool In(RectD r, double x, double y) => x >= r.X && y >= r.Y && x < r.X + r.W && y < r.Y + r.H;

    static void Add(AsGraphics g, RectD r) => g.drawRect(r.X, r.Y, r.W, r.H);

    protected override void AddHits(AsGraphics g)
    {
        // each its own fill: two rectangles over each other in one would leave a hole
        Add(g, HandleTaps);
        if (Away) return;
        g.endFill();
        g.beginFill(0, 0);
        Add(g, Panel with { X = X });
        g.endFill();
        g.beginFill(0, 0);
        Add(g, Wide(Web));
    }

    public override object At(double x, double y)
    {
        if (In(HandleTaps, x, y)) return HandleHit;
        if (Away) return null;
        if (In(Wide(Web), x, y)) return WebHit;
        return In(Panel with { X = X }, x, y) ? PanelHit : null;
    }

    public override void Press(object hit)
    {
        if (ReferenceEquals(hit, HandleHit)) Toggled?.Invoke();
        else if (ReferenceEquals(hit, WebHit)) WebPressed?.Invoke();
    }

    public override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => ReferenceEquals(hit, HandleHit) ? HandleArea with { X = X + Handle.X } : ReferenceEquals(hit, WebHit) ? Web with { X = X + Web.X } : Panel with { X = X };
}
