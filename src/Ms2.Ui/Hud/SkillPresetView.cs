namespace Ms2.Ui.Hud;

/// <summary>The ready ways to spend the skill points: the name of each and what it is for.</summary>
public sealed class SkillPresetView : WindowView
{
    public const string TitleLabel = "$s_skillbook_auto_distribute";
    public Action Moved = static () => { };
    public IReadOnlyList<(string Name, string About)> Presets { get; private set; } = [];
    public void Set(IReadOnlyList<(string Name, string About)> presets) { Presets = presets; Moved(); }
    /// <summary>Asks before the points are spent.</summary>
    public void Choose(int index) { if ((uint)index < (uint)Presets.Count) Tell("onDistribute", (double)(index + 1)); }
}
