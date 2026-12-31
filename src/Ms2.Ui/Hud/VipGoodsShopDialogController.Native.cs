using Ms2.Avm2;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The shop of the premium club in the window drawn by the engine: the same goods, texts and packets as the movie gets.</summary>
public sealed partial class VipGoodsShopDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows the shop.</summary>
    public VipGoodsView Native
    {
        get => native;
        set
        {
            native = value;
            orders.Gone = _ => Native?.Again();
            if (value == null) return;
            value.Waiting = orders.Out;
            value.ItemTip = (id, place) => GetTooltip(["bonusItem", id, place]);
            value.EffectTip = () => GetTooltip(["effectIcon"]);
        }
    }
    VipGoodsView native;

    /// <summary>The memberships that were paid for and not answered yet: until then theirs cannot be bought again.</summary>
    internal readonly OnceEach orders = new();

    /// <summary>Escape shuts what is open in the window before the window.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);
    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } v) v.Layout(this, base.Layout, stageW, stageH); else base.Layout(stageW, stageH);
    }

    void FillNativeRows(List<VipGoods> goods, long now)
    {
        Native.Model = Model;
        var rows = new List<ClubGoodsRow>(goods.Count);
        foreach (var g in goods) rows.Add(RowOf(g, now));
        Native.SetRows(rows, EffectIcon());
    }
}
