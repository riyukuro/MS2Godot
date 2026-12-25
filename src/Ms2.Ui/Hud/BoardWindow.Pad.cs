using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The places of the limit break and the transfer window for the pad's focus.</summary>
public sealed partial class BoardWindow
{
    /// <summary>The items, and the button while it is lit.</summary>
    internal void PadPlaces(PadParts into)
    {
        into.Begin(ItemScroll.First > 0, ItemScroll.First < ItemScroll.Last);
        int first = ItemScroll.First * Columns;
        for (int i = 0; i < ShownSlots && first + i < Items.Count; i++)
        {
            var (x, y) = SlotPlace(i);
            into.Add(BoardPart.Item, first + i, x, y, SlotSize, SlotSize);
        }
        into.Begin();
        if (Phase != BoardPhase.Empty) into.Add(BoardPart.Submit, 0, ButtonX, ButtonY, ButtonWidth, ButtonHeight);
    }

    /// <summary>A part looks as under the mouse.</summary>
    internal void Light(BoardHit on, double x, double y)
    {
        (mouseX, mouseY) = (x, y);
        SetHover(on);
    }

    internal bool ScrollBy(int rows) => ItemScroll.MoveTo(ItemScroll.First + rows);
}
