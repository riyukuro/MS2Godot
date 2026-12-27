using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>The stage side of <see cref="SceneTitleWindow"/>: the functions of the movie's SceneLogin, which the controller calls as it
/// calls the movie's. Its clip takes the mouse on the buttons only.</summary>
public sealed class SceneTitleHost : PlacedWindowHost
{
    public readonly SceneTitleWindow Window;

    public SceneTitleHost(SceneLoginController controller, SceneTitleRoom? room = null) : this(controller, new SceneTitleWindow(new SceneTitleView(), room)) { }

    SceneTitleHost(SceneLoginController controller, SceneTitleWindow window) : base(controller.Movie, window)
    {
        Window = window;
        window.View.CoversStage = true;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        window.View.Placing = window.Fit;
        window.Posed = Pose;
        window.Moved = Resize;
        controller.Native = window.View;
    }

    protected override void Built(AsMovieClip e)
    {
        base.Built(e);
        var view = Window.View;
        Function(e, "show", a => { if (a is [AsObject o, ..]) view.Show(Has(o, "showExit"), Has(o, "showOption"), Has(o, "showPrev"), Has(o, "showCopyRight")); });
        Function(e, "failConnect", a => { if (a is [AsObject o, ..]) view.FailConnect(Has(o, "showExit"), Has(o, "showOption"), Has(o, "showPrev")); });
        Function(e, "hide", _ => view.Hide());
        // the movie never shows its ring: it stands at alpha 0
        Function(e, "showPrograssBar", static _ => { });
        Window.Fit(Player.StageW, Player.StageH);
        Pose();
        bool Has(AsObject o, string name) => Host.Get(o, name) is true;
    }

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes => Window.Taken is var t ? (t.Width, t.Height, 0, 0) : default;
    protected override (double X, double Y, double BarX, double BarY) Places => Window.Taken is var t ? (t.X, t.Y, 0, 0) : default;

    void Pose()
    {
        if (Entity == null) return;
        Entity.scaleX = Entity.scaleY = Window.Scale;
        Entity.alpha = Window.View.Alpha;
    }

    protected override WindowLook? Finds(double x, double y) => Window.View.Usable ? base.Finds(x, y) : null;
}
