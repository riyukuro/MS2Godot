namespace Ms2.Ui.Hud;

/// <summary>The learning quests drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="LearningQuestController"/> as the movie's callbacks do.</summary>
public sealed class LearningQuestWindowHost : PlacedWindowHost
{
    public readonly LearningQuestWindow Window;

    public LearningQuestWindowHost(LearningQuestController controller) : this(controller, new LearningQuestWindow(new LearningQuestView())) { }

    LearningQuestWindowHost(LearningQuestController controller, LearningQuestWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override void ShowTooltip(in Place at)
    {
        var view = Window.View;
        var item = (LearningSpot)at.Part switch { LearningSpot.Accept => view.Accept[at.Index], LearningSpot.Complete => view.Complete[at.Index], _ => null };
        if (item != null && view.TipOf(item) is { } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
