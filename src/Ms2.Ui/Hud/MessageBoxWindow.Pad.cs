using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The message box's places for the pad's focus. A press does what a click does, with the same pause after an answer.</summary>
public partial class MessageBoxWindow
{
    /// <summary>The rows of the open list, else every part a click does something on, a line of buttons as one area.</summary>
    internal void PadPlaces(PadParts into)
    {
        if (Laid is not { } laid || Box is not { Open: true } box) return;
        into.Begin();
        if (ListOpen)
        {
            for (int i = 0; i < box.Rows.Count; i++) { var (x, y, width) = RowPlace(i); into.Add(BoxSpot.Row, i, x, y, width, RowHeight); }
            return;
        }
        foreach (var p in laid.Places)
            if (SpotOf(p.Of.Item) is not BoxSpot.None and not BoxSpot.Button and var spot) into.Add(spot, p.Of.Index, p.X, p.Y, p.Width, p.Height);
        into.Begin();
        foreach (var p in laid.Places)
            if (SpotOf(p.Of.Item) == BoxSpot.Button) into.Add(BoxSpot.Button, p.Of.Index, p.X, p.Y, p.Width, p.Height);
    }

    /// <summary>Where the pad begins: the line to fill in; else the button Escape answers with, which changes nothing. Ours: also where
    /// the Enter key says yes, as when a rare item is sold or bag slots are bought. A list of buttons (the options' reset) has the one
    /// that only closes it at its end, and Escape answers with none of them.</summary>
    internal BoxHit PadFirst
    {
        get
        {
            if (Box is not { } box) return default;
            if (ListOpen) return new(BoxSpot.Row, box.Chosen);
            if (box.Entries.Count > 0 && typing.Length > 0) return new(BoxSpot.Input);
            int no = box.Data.YesIsFree ? 0 : box.EscapeResult, last = 0;
            foreach (var p in Laid?.Places ?? [])
            {
                if (SpotOf(p.Of.Item) != BoxSpot.Button) continue;
                if (p.Of.Index == no) return new(BoxSpot.Button, no);
                last = Math.Max(last, p.Of.Index);
            }
            return new(BoxSpot.Button, no < 0 ? last : 0);      // or the only button
        }
    }

    /// <summary>A part looks as under the mouse.</summary>
    internal void Light(BoxHit on, double x, double y)
    {
        if (Keyed && on == lit) return;
        Unkey();
        (mouseX, mouseY) = (x, y);
        SetHover(on);
        if (on == lit) return;
        lit = on;
        if (Box is not { Data.Guarded: true } box) return;
        chosen = Weighs(on) ? box.Data.GuardSeconds : 0;
        if (chosen > 0) Wake();
    }

    /// <summary>The part the pad stands on.</summary>
    BoxHit lit;
    /// <summary>A guarded box's "yes" and its check take the pad's press only after the same wait again: a step to the side and a jump are no answer.</summary>
    double chosen;
    static bool Weighs(BoxHit on) => on is { Part: BoxSpot.Button, Index: 0 } or { Part: BoxSpot.Check };

    internal void PadClick(BoxHit on)
    {
        if (Waits || chosen > 0 && Weighs(on)) return;
        FinishComposing();
        if (on.Part != BoxSpot.Input) { Click(on); return; }
        // how many are bought or sold is given with left and right; the answer is a button, so a second press in a hurry sells nothing
        if (Box is { Counts: false }) FocusEntry(on.Index);
    }

    internal bool PadCloseList()
    {
        if (!ListOpen) return false;
        SetList(false);
        return true;
    }

    internal bool ScrollBy(int rows)
    {
        int first = scroll.First;
        scroll.MoveTo(first + rows);
        return scroll.First != first;
    }
}
