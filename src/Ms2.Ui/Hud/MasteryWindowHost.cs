namespace Ms2.Ui.Hud;

/// <summary>The masteries drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="MasteryController"/> as the movie's callbacks do.</summary>
public sealed class MasteryWindowHost : PlacedWindowHost
{
    public readonly MasteryWindow Window;

    public MasteryWindowHost(MasteryController controller) : this(controller, new MasteryWindow(new MasteryView())) { }

    MasteryWindowHost(MasteryController controller, MasteryWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override void ShowTooltip(in Place at)
    {
        var view = Window.View;
        var tip = (MasterySpot)at.Part switch
        {
            MasterySpot.PathItem => view.TipOf(view.Path[at.Index].Reward),
            MasterySpot.Row => view.Tip("masteryRecipe", view.Rows[at.Index].Id),
            MasterySpot.Need => view.TipOf(view.Page.Needs[at.Index].Item),
            MasterySpot.Result => view.TipOf(view.Page.Results[at.Index]),
            MasterySpot.Thing => view.Tip("housingSlot", view.Page.Things[at.Index].Id),
            _ => null,
        };
        if (tip != null) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
