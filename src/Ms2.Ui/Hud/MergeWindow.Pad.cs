using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The places of the item merge window for the pad's focus.</summary>
public sealed partial class MergeWindow
{
    static readonly object lists = new(), values = new();
    internal object PadPage => Merging && Outcome.Choice ? values : lists;

    internal void PadPlaces(PadParts into)
    {
        void Part(MergeHit h) { var b = BoxOf(h); into.Add(h.Part, h.Index, b.X, b.Y, b.Width, b.Height); }
        if (Merging)
        {
            if (Phase == MergePhase.Outcome && Outcome.Choice)
            {
                into.Begin();
                for (int i = 0; i < 2; i++) Part(new(MergePart.Value, i));
            }
            into.Begin();
            Part(new(MergePart.Submit));
            return;
        }
        List(MergePart.Item);
        if (CrystalsShown) List(MergePart.Crystal);
        // what lies in the moulds tells what it is
        into.Begin();
        if (BindingOf(new(MergePart.Picked)) != null) Part(new(MergePart.Picked));
        for (int i = 0; i < ShownNeeds.Count; i++) Part(new(MergePart.Need, i));
        into.Begin();
        Part(new(MergePart.Submit));

        void List(MergePart part)
        {
            var (scroll, all) = (scrolls[part == MergePart.Crystal ? CrystalBar : ItemBar], SlotsOf(part));
            into.Begin(scroll.First > 0, scroll.First < scroll.Last);
            for (int i = scroll.First * Columns; i < Math.Min(all.Count, (scroll.First + ShownRows) * Columns); i++) Part(new(part, i));
        }
    }

    /// <summary>Where an item of a list stands now, -1 for one that is not in it.</summary>
    internal int PlaceOfItem(MergePart part, long uid)
    {
        var all = SlotsOf(part);
        for (int i = 0; i < all.Count; i++) if (ItemAt(all[i]) == uid) return i;
        return -1;
    }

    internal MergeHit PadFirst => Merging ? Outcome.Choice && Phase == MergePhase.Outcome ? new(MergePart.Value, KeepNew ? 1 : 0) : new(MergePart.Submit)
        : CrystalsShown && Board.Crystals.Count > 0 ? new(MergePart.Crystal) : new(MergePart.Item);

    /// <summary>A part looks as under the mouse.</summary>
    internal void Light(MergeHit on, double x, double y)
    {
        (mouseX, mouseY) = (x, y);
        SetHover(on);
    }

    internal bool ScrollBy(MergeHit on, int rows)
    {
        var scroll = scrolls[on.Part switch { MergePart.Item => ItemBar, MergePart.Crystal => CrystalBar, _ => PreviewBar }];
        return scroll.MoveTo(scroll.First + rows);
    }
}
