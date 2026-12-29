using Ms2.Ui.Items;

namespace Ms2.Ui.Shop;

/// <summary>The same window drawn by the engine.</summary>
public sealed partial class SystemShopController
{
    SystemShopView native;
    /// <summary>The window drawn by the engine; null while the movie shows it.</summary>
    public SystemShopView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.Baits = Usable;
            value.Choose = Choose;
        }
    }

    /// <summary>The items of the bag that are baits.</summary>
    public Func<IEnumerable<Item>> BagBaits = static () => [];

    void ShowBait()
    {
        if (native == null) { Host?.Push(TypeName); return; }
        native.Model = Model;
        native.ShowBait(SlotOf(BaitItem));
    }

    ItemInfoSlot SlotOf(Item item) => item == null ? null : new ItemInfoSlot(TypeName, item, 0, 0x11, 0);

    IReadOnlyList<ItemInfoSlot> Usable()
    {
        var all = new List<ItemInfoSlot>();
        foreach (var item in BagBaits())
            if (IsBait(item) && !all.Exists(s => s.Item.ItemId == item.ItemId)) all.Add(SlotOf(item));
        return all;
    }

    void Choose(int id)
    {
        if (id == 0) OnBaitRemoved();
        else foreach (var item in BagBaits()) if (item.ItemId == id) { OnBaitDropped(item); return; }
    }

    public override Ms2.Avm2.AsObject FindEntity() => Native?.Open(Host) ?? base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } n) n.Layout(this, base.Layout, stageW, stageH); else base.Layout(stageW, stageH);
    }
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
}
