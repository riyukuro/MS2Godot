using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>What draws the countdown for <see cref="AutoReviveCountDownController"/>.</summary>
public interface IAutoReviveView
{
    AsObject Open(UiHost host);
    /// <summary>The seconds that are left, told once each.</summary>
    void ShowSeconds(uint seconds);
}

/// <summary>
/// The countdown to the revive that comes by itself (movie "uiautorevivecountdowndialog"): a band with a line of text, and for the
/// last nine seconds the number over it. It takes no press and the game under it keeps the mouse.
/// </summary>
public sealed class AutoReviveBar : IDrawnWindow
{
    /// <summary>The movie's own measures: the band and, over it, the number.</summary>
    public const double Width = 600.05, Height = 56, NumberX = 232.05, NumberY = -186;
    /// <summary>The height the movie's clip has for its placing, the unseen number with it.</summary>
    public const int PlacedHeight = 455;
    public const string TextKey = "$s_system_msg_revive";
    /// <summary>More seconds than one figure shows: the band alone.</summary>
    public const uint MostShown = 9;

    public Action Changed { get; set; }
    public bool Dirty { get; private set; } = true;
    /// <summary>The figure over the band, 0 for none.</summary>
    public int Number { get; private set; }
    /// <summary>The frame, from 0, that has a figure in the movie's clip of figures: it goes from nine down.</summary>
    public static int FrameOf(int number) => (int)MostShown - number;

    public void Show(uint seconds)
    {
        int number = seconds <= MostShown ? (int)seconds : 0;
        if (number == Number) return;
        Number = number;
        MarkAll();
    }

    public void Wake() => Changed?.Invoke();
    public void MarkAll() { Dirty = true; Changed?.Invoke(); }
    public bool TakeDirty()
    {
        bool was = Dirty;
        Dirty = false;
        return was;
    }

    public bool Pressing => false;
    public bool Counting => false;
    public void Advance(double dt) { }
    static readonly PressSounds PartSounds = PressSounds.Of((Nothing.None, "it takes no press"));
    enum Nothing { None }
    public PressSounds Sounds => PartSounds;
    public string PressSound(double x, double y) => null;
    public void MouseMove(double x, double y) { }
    public void MouseGone() { }
    public void PressedOutside() { }
    public void MouseDown(double x, double y) { }
    public void MouseUp(double x, double y, bool shift) { }
    public void RightDown(double x, double y) { }
    public void RightUp(double x, double y) { }
    public bool Wheel(double x, double y, int steps) => false;
}

/// <summary>Puts the engine's countdown in the movie's place.</summary>
public sealed class AutoReviveHost : NativeWindowHost, IAutoReviveView
{
    public readonly AutoReviveBar Bar;
    readonly AutoReviveCountDownController controller;

    public AutoReviveHost(AutoReviveCountDownController controller) : this(controller, new AutoReviveBar()) { }

    AutoReviveHost(AutoReviveCountDownController controller, AutoReviveBar bar)
        : base(controller.Movie, bar, ChatWindowHost.StageWidth, ChatWindowHost.StageHeight)
    {
        this.controller = controller;
        Bar = bar;
        controller.Native = this;
    }

    AsObject IAutoReviveView.Open(UiHost host) => Build(host);
    void IAutoReviveView.ShowSeconds(uint seconds) => Bar.Show(seconds);

    public override void Release()
    {
        if (controller.Native == this) controller.Native = null;
    }

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes => (AutoReviveBar.Width, AutoReviveBar.Height, 0, 0);
    protected override bool RaisedByPress => false;
    protected override WindowLook? Finds(double x, double y) => null;
    protected override void Built(AsMovieClip e) => e.mouseEnabled = e.mouseChildren = false;
}
