using Dirty = Ms2.Ui.Hud.RevivalState.Dirty;

namespace Ms2.Ui.Hud;

public enum RevivalSpot { None, Body, Free, Paid, Coupon }

/// <summary>
/// The revival dialog for a mouse, in the original's places (uirevivaldialog): the grave over its title, the message, the coupon's
/// line and one or two wide buttons. A message with more lines makes the dialog higher and moves what stands below it. The whole
/// ground drags it.
/// </summary>
public sealed partial class RevivalWindow : RevivalState, IDrawnWindow
{
    public const double Width = 357.95, GroundX = 7, GroundWidth = 343.95, GroundHeight = 189, TombX = 148, TombY = 9;
    public const double TextX = 11, TitleY = 81, MessageY = 111, LeastMessage = 46, MessageRim = 10;
    public const double CouponY = 162.4, CouponWidth = 300, CouponHeight = 31;
    public const double ButtonX = 8, ButtonY = 202, ButtonWidth = 341.95, ButtonHeight = 42, Pitch = 44;
    const double Foot = 297.95 - ButtonY - 2 * Pitch;

    public Action Changed { get; set; }

    // ---- how high it is

    /// <summary>How high a message is at the text size of now; the canvas measures it.</summary>
    public Func<string, double> TextHeight { get => textHeight; set { textHeight = value; Measure(); } }
    Func<string, double> textHeight = static _ => 0;

    public double MessageHeight { get; private set; } = LeastMessage;
    double Grown => MessageHeight - LeastMessage;
    public double WholeHeight => ButtonY + Grown + (Paid ? 2 : 1) * Pitch + Foot;
    /// <summary>The dark ground's height: the controller places the dialog by it, as it does with the movie's.</summary>
    public override double Height => GroundHeight + Grown;
    /// <summary>The dialog is higher or lower than it was.</summary>
    public Action HeightChanged = static () => { };

    public void Measure()
    {
        double was = MessageHeight;
        MessageHeight = Math.Max(LeastMessage, Math.Ceiling(textHeight(Message)) + MessageRim);
        if (MessageHeight == was) return;
        Mark(Dirty.All);
        HeightChanged();
    }

    protected override void Resized() { Measure(); HeightChanged(); }

    // ---- where it stands

    /// <summary>The controller asks for the place at opening and when the screen or the boss's bar changes.</summary>
    public Action<double, double> Placed = static (_, _) => { };
    double stageHeight = double.MaxValue;

    /// <summary>In the middle and above the player, as the movie's alignment places it; on a small stage as high as it must.</summary>
    public override void Place(double stageW, double stageH)
    {
        stageHeight = stageH;
        Placed((stageW - Width) / 2, OnStage(Math.Ceiling(0.2 * stageH - 187)));
    }

    public double OnStage(double y) => Math.Max(0, Math.Min(y, stageHeight - WholeHeight));

    // ---- what is drawn anew

    Dirty dirty = Dirty.All;
    protected override void Mark(Dirty what)
    {
        if (what == Dirty.None) return;
        bool first = dirty == Dirty.None;
        dirty |= what;
        if (first) Changed?.Invoke();
    }
    public void Wake() => Changed?.Invoke();
    bool IDrawn.Dirty => dirty != Dirty.None;
    public void MarkAll() { dirty = Dirty.All; Changed?.Invoke(); }
    public Dirty TakeDirty() { var d = dirty; dirty = Dirty.None; return d; }

    // ---- places

    public (double X, double Y, double Width, double Height) CouponBox => (TextX, CouponY + Grown, CouponWidth, CouponHeight);
    /// <summary>The place of the first (1) or second (2) button.</summary>
    public (double X, double Y, double Width, double Height) ButtonBox(int button) => (ButtonX, ButtonY + Grown + (button - 1) * Pitch, ButtonWidth, ButtonHeight);

    static bool In(double x, double y, (double X, double Y, double Width, double Height) b) => x >= b.X && y >= b.Y && x < b.X + b.Width && y < b.Y + b.Height;

    public RevivalSpot HitTest(double x, double y) =>
        !In(x, y, (0, 0, Width, WholeHeight)) ? RevivalSpot.None
        : In(x, y, ButtonBox(1)) ? RevivalSpot.Free
        : Paid && In(x, y, ButtonBox(2)) ? RevivalSpot.Paid
        : In(x, y, CouponBox) ? RevivalSpot.Coupon
        : RevivalSpot.Body;

    public bool Enabled(RevivalSpot on) => on switch
    {
        RevivalSpot.Free => Takes(1),
        RevivalSpot.Paid => Takes(2),
        RevivalSpot.Coupon => CouponEnabled,
        RevivalSpot.Body => true,
        _ => false,
    };

    // ---- the mouse

    RevivalSpot hover, pressed;
    public RevivalSpot Hover => hover;
    public RevivalSpot Pressed => pressed;
    public bool Pressing => pressed != RevivalSpot.None;
    public bool Counting => false;
    public void Advance(double dt) { }

    static Dirty PartDirty(RevivalSpot on) => on switch
    {
        RevivalSpot.Free => Dirty.Free,
        RevivalSpot.Paid => Dirty.Paid,
        RevivalSpot.Coupon => Dirty.Coupon,
        _ => Dirty.None,
    };

    void SetHover(RevivalSpot to)
    {
        to = Lights.Of(to, pressed, default);
        if (to == hover) return;
        Mark(PartDirty(hover) | PartDirty(to));
        hover = to;
    }

    void SetPressed(RevivalSpot to)
    {
        if (to == pressed) return;
        Mark(PartDirty(pressed) | PartDirty(to));
        pressed = to;
    }

    static readonly PressSounds PartSounds = PressSounds.Of((RevivalSpot.None, "no part"), (RevivalSpot.Body, "the dialog's ground"));
    public PressSounds Sounds => PartSounds;
    public string PressSound(double x, double y) => HitTest(x, y) is var on && Enabled(on) ? PartSounds[(int)on] : null;

    /// <summary>The ground was taken and let go again.</summary>
    public Action WindowDrag, WindowDrop;
    bool taken;

    public LitParts Lights { get; set; }

    public void MouseMove(double x, double y) => SetHover(HitTest(x, y));

    void LetGo()
    {
        SetPressed(RevivalSpot.None);
        if (!taken) return;
        taken = false;
        WindowDrop?.Invoke();
    }

    public void MouseGone() { SetHover(RevivalSpot.None); LetGo(); }
    public void PressedOutside() { }

    public void MouseDown(double x, double y)
    {
        MouseMove(x, y);
        if (!Enabled(hover)) return;
        SetPressed(hover);
        if (hover != RevivalSpot.Body) return;
        taken = true;
        WindowDrag?.Invoke();
    }

    public void MouseUp(double x, double y, bool shift)
    {
        var from = pressed;
        LetGo();
        MouseMove(x, y);
        if (hover == from) Click(from);
    }

    void Click(RevivalSpot on)
    {
        switch (on)
        {
            case RevivalSpot.Free: PressRevive(1); break;
            case RevivalSpot.Paid: PressRevive(2); break;
            case RevivalSpot.Coupon: PressCoupon(); break;
        }
    }

    public void RightDown(double x, double y) { }
    public void RightUp(double x, double y) { }
    public bool Wheel(double x, double y, int steps) => false;
}
