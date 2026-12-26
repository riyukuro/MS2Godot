using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The places of a scroll's window for the pad's focus: the slots with something in them, how many, the button.</summary>
public sealed partial class ScrollWindow
{
    internal void PadPlaces(PadParts into)
    {
        void Part(ScrollHit h) { var b = BoxOf(h); into.Add(h.Part, h.Index, b.X, b.Y, b.Width, b.Height); }
        into.Begin();
        for (int i = 0; i < Board.Slots.Count; i++) if (ItemOf(new(ItemScrollPart.Slot, i)) != 0 || Board.Slots[i].Shows != null) Part(new(ItemScrollPart.Slot, i));
        into.Begin();
        if (Board.Count is { Open: true })
        {
            Part(new(ItemScrollPart.Count));
            into.Begin();
            for (int i = 0; i < ScrollPlan.CountSteps.Length; i++) Part(new(ItemScrollPart.CountStep, i));
            into.Begin();
        }
        Part(new(ItemScrollPart.Submit));
    }

    /// <summary>A part looks as under the mouse.</summary>
    internal void Light(ScrollHit on, double x, double y)
    {
        (mouseX, mouseY) = (x, y);
        SetHover(on);
    }
}
