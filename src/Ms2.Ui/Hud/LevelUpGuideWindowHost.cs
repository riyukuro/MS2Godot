using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>The level-up guide drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="LevelUpGuideController"/> as the movie's callbacks do.</summary>
public sealed class LevelUpGuideWindowHost : PlacedWindowHost
{
    public readonly LevelUpGuideWindow Window;
    AsSprite box;

    public LevelUpGuideWindowHost(LevelUpGuideController controller) : this(controller, new LevelUpGuideWindow(new LevelUpGuideView())) { }

    LevelUpGuideWindowHost(LevelUpGuideController controller, LevelUpGuideWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    /// <summary>The event's box reaches beyond the window: it takes the mouse there too.</summary>
    protected override void Built(AsMovieClip e)
    {
        box = Box(e, "m_eventDialog", LevelUpGuideWindow.BoxW, LevelUpGuideWindow.BoxH);
        Window.BoxMoved = PlaceBox;
        PlaceBox();
    }
    void PlaceBox() => (box.visible, box.x, box.y) = (Window.View.EventShown, Window.Corner.X, Window.Corner.Y);

    protected override bool BarAt(double x, double y) => Window.HitTest(x, y).Part is WindowPart.Bar or (int)GuideSpot.BoxBar;

    protected override void ShowTooltip(in Place at)
    {
        var view = Window.View;
        var tip = (GuideSpot)at.Part switch
        {
            GuideSpot.PathItem => view.TipOf(view.Path[at.Index].Reward),
            GuideSpot.BoxItem => view.TipOf(view.Event[at.Index].Reward),
            GuideSpot.Content => view.ContentTip(view.Contents[at.Index].Id),
            _ => null,
        };
        if (tip != null) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
