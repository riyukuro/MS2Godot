using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>What the appraise of a treasure map shows, for a mouse and for fingers: the maps of the bag, the one that was picked or what
/// came of it, and the button below. <see cref="ItemTreasureMapDialogController"/> fills it and takes what it reports.</summary>
public sealed class ItemTreasureMapView : WindowView
{
    public const string PickEvent = "onPick", PressEvent = "onSubmit";

    public Action Moved = static () => { };

    /// <summary>The maps, in the order of the bag.</summary>
    public IReadOnlyList<ItemInfoSlot> Items { get; private set; } = [];
    /// <summary>The map whose slot is marked, -1 for none.</summary>
    public int Picked { get; private set; } = -1;
    /// <summary>What stands in the slot on the board: the picked map, or the item it became; null for nothing.</summary>
    public ItemInfoSlot Shown { get; private set; }
    /// <summary>The light goes round the slot: for all but the item a map became.</summary>
    public bool Lit { get; private set; } = true;
    /// <summary>The name of what is shown and what its appraise costs; empty while there is nothing to say.</summary>
    public string Title { get; private set; } = "";
    public string Price { get; private set; } = "";
    /// <summary>What the window is for, in the words of a free or a paid appraise.</summary>
    public string Note { get; private set; } = "";
    /// <summary>What the button says, and whether it takes a press.</summary>
    public string Label { get; private set; } = "";
    public bool Ready { get; private set; }
    /// <summary>The answer to an appraise is awaited.</summary>
    public bool Waits { get; private set; }
    /// <summary>How many maps became an item since the window opened: the stamp's light runs with each.</summary>
    public int Stamps { get; private set; }

    public void SetItems(IReadOnlyList<ItemInfoSlot> items, int picked) { (Items, Picked) = (items, picked); Moved(); }
    public void SetPicked(int picked) { if (picked == Picked) return; Picked = picked; Moved(); }

    /// <summary>What a page writes over the window: the window with a mouse has no title.</summary>
    public string Heading = "";
    public void SetBoard(ItemInfoSlot shown, bool lit, string title, string price, string note, string label, bool ready, bool waits, int stamps)
    {
        (Shown, Lit, Title, Price, Note, Label, Ready, Waits, Stamps) = (shown, lit, title, price, note, label, ready, waits, stamps);
        Moved();
    }

    public void Pick(int index) { if (index >= 0 && index < Items.Count) Tell(PickEvent, index); }
    public void Press() { if (Ready) Tell(PressEvent); }
}
