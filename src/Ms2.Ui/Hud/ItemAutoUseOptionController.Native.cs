using System.Globalization;
using Ms2.Avm2;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>What the pet uses by itself in the window drawn by the engine: the same rows and checks as the movie's, and the same send.</summary>
public sealed partial class ItemAutoUseOptionController
{
    /// <summary>The window drawn by the engine; null while the movie shows them.</summary>
    public PetUseView Native { get; set; }
    /// <summary>The items of the pet's bag and of the player's, for a window that lists what can be put in a row.</summary>
    public Func<IEnumerable<Item>> Carried = static () => [];

    readonly int[] chosen = new int[Rows];
    bool again;

    /// <summary>Another window takes the place of the open one: what was changed in it stays.</summary>
    public void ShowAgain()
    {
        for (int i = 0; i < Rows; i++) if (Native != null || combos[i] != null) chosen[i] = SelectedOf(i);
        again = true;
    }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    int SelectedOf(int row) => Native?.Picked(row) ?? Rt.ToInt32(Host.Get(combos[row], "selectedIndex"));

    void FillNative()
    {
        var whens = new string[Thresholds];
        for (int i = 0; i < Thresholds; i++) whens[i] = ThresholdLabel(i);
        Native.Model = Model;
        Native.Usable = Usable;
        Native.Put = (row, id) => { if (Model is { HasLocalPlayer: true } && (uint)row < Rows) Put(row, id); };
        Native.Name(Model?.Tables.Common(CaptionId) ?? "", whens);
        for (int i = 0; i < Rows; i++) { Native.Pick(i, chosen[i]); ShowRow(i); }
    }

    /// <summary>The row's slot shows what it holds now.</summary>
    void ShowRow(int row)
    {
        if (Native == null) { Host.Push(SlotName(row)); return; }
        if (Model == null || !Model.HasLocalPlayer) return;
        ItemInfoSlot slot = null;
        var item = FindPetItem(itemOf[row]);
        if (item != null)
        {
            int count = CountPetItems(item.Data.Id);
            slot = new(SlotName(row), item, row, SlotFlags, 0x80) { CountText = count > 0 ? count.ToString(CultureInfo.InvariantCulture) : "" };
        }
        else if (Saved() is var saved && row < saved.Count && Item.Create(Model.Tables.Items, saved[row].Enabled, 1) is { } gone) slot = new(SlotName(row), gone, row, LockedFlags, 0x80) { Locked = true };
        SetDropdownState(item != null ? 1 : 0, row);
        Native.Show(row, slot, itemOf[row] != 0);
    }

    /// <summary>An item that is not there shows its picture alone.</summary>
    const int LockedFlags = 1;

    IReadOnlyList<ItemInfoSlot> Usable()
    {
        var all = new List<ItemInfoSlot>();
        if (Model == null) return all;
        var seen = new HashSet<int>();
        foreach (var carried in Carried())
        {
            if (carried?.Data is not { IsConsumable: true } data || !data.IsLevelAllowed(Model.Player.Level) || !seen.Add(data.Id) || FindPetItem(data.Id) is not { } item) continue;
            int count = CountPetItems(data.Id);
            all.Add(new(TypeName + ".carried." + data.Id.ToString(CultureInfo.InvariantCulture), item, 0, SlotFlags, 0x80) { CountText = count > 0 ? count.ToString(CultureInfo.InvariantCulture) : "" });
        }
        return all;
    }
}
