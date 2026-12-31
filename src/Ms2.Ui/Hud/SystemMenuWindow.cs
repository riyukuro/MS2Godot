using Dirty = Ms2.Ui.Hud.SystemMenuState.Dirty;

namespace Ms2.Ui.Hud;

public enum SystemMenuSpot { None, Body, Entry, Box, Row, ListUp, ListDown, ListThumb, ListTrack }

public readonly record struct SystemMenuHit(SystemMenuSpot Part, int Index = 0)
{
    // the generated comparison goes through a comparer per type, which a release build compiles at the first open
    public bool Equals(SystemMenuHit o) => Part == o.Part && Index == o.Index;
    public override int GetHashCode() => (int)Part << 16 ^ Index;
}

/// <summary>
/// The Esc menu for a mouse, in the original's places (uisystemmenudialog): seven lines, the first only where the field has a way out.
/// The channel line shows a box with the player's channel below itself, and the box a list of all channels.
/// </summary>
public sealed partial class SystemMenuWindow : SystemMenuState, IDrawnWindow
{
    public const double Width = 282, WholeHeight = 372, Pitch = 42, EntryX = 10, EntryY = 56, EntryWidth = 262, EntryHeight = 42, ResumeGap = 10;
    /// <summary>The box and the list of the channels.</summary>
    public const double BoxX = 55, BoxWidth = 180, BoxHeight = 30, ListGap = 31, RowHeight = 26, RowX = 1, BarX = 155, BarWidth = 24, ArrowHeight = 25;
    public const int MostRows = 10;
    const double ListTrack = MostRows * RowHeight - 2 * ArrowHeight;

    public Action Changed { get; set; }

    /// <summary>What shows is in the middle. The movie counts the hidden way out too (its height is 372 with and without it), which puts
    /// the shorter menu half a line above the middle.</summary>
    public override (double Width, double Height) CentredSize => (Width, Height);
    /// <summary>The line out of the field came or went.</summary>
    public Action HeightChanged = static () => { };
    public double Height => WholeHeight - (Entries.Count == 7 ? 0 : Pitch);

    Dirty dirty = Dirty.All;
    protected override void Mark(Dirty what)
    {
        if (what == Dirty.None) return;
        bool first = dirty == Dirty.None;
        dirty |= what;
        if (first) Changed?.Invoke();
    }
    public void Wake() => Changed?.Invoke();
    bool IDrawn.Dirty => dirty != Dirty.None;
    public void MarkAll() { dirty = Dirty.All; Changed?.Invoke(); }
    public Dirty TakeDirty() { var d = dirty; dirty = Dirty.None; return d; }

    // ---- places

    public (double X, double Y, double Width, double Height) EntryBox(int index) =>
        (EntryX, EntryY + index * Pitch + (Entries[index] == SystemMenuEntry.Resume ? ResumeGap : 0), EntryWidth, EntryHeight);
    int ChannelLine => LeaveText == null ? 0 : 1;
    public (double X, double Y, double Width, double Height) ChannelBox => (BoxX, EntryY + (ChannelLine + 1) * Pitch, BoxWidth, BoxHeight);

    /// <summary>The list's bar; its thumb is half the track, however long the list is.</summary>
    public readonly ListScroll Scroll = new() { MinThumb = ListTrack / 2, MaxThumb = ListTrack / 2 };
    public int RowsShown => Math.Min(MostRows, Channels.Count);
    public bool HasBar => Channels.Count > MostRows;
    public (double X, double Y, double Width, double Height) List => (BoxX, ChannelBox.Y + ListGap, BoxWidth, RowsShown * RowHeight + 2);
    public double RowWidth => HasBar ? BarX - RowX : BoxWidth - 2 * RowX;

    static bool In(double x, double y, (double X, double Y, double Width, double Height) b) => x >= b.X && y >= b.Y && x < b.X + b.Width && y < b.Y + b.Height;

    public SystemMenuHit HitTest(double x, double y)
    {
        if (ListOpen && In(x, y, List))
        {
            if (HasBar && Scroll.PartAt(x, y) is not ScrollPart.None and var part)
                return new(part switch { ScrollPart.Up => SystemMenuSpot.ListUp, ScrollPart.Down => SystemMenuSpot.ListDown, ScrollPart.Thumb => SystemMenuSpot.ListThumb, _ => SystemMenuSpot.ListTrack });
            return x - BoxX >= RowX + RowWidth ? new(SystemMenuSpot.Body)
                : new(SystemMenuSpot.Row, Scroll.First + Math.Clamp((int)((y - List.Y - 1) / RowHeight), 0, RowsShown - 1));
        }
        if (BoxOpen && In(x, y, ChannelBox)) return new(SystemMenuSpot.Box);
        if (!In(x, y, (0, 0, Width, Height))) return default;
        for (int i = 0; i < Entries.Count; i++)
            if (In(x, y, EntryBox(i))) return new(SystemMenuSpot.Entry, i);
        return new(SystemMenuSpot.Body);
    }

    // ---- the choice of a channel

    /// <summary>The channel line was pressed: the box below it shows.</summary>
    public bool BoxOpen { get; private set; }
    public bool ListOpen { get; private set; }

    void ShowBox(bool on)
    {
        if (!on) ShowList(false);
        if (on == BoxOpen) return;
        BoxOpen = on;
        Mark(Dirty.Channel | Dirty.Entries);
    }

    void ShowList(bool on)
    {
        on &= Channels.Count > 0;
        if (on == ListOpen) return;
        ListOpen = on;
        if (on) Scroll.MoveTo(Math.Clamp(Scroll.First, Math.Max(0, Chosen - RowsShown + 1), Chosen));
        else Scroll.Release();
        Mark(Dirty.Channel | Dirty.List);
    }

