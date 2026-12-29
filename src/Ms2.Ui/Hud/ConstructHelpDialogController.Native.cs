using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The list of the build mode's keys in the window drawn by the engine.</summary>
public partial class ConstructHelpDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows the list.</summary>
    public ConstructHelpView Native { get; set; }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);
}
