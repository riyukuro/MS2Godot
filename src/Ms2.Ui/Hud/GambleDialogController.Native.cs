using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The box of a talk's gamble in the window drawn by the engine.</summary>
public sealed partial class GambleDialogController
{
    GambleView native;
    /// <summary>The window drawn by the engine; null while the movie shows it.</summary>
    public GambleView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.Take(film);
            if (Host != null) ShowResults();        // else when the window is there: OnLoadComplete
        }
    }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);
}
