using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The ready ways to spend the skill points in the window drawn by the engine: the same buttons as the movie gets.</summary>
public sealed partial class SkillBookAutoDistributeController
{
    /// <summary>The window drawn by the engine; null while the movie shows them.</summary>
    public SkillPresetView Native { get; set; }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    void ShowNative()
    {
        var rows = new List<(string, string)>(Buttons);
        for (int i = 0; i < Math.Min(Buttons, Presets.Count); i++) rows.Add((Common(Presets[i].Name), Common(Presets[i].Tooltip)));
        Native.Set(rows);
    }
}
