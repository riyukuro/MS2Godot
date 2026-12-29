namespace Ms2.Ui.Hud;

/// <summary>The cash shop in the window drawn by the engine: the same products, questions and requests as for the movie, which the
/// window's own <see cref="CashShopView"/> shows.</summary>
public sealed partial class CashShopDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows the shop.</summary>
    public CashShopView Native;

    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    public override bool CoversStage => Native is { CoversStage: true };
    public override Ms2.Avm2.AsObject FindEntity()
    {
        if (Native == null) return base.FindEntity();
        Native.CanCharge = Region() != 0;
        return Native.Open(Host);
    }
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);

    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } n) n.Layout(this, base.Layout, stageW, stageH); else base.Layout(stageW, stageH);
    }

    void ShowNativeStorage()
    {
        Native.Model = Model;
        Native.ShowStorage(invSlots.Select(n => Model.ItemSlots.TryGetValue(n, out var slot) ? slot : null).ToList());
    }
}
