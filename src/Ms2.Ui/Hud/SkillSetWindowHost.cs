using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The sets of skills drawn by the engine, on the stage of the dialogs. What the window reports reaches its controller as the
/// movie's callbacks do.</summary>
public sealed class SkillSetWindowHost : PlacedWindowHost
{
    public readonly SkillSetWindow Window;

    /// <param name="released">The controller lets go of the window's view.</param>
    public SkillSetWindowHost(UiController controller, SkillSetView view, Action released) : this(controller, new SkillSetWindow(view), released) { }

    SkillSetWindowHost(UiController controller, SkillSetWindow window, Action released) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, released);
    }

    const int TipOverLeft = 5;
    protected override void ShowTooltip(in Place at)
    {
        if ((SkillSetSpot)at.Part == SkillSetSpot.Skill && Window.View.TipOfSkill(Window.View.Skills[at.Index].Id) is { } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
        if ((SkillSetSpot)at.Part == SkillSetSpot.Key) TextTooltip(Localize(SkillSetView.KeyHint), at.X, at.Y, at.Width, at.Height, TipOverLeft);
    }

    protected override bool PadHasLines(in PadPart p) => (SkillSetSpot)p.Kind == SkillSetSpot.Tab;
    protected override void PadLines(in PadPart p, PadMenu menu)
    {
        if (!PadHasLines(p)) return;
        int tab = p.Index;
        menu.Title = Window.View.Tabs[tab];
        menu.Add(Localize(SkillSetView.RenameLabel), () => Window.View.Rename(tab));
        if (SkillSetView.CanRemove(tab)) menu.Add(Localize(SkillSetView.RemoveLabel), () => Window.View.Remove(tab));
    }
}
