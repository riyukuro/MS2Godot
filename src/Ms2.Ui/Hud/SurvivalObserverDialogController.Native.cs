namespace Ms2.Ui.Hud;

/// <summary>The same line drawn by the engine.</summary>
public sealed partial class SurvivalObserverDialogController
{
    WatchView native;
    /// <summary>The line drawn by the engine; null while the movie shows it.</summary>
    public WatchView Native
    {
        get => native;
        set { native = value; if (value != null) value.Leave = () => EscapeKey(); }
    }

    public override Ms2.Avm2.AsObject FindEntity() => Native?.Open(Host) ?? base.FindEntity();
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);
    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } n) n.Layout(this, base.Layout, stageW, stageH);
        else base.Layout(stageW, stageH);
    }
}
