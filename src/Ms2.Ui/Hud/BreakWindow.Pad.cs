using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The places of the dismantle and the donation window for the pad's focus.</summary>
public sealed partial class BreakWindow
{
    static readonly object choices = new(), lists = new();
    internal object PadPage => Open != BreakPart.None ? choices : lists;

    internal void PadPlaces(PadParts into)
    {
        void Part(BreakPart part) { var b = BoxOf(part); into.Add(part, 0, b.X, b.Y, b.Width, b.Height); }
        if (Open != BreakPart.None)
        {
            into.Begin();
            var list = ListBox;
            for (int i = 0; i < OpenChoices.Count; i++) into.Add(BreakPart.Choice, i, list.X, list.Y + 1 + i * ChoiceRow, list.Width, ChoiceRow);
            return;
        }
        if (Kind == BreakKind.Dismantle)
        {
            into.Begin();
            Part(BreakPart.Type);
            Part(BreakPart.Rank);
            Part(BreakPart.Many);
        }
        // an empty slot has nothing to do or show
        if (BagShown)
        {
            var scroll = scrolls[ItemBar];
            into.Begin(scroll.First > 0, scroll.First < scroll.Last);
            for (int i = 0; i < ShownRows * Columns; i++)
            {
                int at = scroll.First * Columns + i;
                if (at >= Slots.Count || ItemAt(Slots[at]) == 0) continue;
                var (x, y) = PlaceOf(new(BreakPart.Item, at));
                into.Add(BreakPart.Item, at, x, y, SlotSize, SlotSize);
            }
        }
        else Rows(BreakPart.Result, ResultBar, Result.Count);
        into.Begin();
        if (ButtonShown) Part(BreakPart.Submit);
        if (Kind == BreakKind.Dismantle) Rows(BreakPart.Preview, PreviewBar, Preview.Count);

        void Rows(BreakPart part, int bar, int count)
        {
            var scroll = scrolls[bar];
            into.Begin(scroll.First > 0, scroll.First < scroll.Last);
            for (int i = scroll.First; i < Math.Min(count, scroll.First + ShownRowsOfText); i++)
            {
                var (x, y) = PlaceOf(new(part, i));
                into.Add(part, i, x, y, SlotSize, SlotSize);
            }
        }
    }

    /// <summary>Where a listed item stands now, -1 for one that is not listed.</summary>
    internal int PlaceOfItem(long uid)
    {
        for (int i = 0; i < Slots.Count; i++) if (ItemAt(Slots[i]) == uid) return i;
        return -1;
    }

    internal BreakHit PadFirst => Open != BreakPart.None ? new(BreakPart.Choice, Math.Max(0, OpenChosen)) : lastOpen != BreakPart.None ? new(lastOpen) : new(BreakPart.Submit);
    BreakPart lastOpen;

    /// <summary>A part looks as under the mouse.</summary>
    internal void Light(BreakHit on, double x, double y)
    {
        (mouseX, mouseY) = (x, y);
        SetHover(on);
    }

    internal void PadClick(BreakHit on)
    {
        if (!Enabled(on)) return;
        if (on.Part is BreakPart.Type or BreakPart.Rank) lastOpen = on.Part;       // the mark comes back to it
        if (on.Part != BreakPart.Item) Click(on);
        else if (CanChange && ItemAt(BindingOf(on)) != 0) SlotUsed?.Invoke(BindingOf(on));
    }

    internal bool ScrollBy(BreakHit on, int rows) => scrolls[on.Part switch
    {
        BreakPart.Preview => PreviewBar,
        BreakPart.Result => ResultBar,
        _ => BagShown ? ItemBar : ResultBar,
    }].MoveTo(scrolls[on.Part == BreakPart.Preview ? PreviewBar : BagShown ? ItemBar : ResultBar].First + rows);
}
