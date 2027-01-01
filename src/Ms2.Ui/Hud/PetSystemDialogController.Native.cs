using Ms2.Avm2;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The pet window drawn by the engine: the pages work as with the movie, with the window as their root, and tell the view
/// all they show after everything that can change it (<see cref="PetSystemTab.FillNative"/>).</summary>
public partial class PetSystemDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows the pets.</summary>
    public PetSystemView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.SlotTip = GetSlotTooltip;
        }
    }
    PetSystemView native;

    /// <summary>Escape shuts what is open in the window before the window.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);

    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } n) n.Layout(this, base.Layout, stageW, stageH); else base.Layout(stageW, stageH);
    }

    /// <summary>The name of the page that shows, kept while an open window changes its form.</summary>
    string kept;
    public override void Keep() => kept = page?.Name;

    void ShowNative()
    {
        Native.Model = Model;
        Native.SetTitle(NativeTitle, Own);
        Native.SetTabs([.. tabs.Select(t => (t.Name, Id(t.LabelId)))]);
        int at = GetCollectTabIndex();
        if (at == 0 && kept != null) at = Math.Max(0, tabs.FindIndex(t => t.Name == kept));
        kept = null;
        ShowTab(tabs[at].Name, null);
        Native.SetWaits(!InputEnabled);
    }

    protected virtual string NativeTitle => "$s_petsetting_title";

    /// <summary>The page tells the view all it shows.</summary>
    internal void FillNative()
    {
        if (Native != null && !closing && !IsClosed) page?.FillNative(Native);
    }

    /// <summary>The own pet's bag, slot by slot.</summary>
    internal List<PetCell> NativeBag()
    {
        var list = new List<PetCell>(petSlots?.Length ?? 0);
        if (petSlots == null || Model is not { HasLocalPlayer: true }) return list;
        Skills.SlotWorld world = null;
        for (int i = 0; i < petSlots.Length; i++)
        {
            string name = PetBagSlot(i);
            if (AsItem(PetSlotItem(i)) is not { } item) { list.Add(new(name)); continue; }
            float remain = 0, total = 0;
            if (item.Data is { SkillId: > 0 } d && SlotWorld != null) Skills.SkillSlotState.ShownCooldown(world ??= SlotWorld(), (uint)d.SkillId, out remain, out total);
            list.Add(new(name, new ItemInfoSlot(name, item, 0, PetBagSlotFlags, PetBagTipFlags)) { Remain = remain, Total = total });
        }
        return list;
    }

    /// <summary>The slots of a page's cards or of what it uses up (<see cref="BagBinding"/>).</summary>
    internal List<PetCell> NativeCards(string bagName)
    {
        var list = new List<PetCell>();
        if (!bags.TryGetValue(bagName, out var bag) || Model is not { HasLocalPlayer: true }) return list;
        for (int i = 0; i < bag.Slots; i++)
        {
            string name = bag.SlotName(i);
            if (!bag.TryEntry(i, out var e) || FindItem(e.Uid) is not { } item) { list.Add(new(name)); continue; }
            list.Add(new(name, new ItemInfoSlot(name, item, 0, BagSlotFlags, TipFlags), bag.Consume && IsUnavailable(e.Uid), bag.Consume && e.Count > 1 ? e.Count : 0));
        }
        return list;
    }
}
