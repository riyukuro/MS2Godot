using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The bag's items for the world chat as their window holds them, and the one the next message takes, -1 for none.</summary>
public sealed class SuperChatView : WindowView
{
    public Action Moved = static () => { };
    public IReadOnlyList<ItemInfoSlot> Items { get; private set; } = [];
    public int Chosen { get; private set; } = -1;

    public void Set(IReadOnlyList<ItemInfoSlot> items, int chosen) { (Items, Chosen) = (items, chosen); Moved(); }
    /// <summary>Chooses an item, or none when it is the chosen one.</summary>
    public void Choose(int index)
    {
        if ((uint)index >= (uint)Items.Count) return;
        Chosen = index == Chosen ? -1 : index;
        Moved();
    }
    public void Accept() => Tell("onOk");
}
