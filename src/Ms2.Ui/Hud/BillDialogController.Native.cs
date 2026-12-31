using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

/// <summary>The bill in the window drawn by the engine: the same rows, sum and answer as for the movie.</summary>
public sealed partial class BillDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows the bill.</summary>
    public ServiceBillView Native;

    public override Ms2.Avm2.AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    /// <summary>The open bill can take another form.</summary>
    public bool CanShowAgain => Data != null && !IsClosed && !CloseAsked;
}
