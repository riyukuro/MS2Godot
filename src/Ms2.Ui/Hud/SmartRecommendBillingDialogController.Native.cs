namespace Ms2.Ui.Hud;

/// <summary>The bill of an offer in the window drawn by the engine: the same item, price and answers as for the movie.</summary>
public sealed partial class SmartRecommendBillingDialogController
{
    SmartBillView native;
    /// <summary>The window drawn by the engine; null while the movie shows the bill.</summary>
    public SmartBillView Native
    {
        get => native;
        set { native = value; if (value != null) value.Asked = () => Asks.Out(item); }
    }

    public override Ms2.Avm2.AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    public override bool CoversStage => Native is { CoversStage: true };
    /// <summary>The middle of the stage by whole units, as the movie's is placed.</summary>
    void NativePlace(double stageW, double stageH) => Native.Layout(this,
        (_, _) => Host.Align(Host.Entity, 0, 0, 0, (int)(Native.CentredSize.Width * Native.Fit), (int)(Native.CentredSize.Height * Native.Fit)), stageW, stageH);

    void ShowBill(Items.ItemInfoSlot slot, string name, string about, string cost, bool byMesos)
    {
        Native.Model = Model;
        Native.Show(slot, name, about, cost, byMesos);
    }

    /// <summary>The open bill can take another form.</summary>
    public bool CanShowAgain => item != null && !IsClosed && !CloseAsked;

    /// <summary>Each frame: an ask that got no answer can be made again.</summary>
    public void Tick() { if (Asks.Expire()) Native?.AskedChanged(); }
}
