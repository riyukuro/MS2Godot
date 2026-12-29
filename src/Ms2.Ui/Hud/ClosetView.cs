using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The wardrobe of saved looks: its tabs, what the open one holds and which clothes it is for. <see cref="ClosetDialogController"/>
/// (uiclosetdialog.cpp) fills it and does what is reported.</summary>
public sealed class ClosetView : WindowView
{
    const string Key = "$s_closet_";
    public const string TitleLabel = Key + "title", KeyLabel = Key + "text_shortcutkey", NoLayerLabel = Key + "dropdown_equiplayer_default", ClearLabel = Key + "btn_clear", PutOnLabel = Key + "btn_puton", SaveLabel = Key + "btn_save",
        RenameLabel = Key + "menu_change_name", AddLabel = "$s_ms2godot_skillset_add", HelpHint = Key + "tooltip_btn_info", KeyHint = Key + "tooltip_btn_input", ClearHint = Key + "tooltip_btn_clear", PutOnHint = Key + "tooltip_btn_puton",
        SaveHint = Key + "tooltip_btn_save";
    static readonly string[] layers = ["$s_myInfo_game", "$s_myInfo_skin", "$s_myInfo_codi"];
    /// <summary>The number of the kinds of clothes, which stands for none chosen.</summary>
    public const int NoLayer = 3;
    public static string LayerLabel(int layer) => (uint)layer < (uint)layers.Length ? layers[layer] : NoLayerLabel;
    /// <summary>The flags an item's slot is built with (UIClosetDialog::BuildSlots).</summary>
    const int SlotFlags = 0x44d;

    public Action Moved = static () => { };

    readonly List<string> tabs = new();
    public IReadOnlyList<string> Tabs => tabs;
    /// <summary>The open tab's row, -1 for none.</summary>
    public int Current { get; private set; } = -1;
    public int MaxTabs { get; private set; } = 1;
    public bool CanAdd => tabs.Count < MaxTabs;
    /// <summary>How many kinds of clothes there are: gear, outfits and, where the game has it, the costume.</summary>
    public int Layers { get; private set; } = 2;
    public int Layer { get; private set; } = NoLayer;
    /// <summary>A tab that holds something keeps the kind it was saved with.</summary>
    public bool CanLayer { get; private set; }
    public bool CanClear { get; private set; }
    public string KeyName { get; private set; } = "";
    /// <summary>The next key that is pressed becomes the open tab's.</summary>
    public bool Asking { get; private set; }

    ClosetDialogController.ClosetCell[] cells = new ClosetDialogController.ClosetCell[ClosetDialogController.Groups.Length];
    readonly ItemInfoSlot[] slots = new ItemInfoSlot[ClosetDialogController.Groups.Length];
    public static int Count => ClosetDialogController.Groups.Length;
    /// <summary>What a place shows, null where the look has nothing.</summary>
    public ItemInfoSlot this[int group] => slots[group];
    /// <summary>The right hand's two-handed weapon in the left hand's place, a suit in the trousers'.</summary>
    public bool IsMirror(int group) => cells[group].Gray;
    public bool IsOwned(int group) => cells[group].Owned;
    /// <summary>What an empty place is for, as its picture is named.</summary>
    public static string KindOf(int group) => ItemModelTable.SlotName(ClosetDialogController.Groups[group]);

    public void SetTabs(IEnumerable<string> names, int most)
    {
        tabs.Clear();
        tabs.AddRange(names);
        MaxTabs = most;
        if (Current >= tabs.Count) Current = -1;
        Moved();
    }
    public void SetLayers(int count) => Layers = count;

    /// <summary>The open tab and what it holds. Whether the key field waits is told by <see cref="SetAsking"/> alone.</summary>
    public void Show(int row, ClosetDialogController.ClosetCell[] all, int layer, bool empty, string keyName)
    {
        (Current, Layer, CanLayer, CanClear, KeyName) = (row, layer, row >= 0 && empty, row >= 0 && !empty, keyName ?? "");
        SetCells(all);
    }
    public void SetCells(ClosetDialogController.ClosetCell[] all)
    {
        cells = all;
        for (int g = 0; g < slots.Length; g++) slots[g] = all[g].Item is { } item ? new ItemInfoSlot("slot" + g, item, g, SlotFlags, 0) : null;
        Moved();
    }
    public void SetLayer(int layer)
    {
        if (Layer == layer) return;
        Layer = layer;
        Moved();
    }
    /// <summary>The key field waits for a key and shows none, or has stopped waiting.</summary>
    public void SetAsking(bool on)
    {
        if (Asking == on) return;
        Asking = on;
        if (on) KeyName = "";
        Moved();
    }

    public override bool Members(ItemInfoSlot slot, List<(string Name, object Value)> into)
    {
        if (!base.Members(slot, into)) return false;
        if (!cells[slot.Index].Owned) into.Add(("disable", 1));
        if (cells[slot.Index].Gray) into.Add(("grayColor", 1));
        return true;
    }

    // ---- what is reported

    public Func<int, IDictionary<string, object>> SlotTip = static _ => null;
    public Action<int> TabPicked = static _ => { }, LayerPicked = static _ => { };
    public Action AddAsked = static () => { }, RenameAsked = static () => { }, ClearAsked = static () => { }, PutOnAsked = static () => { }, SaveAsked = static () => { }, KeyAsked = static () => { }, KeyLeft = static () => { };

    public void PickTab(int row) { if ((uint)row < (uint)tabs.Count && row != Current) TabPicked(row); }
    public void PickLayer(int layer) { if (CanLayer && (uint)layer < (uint)Layers && layer != Layer) LayerPicked(layer); }
    public void Add() { if (CanAdd) AddAsked(); }
    public void Rename(int row)
    {
        if ((uint)row >= (uint)tabs.Count) return;
        PickTab(row);
        RenameAsked();
    }
    public void Clear() { if (CanClear) ClearAsked(); }
    public void PutOn() => PutOnAsked();
    public void Save() => SaveAsked();
    public void AskKey() { if (!Asking && Current >= 0) KeyAsked(); }
    public void LeaveKey() { if (Asking) KeyLeft(); }
}