    public override bool StepBack()
    {
        if (!BoxOpen) return false;
        if (ListOpen) ShowList(false); else ShowBox(false);
        if (hover.Part != SystemMenuSpot.None) SetHover(HitTest(mouseX, mouseY));
        return true;
    }

    public override void Show(string leaveText, bool redCircle)
    {
        base.Show(leaveText, redCircle);
        PlaceList();
        HeightChanged();
    }

    public override void SetChannels(IReadOnlyList<SystemMenuChannel> rows, int chosen, string prefix)
    {
        bool same = rows.Count == Channels.Count;
        for (int i = 0; same && i < rows.Count; i++) same = rows[i].Id == Channels[i].Id;
        base.SetChannels(rows, chosen, prefix);
        PlaceList();
        // the rows moved under the mouse: what is held or marked is another channel now
        if (!same && (hover.Part == SystemMenuSpot.Row || pressed.Part == SystemMenuSpot.Row)) { SetPressed(default); SetHover(HitTest(mouseX, mouseY)); }
        if (rows.Count == 0) ShowList(false);
    }

    void PlaceList()
    {
        Scroll.Place(BoxX + BarX, List.Y + 1, BarWidth, ArrowHeight, ListTrack);
        Scroll.SetRows(Channels.Count, MostRows);
    }

    // ---- the mouse

    SystemMenuHit hover, pressed;
    double mouseX, mouseY;
    public SystemMenuHit Hover => hover;
    public SystemMenuHit Pressed => pressed;
    public bool Pressing => pressed.Part != SystemMenuSpot.None;
    public bool Counting => Scroll.Repeating;
    public void Advance(double dt) { if (Counting) Scroll.Advance(dt); }

    public SystemMenuWindow() => Scroll.Moved = () => Mark(Dirty.List);

    static Dirty PartDirty(SystemMenuHit h) => h.Part switch
    {
        SystemMenuSpot.Entry => Dirty.Entries,
        SystemMenuSpot.Box => Dirty.Channel,
        >= SystemMenuSpot.Row => Dirty.List,
        _ => Dirty.None,
    };

    void SetHover(SystemMenuHit to)
    {
        to = Lights.Of(to, pressed, default);
        if (to == hover) return;
        Mark(PartDirty(hover) | PartDirty(to));
        hover = to;
    }

    void SetPressed(SystemMenuHit to)
    {
        if (to == pressed) return;
        Mark(PartDirty(pressed) | PartDirty(to));
        pressed = to;
    }

    static readonly PressSounds PartSounds = PressSounds.Of((SystemMenuSpot.None, "no part"), (SystemMenuSpot.Body, "the menu's picture"));
    public PressSounds Sounds => PartSounds;
    public string PressSound(double x, double y) => HitTest(x, y) is var h && Enabled(h) ? PartSounds[(int)h.Part] : null;
    public bool Enabled(SystemMenuHit h) => h.Part != SystemMenuSpot.None && !Waits;

    public LitParts Lights { get; set; }

    public void MouseMove(double x, double y)
    {
        (mouseX, mouseY) = (x, y);
        if (Scroll.Dragging) Scroll.Drag(y);       // the rest lights up under it all the same
        SetHover(HitTest(x, y));
    }

    void LetGo() { SetPressed(default); Scroll.Release(); }
    public void MouseGone() { SetHover(default); LetGo(); }
    public void PressedOutside() => ShowList(false);

    static bool OfChannels(SystemMenuHit h) => h.Part >= SystemMenuSpot.Box;

    public void MouseDown(double x, double y)
    {
        MouseMove(x, y);
        // a press beside the open list only closes it
        if (ListOpen && !OfChannels(hover)) { ShowList(false); return; }
        if (!Enabled(hover)) return;
        SetPressed(hover);
        if (hover.Part is >= SystemMenuSpot.ListUp and var part)
            Scroll.Press(part switch { SystemMenuSpot.ListUp => ScrollPart.Up, SystemMenuSpot.ListDown => ScrollPart.Down, SystemMenuSpot.ListThumb => ScrollPart.Thumb, _ => ScrollPart.Track }, y);
    }

    public void MouseUp(double x, double y, bool shift)
    {
        var from = pressed;
        LetGo();
        MouseMove(x, y);
        if (from.Part == SystemMenuSpot.None || hover != from) return;
        Click(from);
    }

    void Click(SystemMenuHit on)
    {
        switch (on.Part)
        {
            case SystemMenuSpot.Entry when Entries[on.Index] == SystemMenuEntry.Channel: if (!Waits) ShowBox(!BoxOpen); break;
            case SystemMenuSpot.Entry: PickEntry(Entries[on.Index]); break;
            case SystemMenuSpot.Box: if (!Waits) ShowList(!ListOpen); break;
            case SystemMenuSpot.Row: ShowList(false); PickChannel(on.Index); SetHover(HitTest(mouseX, mouseY)); break;
        }
    }

    public void RightDown(double x, double y) { }
    public void RightUp(double x, double y) { }

    bool OnList(double x, double y) => ListOpen && In(x, y, List);
    /// <summary>How far one step of the wheel moves what lies at a place, 0 where nothing is to scroll.</summary>
    public double WheelRow(double x, double y) => OnList(x, y) && HasBar ? RowHeight : 0;
    public bool Wheel(double x, double y, int steps)
    {
        if (!OnList(x, y)) return false;
        if (HasBar) Scroll.Wheel(steps);
        MouseMove(x, y);
        return true;
    }
}
