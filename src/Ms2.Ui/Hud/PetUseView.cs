using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>What the pet uses by itself, as its window holds it until it is confirmed: for each row the item and below which health it is
/// used.</summary>
public sealed class PetUseView : WindowView
{
    public const int Rows = ItemAutoUseOptionController.Rows, Whens = ItemAutoUseOptionController.Thresholds;
    public const string TitleLabel = "$s_itemautouse_title", NoneLabel = "$s_ms2godot_petuse_none", TakeLabel = "$s_ms2godot_petuse_take";

    /// <summary>What the window shows is other.</summary>
    public Action Moved = static () => { };
    /// <summary>A line that asks for an item, over each row.</summary>
    public string Caption { get; private set; } = "";
    /// <summary>The choices of a row, the last one for never.</summary>
    public IReadOnlyList<string> WhenLabels { get; private set; } = [];
    public void Name(string caption, IReadOnlyList<string> whens) => (Caption, WhenLabels) = (caption, whens);

    readonly ItemInfoSlot[] items = new ItemInfoSlot[Rows];
    readonly bool[] enabled = new bool[Rows], held = new bool[Rows];
    readonly int[] picked = new int[Rows];
    public ItemInfoSlot Item(int row) => items[row];
    /// <summary>The row holds an item, also one that has no picture to show.</summary>
    public bool Holds(int row) => held[row];
    /// <summary>The item of the row is there to be used, so that the choice can be made.</summary>
    public bool Enabled(int row) => enabled[row];
    public int Picked(int row) => picked[row];
    public string NameOf(ItemInfoSlot slot) => Model != null && slot?.Item is { } item ? ItemTooltip.PlainName(Model.Tables, item) : "";

    public void Show(int row, ItemInfoSlot item, bool holds) { (items[row], held[row]) = (item, holds); Moved(); }
    public void Enable(int row, bool on) { if (enabled[row] == on) return; enabled[row] = on; Moved(); }
    public void Pick(int row, int when)
    {
        if ((uint)when >= Whens || picked[row] == when) return;
        picked[row] = when;
        Moved();
    }

    // ---- for a finger, which drags nothing out of another window

    /// <summary>What the pet and the player carry that can go in a row; it is read when it is asked for.</summary>
    public Func<IReadOnlyList<ItemInfoSlot>> Usable = static () => [];
    public Action<int, int> Put = static (_, _) => { };

    // ---- what is reported

    public void Take(int row) => Tell("notifySlotUse", ItemAutoUseOptionController.SlotName(row), 1);
    public void Link(int row) => Tell("notifySlotShiftClick", ItemAutoUseOptionController.SlotName(row));
    public void Ok() => Tell("onClickOk");
}
