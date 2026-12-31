using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The window of the intimacy's history drawn by the engine: the same lines as the movie gets.</summary>
public sealed partial class WeddingAffinityDialogController
{
    public WeddingAffinityDialogController() => Unloaded += () => { if (!keeps) tab = 0; };

    /// <summary>The window drawn by the engine; null while the movie shows the history.</summary>
    public WeddingHistoryView Native
    {
        get => native;
        set
        {
            native = value;
            if (value != null) value.TabPicked = n => tab = n;
        }
    }
    WeddingHistoryView native;
    int tab;

    bool keeps;
    /// <summary>The window is made anew in its other form: the page stays.</summary>
    public void Keep() => keeps = true;

    void Show()
    {
        keeps = false;
        if (Native is { } view) view.Begin(tab, History.Split('\n'));
        else Host.Invoke("setHistory", new object[] { History });
    }

    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } view) view.Layout(this, base.Layout, stageW, stageH);
        else base.Layout(stageW, stageH);
    }
}
