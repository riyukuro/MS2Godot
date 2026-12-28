using Ms2.Avm2;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The items for the world chat in the window drawn by the engine: the same rows as the movie gets, and the same send from OK and
/// from the close button.</summary>
public partial class SelectSuperWorldChatController
{
    /// <summary>The window drawn by the engine; null while the movie shows them.</summary>
    public SuperChatView Native { get; set; }

    int? kept;
    /// <summary>Another window takes the place of the open one: the item chosen in it stays chosen, and none stays none.</summary>
    public void ShowAgain() => kept = Selected() is { Count: > 0 } picked && SlotItems.TryGetValue(picked[0], out int id) ? id : 0;

    public override bool CoversStage => Native is { CoversStage: true };
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    public override bool OnCallbackBeforeDialog(string name, object[] args)
    {
        if (Native == null) return false;
        switch (name.ToLowerInvariant())
        {
            case "onok": OnOk(); return true;
            case "onclosedialog": OnCloseButton(); return true;
        }
        return false;
    }

    void FillNative(List<Item> items, int selectedId)
    {
        var slots = new List<ItemInfoSlot>(items.Count);
        int chosen = -1;
        foreach (var item in items)
        {
            string bind = binder.BindNewItem(item.ItemId, item.Rarity, HaveCount(item.ItemId, item.Rarity));
            if (bind.Length == 0) continue;
            bool select = item.ItemId == selectedId;
            if (select && chosen < 0) chosen = slots.Count;
            SlotItems[(uint)slots.Count] = item.ItemId;
            Rows.Add((item.ItemId, select));
            slots.Add(Model.ItemSlots[bind]);
        }
        while (Rows.Count < MinRows) Rows.Add((0, false));
        Native.Model = Model;
        Native.Set(slots, chosen);
    }
}
