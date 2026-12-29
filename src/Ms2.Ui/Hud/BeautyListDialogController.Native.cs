using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The list of the salons in the window drawn by the engine.</summary>
public sealed partial class BeautyListDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows the list.</summary>
    public SalonsView Native;

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } v) v.Layout(this, base.Layout, stageW, stageH); else base.Layout(stageW, stageH);
    }
}
