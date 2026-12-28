using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The look at an emote in the window drawn by the engine: the same figure, turned by the same reports.</summary>
public sealed partial class SkillPreviewController
{
    /// <summary>The window drawn by the engine; null while the movie shows it.</summary>
    public SkillPreviewView Native { get; set; }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
}
