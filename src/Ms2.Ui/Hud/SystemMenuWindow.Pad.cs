using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The Esc menu's places for the pad's focus.</summary>
public sealed partial class SystemMenuWindow
{
    internal void PadPlaces(PadParts into)
    {
        void Box() { var (x, y, w, h) = ChannelBox; into.Add(SystemMenuSpot.Box, 0, x, y, w, h); }
        into.Begin();
        if (ListOpen)
        {
            Box();
            into.Begin(Scroll.First > 0, Scroll.First < Scroll.Last);
            for (int i = 0; i < RowsShown; i++) into.Add(SystemMenuSpot.Row, Scroll.First + i, BoxX + RowX, List.Y + 1 + i * RowHeight, RowWidth, RowHeight);
            return;
        }
        for (int i = 0; i < Entries.Count; i++)
        {
            // the box covers the line below the channels
            if (BoxOpen && i == ChannelLine + 1) { Box(); continue; }
            var (x, y, w, h) = EntryBox(i);
            into.Add(SystemMenuSpot.Entry, i, x, y, w, h);
        }
    }

    static readonly object list = new(), lines = new();
    bool chose;
    internal object PadPage { get { chose |= BoxOpen; return ListOpen ? list : lines; } }
    internal SystemMenuHit PadFirst => ListOpen ? new(SystemMenuSpot.Row, Chosen) : BoxOpen ? new(SystemMenuSpot.Box) : new(SystemMenuSpot.Entry, chose ? ChannelLine : 0);

    internal void Light(SystemMenuHit on, double x, double y)
    {
        (mouseX, mouseY) = (x, y);
        SetHover(on);
    }

    internal void PadClick(SystemMenuHit on)
    {
        // no pointer stands over the lines: one press opens the list, and the pick closes the box with it
        if (on.Part == SystemMenuSpot.Entry && Entries[on.Index] == SystemMenuEntry.Channel && !Waits) { ShowBox(true); ShowList(true); return; }
        Click(on);
        if (on.Part == SystemMenuSpot.Row) ShowBox(false);
    }

    internal bool PadBack()
    {
        if (!BoxOpen) return false;
        ShowBox(false);
        return true;
    }

    internal bool ScrollBy(int rows) => ListOpen && Scroll.MoveTo(Scroll.First + rows);
}

/// <summary>The Esc menu with the pad.</summary>
public sealed partial class SystemMenuWindowHost
{
    static SystemMenuHit HitOf(in PadPart p) => new((SystemMenuSpot)p.Kind, p.Index);

    protected override bool HasPadPlaces => true;
    protected override object PadPage => Window.PadPage;
    protected override void PadPlaces(PadParts into) => Window.PadPlaces(into);
    protected override (int Kind, int Index) PadFirst => ((int)Window.PadFirst.Part, Window.PadFirst.Index);
    protected override long PadThing(in PadPart p) => (SystemMenuSpot)p.Kind == SystemMenuSpot.Entry ? (long)Window.Entries[p.Index] + 1 : 0;
    protected override void PadLight(in PadPart p) => Window.Light(HitOf(p), p.MiddleX, p.MiddleY);
    protected override string PadWord(in PadPart p) => (SystemMenuSpot)p.Kind switch
    {
        SystemMenuSpot.Box or SystemMenuSpot.Row => PadOwn("choose"),
        SystemMenuSpot.Entry when Window.Entries[p.Index] == SystemMenuEntry.Channel => PadOwn("choose"),
        _ => base.PadWord(p),
    };
    protected override void PadPress(in PadPart p, PadMenu menu) => Window.PadClick(HitOf(p));
    protected override string PadItemSlot(in PadPart p) => null;
    protected override bool PadCancel() => Window.PadBack();
    protected override bool PadScroll(in PadPart p, int rows) => Window.ScrollBy(rows);
}
