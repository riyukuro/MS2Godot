using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The offer drawn by the engine: what the movie is told and what it calls back.</summary>
public sealed partial class SmartRecommendNotifyDialogController
{
    /// <summary>The offer drawn by the engine, null while the movie shows it.</summary>
    public OfferView Native;
    /// <summary>Puts it where it belongs on a stage of that size.</summary>
    public Action<double, double> NativePlace = static (_, _) => { };

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };

    void ShowOffer(Items.ItemInfoSlot slot, bool stands)
    {
        Native.Model = Model;
        Native.Show(slot, item.ItemDescription, item.BuyButtonText, item.NpcImageType, stands);
    }
}
