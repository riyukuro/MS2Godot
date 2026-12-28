using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>What of the drawn window looks different.</summary>
[Flags]
public enum ScrollDirty
{
    None = 0,
    /// <summary>The page's pictures.</summary>
    Page = 1,
    Texts = 2,
    Slots = 4,
    Button = 8,
    /// <summary>The bag's items inside the window.</summary>
    Choices = 16,
    /// <summary>The light on the slot under the mouse.</summary>
    Light = 32,
    Close = 64,
    /// <summary>How many: the field and its steps.</summary>
    Count = 128,
    /// <summary>The item's values, their locks and the two sets of them.</summary>
    Values = 256,
    All = 511,
}

/// <summary>The rules of a scroll's window, the same for every layout: what it shows, and what a press does and when.</summary>
public abstract class ScrollWindowState : IScrollWindow
{
    /// <summary>A second press this soon belongs to the first one, whatever the button says by then.</summary>
    public const double DoublePress = 0.4;

    public Func<UiHost, AsObject> Opening = static _ => null;
    public Action Submit;
    /// <summary>An item of the bag, by its number, goes in or comes out.</summary>
    public Action<long> Picked;
    /// <summary>The player wants this many.</summary>
    public Action<int> Counted;
    /// <summary>A value is kept or let go; one of the two sets is marked.</summary>
    public Action<int> Kept, Chose;
    /// <summary>A question is on the screen.</summary>
    public Func<bool> Asked = static () => false;

    public ScrollBoard Board { get; private set; } = ScrollBoard.Empty;
    double pressed;

    public AsObject Open(UiHost host) => Opening(host);
    public virtual bool CoversStage => false;
    public virtual bool ListsBag => false;
    public virtual bool StepBack() => false;
    protected abstract void Mark(ScrollDirty what);
    public abstract void Wake();
    /// <summary>What the window shows is another; the mouse or the pad may be on it.</summary>
    protected virtual void Showed() { }

    public void Show(ScrollBoard board)
    {
        var was = Board;
        Board = board;
        var what = ScrollDirty.None;
        if (was.Page != board.Page || ReferenceEquals(was, ScrollBoard.Empty)) what |= ScrollDirty.Page | ScrollDirty.Texts | ScrollDirty.Slots;
        if (was.Title != board.Title || was.ItemName != board.ItemName || was.Longest != board.Longest || was.Gauge != board.Gauge || !was.Texts.SequenceEqual(board.Texts)) what |= ScrollDirty.Texts;
        // the same item can look different: its lock, its count
        what |= ScrollDirty.Slots;
        if (was.Label != board.Label || was.Price != board.Price || was.On != board.On || was.Waiting != board.Waiting) what |= ScrollDirty.Button;
        if (was.Count != board.Count || was.Waiting != board.Waiting) what |= ScrollDirty.Count;
        if (was.Values != board.Values || was.Choice != board.Choice || was.Waiting != board.Waiting) what |= ScrollDirty.Values;
        if (ListsBag && (was.Item != board.Item || was.Waiting != board.Waiting || !was.Choices.SequenceEqual(board.Choices))) what |= ScrollDirty.Choices;
        Mark(what);
        Showed();
    }

    public bool ButtonOn => Board.On && !Board.Waiting;
    /// <summary>Items can go in and come out.</summary>
    public bool CanChange => !Board.Waiting;

    /// <summary>The large button. A second press right after another does nothing, and neither does one beside an open question.</summary>
    public void Press()
    {
        bool twice = pressed > 0;
        pressed = DoublePress;
        Wake();                                              // the count runs even when nothing is drawn anew
        if (!twice && ButtonOn && !Asked()) Submit?.Invoke();
    }

    public void Pick(long uid) { if (uid != 0 && CanChange && !Asked()) Picked?.Invoke(uid); }

    // ---- the values

    public bool CanKeep => Board.Values is { Open: true } && CanChange;
    public void Keep(int row) { if (CanKeep && (uint)row < (uint)Board.Values.Count && !Asked()) Kept?.Invoke(row); }
    public void Choose(int set) { if (Board.Choice != null && set is 0 or 1 && CanChange && !Asked()) Chose?.Invoke(set); }

    // ---- how many

    public bool CanCount => Board.Count is { Open: true } && CanChange && !Asked();
    public void SetCount(long count)
    {
        if (!CanCount) return;
        int to = (int)Math.Clamp(count, Board.Count.Least, Board.Count.Most);
        if (to != Board.Count.Value) Counted?.Invoke(to);
    }
    public void AddCount(int by) { if (Board.Count is { } now) SetCount((long)now.Value + by); }

    /// <summary>The button at a place of the row (<see cref="ScrollPlan.CountSteps"/>).</summary>
    public void StepCount(int button)
    {
        if (Board.Count is not { } now) return;
        if (button == 0) SetCount(now.Least);
        else if (button == ScrollPlan.CountSteps.Length - 1) SetCount(now.Most);
        else AddCount(ScrollPlan.CountSteps[button]);
    }

    protected bool Runs => pressed > 0;
    protected void Step(double dt) => pressed = Math.Max(0, pressed - dt);
}
