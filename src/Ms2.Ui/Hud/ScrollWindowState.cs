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
    All = 127,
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
        if (was.Title != board.Title || was.ItemName != board.ItemName || !was.Texts.SequenceEqual(board.Texts)) what |= ScrollDirty.Texts;
        // the same item can look different: its lock, its count
        what |= ScrollDirty.Slots;
        if (was.Label != board.Label || was.Price != board.Price || was.On != board.On || was.Waiting != board.Waiting) what |= ScrollDirty.Button;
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

    protected bool Runs => pressed > 0;
    protected void Step(double dt) => pressed = Math.Max(0, pressed - dt);
}
