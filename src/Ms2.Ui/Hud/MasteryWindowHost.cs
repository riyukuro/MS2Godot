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

    /// <summary>What a guide's arrow finds in the movie's window: the two tab buttons it names (the movie counts its tabs gathering,
    /// manufacturing, leisure, magic scroll), the bar of the sub tabs and the list's scroll bar (which the movie keeps at the foot of the level path on every tab), over the middle of each.</summary>
    public override (double X, double Y, double Width)? GuidePlace(string name) => name switch
    {
        "m_manufacturing" when Window.View.HasTab(1) => (MasteryWindow.TabX + MasteryWindow.TabWidth, MasteryWindow.TabY, MasteryWindow.TabWidth),
        "m_leisure" when Window.View.HasTab(2) => (MasteryWindow.TabX + 2 * MasteryWindow.TabWidth, MasteryWindow.TabY, MasteryWindow.TabWidth),
        "m_subTab" => (MasteryWindow.SubX, MasteryWindow.SubY, MasteryWindow.SubWidth),
        "m_scrollBar" => (MasteryWindow.BarX, MasteryWindow.PathListY, MasteryWindow.BarWide),
        _ => null,
    };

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
