using System;
using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

/// <summary>A limited offer in the window drawn by the engine: the same goods, places and answers as for the movie.</summary>
public sealed partial class AdPushLimitedDialogController
{
    LimitedOfferView native;
    (float, float) ownPlace, clampedPlace = (float.NaN, float.NaN);

    /// <summary>The window drawn by the engine; null while the movie shows the offer.</summary>
    public LimitedOfferView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.Bought = BuyNative;
            value.GoodsTip = () => GetTooltip([]);
        }
    }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);

    /// <summary>The original's place, whole on the stage when it is ours that is drawn smaller. The offer keeps the place it had before that.</summary>
    public override void Layout(double stageW, double stageH)
    {
        if (Native is not { } view) { OwnLayout(stageW, stageH); return; }
        if (Host?.Entity != null && Position() == clampedPlace) SetPosition(ownPlace.Item1, ownPlace.Item2);
        clampedPlace = (float.NaN, float.NaN);
        view.Layout(this, (w, h) => { OwnLayout(w, h); ownPlace = Position(); }, stageW, stageH);
        if (Host?.Entity != null) clampedPlace = Position();
    }

    void ShowOffer()
    {
        Native.Model = Model;
        Native.Global = Model.Tables.Global;
        var row = BuildInitData();
        Native.Show(new MarketRow(row), Title);
    }

    void BuyNative(MeratKey oid, int priceType)
    {
        if (Owner == null) return;
        BuyRequested?.Invoke(Owner);
        BuyClick?.Invoke(Owner, oid, priceType is 1 or 2 ? priceType : null);
    }
}
