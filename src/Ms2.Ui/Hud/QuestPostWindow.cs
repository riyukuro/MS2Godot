using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>A quest in the postbox. <see cref="Icon"/>: the sign's label, "epic", "event" or "world".</summary>
public sealed record QuestPostRow(int Quest, string Title, string Level, string Icon);

/// <summary>The window <see cref="QuestPostBoxDialogController"/> fills in place of the movie.</summary>
public interface IQuestPostWindow
{
    /// <summary>The window's clip on the stage of <paramref name="host"/>.</summary>
    AsObject Open(UiHost host);
    void SetRows(IReadOnlyList<QuestPostRow> rows);
}

public enum QuestPostPart { None, Panel, Bar, Close, Row, ScrollUp, ScrollDown, ScrollThumb, ScrollTrack }

/// <summary>A part of the quest postbox, and which row.</summary>
public readonly record struct QuestPostHit(QuestPostPart Part, int Index = 0)
{
    // the generated comparison goes through a comparer per type, which a release build compiles at the first open
    public bool Equals(QuestPostHit o) => Part == o.Part && Index == o.Index;
    public override int GetHashCode() => (int)Part << 16 ^ Index;
}

/// <summary>
/// The quest postbox drawn by the engine: a title bar, a list of quests with their sign, level and name, and a line under it. All
/// places are measured on the running movie of both data sets, in the movie's units. For fingers the rows are higher and fewer, and the
/// list is drawn along with the finger.
/// </summary>
public sealed partial class QuestPostWindow : IDrawnWindow, IQuestPostWindow
{
    public const double Width = 453, Height = 469.95, BarHeight = 42;
    public const double ListX = 11, ListY = 50, RowWidth = 403;
    /// <summary>What a row of the original takes, and what its picture fills of that.</summary>
    public const double RowStep = 34, RowHeight = 32;
    public const int MouseRows = 11;
    const double ThumbLength = 159.5;
    /// <summary>Ours: the rows for fingers.</summary>
    public const double FingerStep = 62;
    public const int FingerRows = 6;
    const double ListHeight = MouseRows * RowStep;
    static readonly ChatRect Panel = new(0, 0, Width, Height), CloseBox = new(416, 11, 26, 27), FingerClose = new(Width - 66, 0, 66, ListY);

    /// <summary>The movie's thumb is half the track for every list.</summary>
    public readonly ListScroll Scroll = new() { MinThumb = ThumbLength, MaxThumb = ThumbLength };
    public IReadOnlyList<QuestPostRow> Rows { get; private set; } = [];

    public Func<UiHost, AsObject> Opening;
    public Action CloseAsked, WindowDrag, WindowDrop;
    /// <summary>A row was clicked: the quest.</summary>
    public Action<int> Picked;
    public Action Changed { get; set; }

    public QuestPostHit Hover { get; private set; }
    public QuestPostHit Pressed { get; private set; }
    /// <summary>The row that was clicked last stays lit, as in the movie's list; -1 for none.</summary>
    public int Selected { get; private set; } = -1;

    public QuestPostWindow()
    {
        Scroll.Place(416, 52, 24, 25, 319);
        Scroll.Moved = () => Mark(true);
    }

    public AsObject Open(UiHost host) => Opening?.Invoke(host);

    public void SetRows(IReadOnlyList<QuestPostRow> rows)
    {
        Rows = rows;
        Selected = -1;
        Pressed = default;          // the row under a held button may be another quest now
        Scroll.SetRows(rows.Count, ShownRows);
        Mark(true);
    }

    /// <summary>The window is used with fingers.</summary>
    public bool Fingers
    {
        get => fingers;
        set
        {
            if (fingers == value) return;
            fingers = value;
            MouseGone();
            Scroll.SetRows(Rows.Count, ShownRows);
            Mark(true);
        }
    }
    bool fingers;

    public int ShownRows => fingers ? FingerRows : MouseRows;
    public double Step => fingers ? FingerStep : RowStep;
    /// <summary>The place of a shown row, counted from the first one in view.</summary>
    public ChatRect RowBox(int shown) => new(ListX, ListY + shown * Step - (!fingers && shown == MouseRows - 1 ? 1 : 0), RowWidth, Step - (RowStep - RowHeight));
    public ChatRect Close => fingers ? FingerClose : CloseBox;

    // ---- what needs drawing

    public bool Dirty { get; private set; } = true;
    /// <summary>The rows have to be drawn again; without it only what the mouse lights.</summary>
    public bool RowsChanged { get; private set; } = true;
    void Mark(bool rows)
    {
        RowsChanged |= rows;
        if (Dirty) return;
        Dirty = true;
        Changed?.Invoke();
    }
    public void MarkAll() => Mark(true);
    public void Drawn() => Dirty = RowsChanged = false;
    public void Wake() => Changed?.Invoke();

    // ---- what stands where

