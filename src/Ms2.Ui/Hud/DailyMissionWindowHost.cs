namespace Ms2.Ui.Hud;

/// <summary>The daily missions drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="DailyMissionController"/> as the movie's callbacks do.</summary>
public sealed class DailyMissionWindowHost : PlacedWindowHost
{
    public readonly DailyMissionWindow Window;
    readonly DailyMissionController controller;

    public DailyMissionWindowHost(DailyMissionController controller) : this(controller, new DailyMissionWindow(new DailyMissionView())) { }

    DailyMissionWindowHost(DailyMissionController controller, DailyMissionWindow window) : base(controller.Movie, window)
    {
        (this.controller, Window) = (controller, window);
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override void ShowTooltip(in Place at)
    {
        var view = Window.View;
        var tip = (DailySpot)at.Part switch
        {
            DailySpot.Item => view.TipOf(view.Rows[at.Index].Reward),
            DailySpot.PathItem => view.TipOf(view.Path[at.Index].Reward),
            DailySpot.Points => view.GainTip(view.Rows[at.Index].Id, "point"),
            DailySpot.Exp => view.GainTip(view.Rows[at.Index].Id, "exp"),
            DailySpot.Info => AsTooltip.Text(Localize("$s_dailymission_mp_info")),
            _ => null,
        };
        if (tip != null) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
