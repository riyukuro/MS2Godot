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
        if (Board.Values is { } values)
        {
            // a lock stands for its value's line, the box only without them
            if (values.Open) for (int i = 0; i < values.Count; i++) Part(new(ItemScrollPart.Keep, i));
            else Part(new(ItemScrollPart.Values));
            into.Begin();
        }
        if (Board.Choice != null)
        {
            for (int i = 0; i < 2; i++) { var b = BoxOf(new(ItemScrollPart.Set, i)); into.Add(ItemScrollPart.Set, i, b.X, b.Y, b.Width, Math.Min(b.Height, Plan.SetStep)); }
            into.Begin();
        }
        if (Board.Count is { Open: true })
        {
            Part(new(ItemScrollPart.Count));
            into.Begin();
            for (int i = 0; i < ScrollPlan.CountSteps.Length; i++) Part(new(ItemScrollPart.CountStep, i));
            into.Begin();
        }
        Part(new(ItemScrollPart.Submit));
    }

    /// <summary>The words over a set: which of the two it is.</summary>
    internal string SetName(int set)
    {
        string text = PadMenu.Plain((set == 0 ? Board.Choice?.Before : Board.Choice?.After)?.TrimStart()) ?? "";
        int end = text.IndexOf('\n');
        return end < 0 ? text : text[..end].Trim();
    }

    /// <summary>A part looks as under the mouse.</summary>
    internal void Light(ScrollHit on, double x, double y)
    {
        (mouseX, mouseY) = (x, y);
        SetHover(on);
    }
}