    public QuestPostHit HitTest(double x, double y)
    {
        if (!Panel.Has(x, y)) return default;
        if (Close.Has(x, y)) return new(QuestPostPart.Close);
        if (y < BarHeight) return new(QuestPostPart.Bar);
        if (!fingers)
            switch (Scroll.PartAt(x, y))
            {
                case ScrollPart.Up: return new(QuestPostPart.ScrollUp);
                case ScrollPart.Down: return new(QuestPostPart.ScrollDown);
                case ScrollPart.Thumb: return new(QuestPostPart.ScrollThumb);
                case ScrollPart.Track: return new(QuestPostPart.ScrollTrack);
            }
        int shown = y < ListY ? -1 : (int)((y - ListY) / Step), row = Scroll.First + shown;
        return shown >= 0 && shown < ShownRows && row < Rows.Count && RowBox(shown).Has(x, y) ? new(QuestPostPart.Row, row) : new(QuestPostPart.Panel);
    }

    /// <summary>A press on the part does something now.</summary>
    public bool Takes(QuestPostPart p) => p switch
    {
        QuestPostPart.ScrollUp => Scroll.First > 0,
        QuestPostPart.ScrollDown => Scroll.First < Scroll.Last,
        QuestPostPart.ScrollTrack or QuestPostPart.ScrollThumb => Scroll.Last > 0,
        _ => p != QuestPostPart.None,
    };

    /// <summary>The state of a part's picture.</summary>
    public string StateOf(QuestPostHit h)
    {
        if (!Takes(h.Part)) return "disabled";
        bool over = Hover == h, down = Pressed == h && (over || h.Part == QuestPostPart.ScrollThumb);
        string state = down ? "down" : over ? "over" : "up";
        return h.Part == QuestPostPart.Row && h.Index == Selected ? "selected_" + state : state;
    }

    // ---- the mouse

    bool barTaken;
    public bool Pressing => Pressed.Part != QuestPostPart.None;
    public bool Counting => Scroll.Repeating;
    public void Advance(double dt) => Scroll.Advance(dt);

    void Look(QuestPostHit hover, QuestPostHit pressed)
    {
        hover = Lights.Of(hover, pressed, default);
        if (hover == Hover && pressed == Pressed) return;
        (Hover, Pressed) = (hover, pressed);
        Mark(false);
    }

    public LitParts Lights { get; set; }

    public void MouseMove(double x, double y)
    {
        if (Scroll.Dragging) Scroll.Drag(y);       // the rest lights up under it all the same
        Look(HitTest(x, y), Pressed);
    }

    public void MouseGone() { LetGo(); Look(default, default); }
    public void PressedOutside() => LetGo();

    void LetGo()
    {
        Scroll.Release();
        if (barTaken) { barTaken = false; WindowDrop?.Invoke(); }
        Look(Hover, default);
    }

    static readonly PressSounds PartSounds = PressSounds.Of(
        (QuestPostPart.None, "no part"), (QuestPostPart.Panel, "the window's picture"), (QuestPostPart.Bar, "the title bar"),
        (QuestPostPart.ScrollTrack, "a scroll bar's track"));
    public PressSounds Sounds => PartSounds;
    public string PressSound(double x, double y) => HitTest(x, y).Part is var p && Takes(p) ? PartSounds[(int)p] : null;

    int QuestOf(QuestPostHit h) => h.Part == QuestPostPart.Row && h.Index < Rows.Count ? Rows[h.Index].Quest : 0;

    public void MouseDown(double x, double y)
    {
        MouseMove(x, y);
        if (!Takes(Hover.Part)) return;
        Look(Hover, Hover);
        switch (Hover.Part)
        {
            case QuestPostPart.Bar: barTaken = true; WindowDrag?.Invoke(); break;
            case QuestPostPart.ScrollUp: Scroll.Press(ScrollPart.Up, y); break;
            case QuestPostPart.ScrollDown: Scroll.Press(ScrollPart.Down, y); break;
            case QuestPostPart.ScrollThumb: Scroll.Press(ScrollPart.Thumb, y); break;
            case QuestPostPart.ScrollTrack: Scroll.Press(ScrollPart.Track, y); break;
        }
    }

    public void MouseUp(double x, double y, bool shift = false)
    {
        var from = Pressed;
        LetGo();
        MouseMove(x, y);
        // a press is for the quest it began on: a new list let it go (SetRows)
        if (from.Part != QuestPostPart.None && Hover == from) Click(from);
    }

    public void Click(QuestPostHit h)
    {
        switch (h.Part)
        {
            case QuestPostPart.Close: CloseAsked?.Invoke(); break;
            case QuestPostPart.Row when QuestOf(h) is not 0 and var quest:
                Selected = h.Index;
                Mark(false);
                Picked?.Invoke(quest);
                break;
        }
    }

    public void RightDown(double x, double y) { }
    public void RightUp(double x, double y) { }

    static bool OnList(double x, double y) => x >= ListX && x < Width - ListX && y >= ListY && y < ListY + ListHeight;

    public bool Wheel(double x, double y, int steps)
    {
        if (!OnList(x, y)) return false;
        Scroll.Wheel(steps);
        MouseMove(x, y);
        return true;
    }

    /// <summary>How far one step of the wheel moves what lies at a place, 0 where nothing is to scroll.</summary>
    public double WheelRow(double x, double y) => OnList(x, y) && Scroll.Last > 0 ? Step : 0;
}
