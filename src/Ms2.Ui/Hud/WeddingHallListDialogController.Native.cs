using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The list of weddings drawn by the engine: the same weddings and the same request as the movie. One wedding is asked for at a
/// time, in either form: until the server says no, or for as long as an answer may take.</summary>
public sealed partial class WeddingHallListDialogController
{
    const int EnterKey = 0;

    public WeddingHallListDialogController() => Unloaded += () =>
    {
        if (keeps) { keeps = false; return; }
        asked.Clear();
        refresh = false;
    };

    /// <summary>The window drawn by the engine; null while the movie shows the list.</summary>
    public WeddingHallListView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.EnterAsked = Enter;
            value.Waits = () => asked.Out(EnterKey);
        }
    }
    WeddingHallListView native;

    readonly OnceEach asked = new();
    public Func<long> Clock { set => asked.Now = value; }

    bool keeps;
    /// <summary>The window is made anew in its other form: what was asked for stays.</summary>
    public void Keep() => keeps = true;

    /// <summary>A packet of the manager came: a result (2) and a refusal with its reason (0x11) answer the request.</summary>
    public void OnAnswered(byte mode)
    {
        if (mode is 2 or 0x11 && asked.End(EnterKey) && !IsClosed) Native?.Moved();
    }

    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : FindByClass(EntityClass);
    public override bool CoversStage => Native is { CoversStage: true };
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } view) view.Layout(this, base.Layout, stageW, stageH);
        else base.Layout(stageW, stageH);
    }
}
