using Ms2.Avm2;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>
/// The notice buttons drawn by the engine, on the stage of the dialogs (<see cref="NativeWindowHost"/>). What it reports reaches its
/// <see cref="HighlightGameMenuController"/> under the names of the movie's callbacks, which are the kinds' own.
/// </summary>
public sealed class HighlightBarHost : NativeWindowHost, IHighlightView
{
    public readonly HighlightBar Bar;

    readonly HighlightGameMenuController controller;

    public HighlightBarHost(HighlightGameMenuController controller) : this(controller, new HighlightBar()) { }

    HighlightBarHost(HighlightGameMenuController controller, HighlightBar bar)
        : base(controller.Movie, bar, ChatWindowHost.StageWidth, ChatWindowHost.StageHeight)
    {
        this.controller = controller;
        Bar = bar;
        Bar.Picked = kind => Send(HighlightGameMenuController.Kinds[kind]);
        Bar.Hovered = OnHover;
        Bar.Resized = Resize;
        controller.Native = this;
    }

    AsObject IHighlightView.Open(UiHost host) => Build(host);

    void IHighlightView.ShowKinds(int mask) => Bar.Show(mask);
    double IHighlightView.Raise => Bar.Raise;

    /// <summary>Buttons <paramref name="finger"/> wide in stage units, 0 for the movie's size, and the row that much higher: what stands over
    /// it moves with it.</summary>
    public void SizeFor(double finger, double lift = 0)
    {
        double before = Bar.Raise;
        Bar.SetSize(HighlightBar.ScaleFor(finger), lift);
        if (Bar.Raise != before) controller.AlignManager?.Restack();
    }

    public override void Release()
    {
        if (controller.Native == this) controller.Native = null;
    }

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes => (Bar.Panel.W, Bar.Panel.H, 0, 0);
    protected override (double X, double Y, double BarX, double BarY) Places => (Bar.Panel.X, Bar.Panel.Y, 0, 0);
    /// <summary>A part of the display: a press leaves the dialogs in their order.</summary>
    protected override bool RaisedByPress => false;

    protected override WindowLook? Finds(double x, double y) =>
        new(Bar.KindAt(x, y) >= 0 ? FingerHit.Target : FingerHit.None, FingerSpot.Plain);

    void OnHover(int kind)
    {
        if (!NextTooltip(false, 0) || kind < 0) return;
        if (controller.GetTooltip([HighlightGameMenuController.Kinds[kind]]) is not { } tip) return;
        var r = Bar.ButtonRect(kind);
        Tooltip(Host.ToAs(tip), r.X, r.Y, r.W, r.H);
    }
}
