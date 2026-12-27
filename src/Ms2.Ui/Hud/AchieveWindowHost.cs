using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>The trophy window drawn by the engine, on the stage of the dialogs. What it reports reaches <see cref="AchieveController"/> as
/// the movie's callbacks do.</summary>
public sealed class AchieveWindowHost : PlacedWindowHost
{
    public readonly AchieveWindow Window;
    readonly AchieveController controller;

    public AchieveWindowHost(AchieveController controller) : this(controller, new AchieveWindow(new AchieveView())) { }

    AchieveWindowHost(AchieveController controller, AchieveWindow window) : base(controller.Movie, window)
    {
        (this.controller, Window) = (controller, window);
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override void Built(AsMovieClip e)
    {
        AddField(e, "m_searchInput", AchieveView.SearchChars, AchieveWindow.SearchX + AchieveWindow.TextX, AchieveWindow.SearchY + AchieveWindow.TextY,
            AchieveWindow.GoX - AchieveWindow.CrossWidth - 4 - AchieveWindow.SearchX - AchieveWindow.TextX, 22);
        Window.View.TakeLine(Window.Field);
    }

    protected override void ShowTooltip(in Place at)
    {
        var view = Window.View;
        int row = at.Index / AchieveWindow.InRow, n = at.Index % AchieveWindow.InRow;
        var tip = (AchieveSpot)at.Part switch
        {
            AchieveSpot.Grade => view.GradeTip(view.IdOf(row), view.RowOf(row).Grades[n].Grade),
            AchieveSpot.Color => view.ColorTip(view.RowOf(row).Colors[n]),
            AchieveSpot.Reward => view.ItemTip(view.RowOf(row).Item),
            _ => null,
        };
        if (tip != null) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
