using Ms2.Avm2;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The premium club in the window drawn by the engine: the same items, texts and packets as the movie gets.</summary>
public sealed partial class VipDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows the club.</summary>
    public VipView Native
    {
        get => native;
        set
        {
            native = value;
            claims.Gone = _ => Native?.Again();
            if (value == null) return;
            value.Waiting = claims.Out;
            value.ItemTip = id => GetTooltip(["benefitItem", id]);
            value.EffectTip = () => GetTooltip(["effectIcon"]);
        }
    }
    VipView native;

    /// <summary>The items that were asked for.</summary>
    internal readonly OnceEach claims = new();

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

    void FillNativeRows()
    {
        Native.Model = Model;
        bool vip = IsVip;
        var rows = new List<VipRow>();
        foreach (var b in Model.Tables.Vip.BenefitItems)
        {
            if (Item.CreatePlain(Model.Tables.Items, b.ItemId, b.ItemRank) is not { } item) continue;
            item.Count = (uint)Math.Max(1, b.ItemCount);
            rows.Add(new(b.Id, new ItemInfoSlot(TypeName, item, 0, 0x415, 0), Model.Tables.ItemName(b.ItemId) ?? "", state.IsBenefitClaimable(b.Id, vip)));
        }
        string icon = Model.Tables.Vip.BenefitEffects is [var e, ..] && Model.Tables.Additional.GetLevel((uint)e.EffectId, (ushort)e.EffectLevel) is { } level ? level.Icon ?? "" : "";
        Native.SetRows(rows, icon);
    }
}
