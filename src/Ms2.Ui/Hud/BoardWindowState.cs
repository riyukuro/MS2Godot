using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>What of the drawn board window looks different.</summary>
[Flags]
public enum BoardDirty
{
    None = 0,
    /// <summary>The board's or the film's frame.</summary>
    Motion = 1,
    /// <summary>Another item on the board.</summary>
    Info = 2,
    /// <summary>The counts and the fee.</summary>
    Values = 4,
    Button = 8,
    Items = 16,
    ItemBar = 32,
    /// <summary>The light on the slot under the mouse.</summary>
    Light = 64,
    All = 127,
}

/// <summary>Where the window is: no item, an item with its price, the item that was paid for and made.</summary>
public enum BoardPhase { Empty, Chosen, Done }

/// <summary>
/// The rules of the limit break and the transfer window, the same for every layout: what is on the board, what the button does and
/// when, and the board's frames. The frames are the original board's: without an item it stands at 12, an item brings it to 29,
/// the answer to 44.
/// </summary>
public abstract class BoardWindowState : IBoardWindow
{
    public const int EmptyRest = 12, ChooseFrom = 13, ChooseRest = 29, FilmFrom = 30, FilmRest = 44;
    /// <summary>The burst runs on after the board has come to rest.</summary>
    public const int FilmTicks = 60;
    public const double Rate = 60, LongestStep = 0.1;
    /// <summary>How late an answer to a chosen item is before the button shows it.</summary>
    public const double WaitShows = 0.25;
    /// <summary>A second press this soon belongs to the first one, whatever the button says by then.</summary>
    public const double DoublePress = 0.4;

    protected BoardWindowState(BoardKind kind) => Kind = kind;

    public BoardKind Kind { get; }

    public Func<UiHost, AsObject> Opening = static _ => null;
    /// <summary>An item of the list is chosen.</summary>
    public Action<long> Choose;
    /// <summary>The button, with the item on the board.</summary>
    public Action<long> Pay;
    /// <summary>The button after the result, with the item that was on the board.</summary>
    public Action<long> Again;
    /// <summary>What the server still has to answer.</summary>
    public Func<BoardWait> Wait = static () => BoardWait.None;

    readonly List<string> items = new();
    double frame, film = -1, waited, pressed;
    int rest = EmptyRest;
    BoardWait last;

    public BoardPhase Phase { get; private set; }
    /// <summary>The board's frame.</summary>
    public int Frame => (int)frame;
    /// <summary>Ticks since the answer came, -1 without one.</summary>
    public int Film => (int)Math.Floor(film);
    public BoardInfo Shown { get; private set; }
    public IReadOnlyList<string> Items => items;
    /// <summary>The item with the mark, 0 for none.</summary>
    public long Marked { get; private set; }
    public long Uid => Shown?.Uid ?? 0;

    AsObject IBoardWindow.Open(UiHost host) => Opening(host);

    // ---- what a layout does about a change

    protected abstract void Mark(BoardDirty what);
    /// <summary>The window has to count time from now on.</summary>
    public abstract void Wake();
    /// <summary>One slot is filled again.</summary>
    protected abstract void SlotFilled(string binding);
    /// <summary>The list is another one.</summary>
    protected virtual void ListsChanged() { }
    /// <summary>What lies under the mouse may have moved.</summary>
    protected virtual void Moved() { }

    // ---- what the controller tells

    public void Start() => Empty();
    public void Reset() => Empty();

    void Empty()
    {
        (Phase, Shown, Marked) = (BoardPhase.Empty, null, 0);
        (frame, rest, film) = (0, EmptyRest, -1);
        Mark(BoardDirty.All);
        Moved();
    }

    public void SetItems(IReadOnlyList<string> bindings)
    {
        items.Clear();
        if (bindings != null) items.AddRange(bindings);
        Mark(BoardDirty.Items | BoardDirty.ItemBar);
        ListsChanged();
        Moved();
    }

    public void Show(BoardInfo info)
    {
        if (info == null) return;
        (Phase, Shown, Marked) = (BoardPhase.Chosen, info, info.Uid);
        (frame, rest, film) = (ChooseFrom, ChooseRest, -1);
        Mark(BoardDirty.All);
        Moved();
    }

    public void Update(BoardInfo info)
    {
        if (Shown == null || info == null || info.Uid != Shown.Uid || Phase != BoardPhase.Chosen) return;
        Shown = info;
        Mark(BoardDirty.Values);
        Moved();
    }

    /// <summary>The item that stays marked beside the result: a limit break's is still in the list, a transferred one is used up.</summary>
    long Kept => Kind == BoardKind.LimitBreak ? Uid : 0;

    public void Result()
    {
        if (Shown == null) return;
        (Phase, Marked) = (BoardPhase.Done, Kept);
        (frame, rest, film) = (FilmFrom, FilmRest, 0);
        Mark(BoardDirty.All);
        Moved();
    }

    public void SlotChanged(string binding) { if (binding != null) SlotFilled(binding); }

    // ---- what a click does

    /// <summary>The answer is late enough to show.</summary>
    bool Held => last == BoardWait.Pay || last != BoardWait.None && waited >= WaitShows;

    /// <summary>The button is lit: there is an item, and nothing is awaited.</summary>
    public bool ButtonOn => Phase != BoardPhase.Empty && !Held && (Phase == BoardPhase.Chosen || !FilmRuns);

    /// <summary>The button says what it does next.</summary>
    public string ButtonLabel => Label?.Invoke(Phase == BoardPhase.Done) ?? "";
    public Func<bool, string> Label;

    /// <summary>The list takes a click: not while a payment is out, and the transfer's result is left by its button.</summary>
    public bool CanChoose => Wait() != BoardWait.Pay && !(Kind == BoardKind.Transfer && Phase == BoardPhase.Done);

    /// <summary>An item of the list is clicked. Its mark shows at once, before the answer.</summary>
    public void ChooseItem(long uid)
    {
        if (uid == 0 || !CanChoose) return;
        if (Marked == uid && !(Phase == BoardPhase.Done && last == BoardWait.None)) return;     // beside its result it can be put in again
        Marked = uid;
        Mark(BoardDirty.Items);
        Choose?.Invoke(uid);
        Poll(0);
        if (last == BoardWait.None) Unask();
    }

    /// <summary>Nothing was asked, or nobody answers: the mark goes back to the item on the board.</summary>
    void Unask()
    {
        long own = Phase switch { BoardPhase.Chosen => Uid, BoardPhase.Done => Kept, _ => 0 };
        if (Marked == own) return;
        Marked = own;
        Mark(BoardDirty.Items);
    }

    /// <summary>The large button. It pays only for what stands on the board, after that has come to rest, and a second press right
    /// after another does nothing.</summary>
    public void Press()
    {
        bool twice = pressed > 0;
        pressed = DoublePress;
        Wake();                                              // the count runs even when nothing is drawn anew
        if (twice || !ButtonOn || frame < rest || Wait() != BoardWait.None) return;
        (Phase == BoardPhase.Done ? Again : Pay)?.Invoke(Uid);
        Poll(0);
    }

    // ---- time

    bool FilmRuns => film >= 0 && film < FilmTicks;

    /// <summary>Something moves, or an answer is out.</summary>
    protected bool Runs => frame < rest || FilmRuns || pressed > 0 || last != BoardWait.None || Wait() != BoardWait.None;

    protected void Step(double dt)
    {
        pressed = Math.Max(0, pressed - dt);
        double ticks = Math.Min(dt, LongestStep) * Rate;
        if (frame < rest) { frame = Math.Min(rest, frame + ticks); Mark(BoardDirty.Motion); }
        if (FilmRuns)
        {
            film += ticks;
            Mark(FilmRuns ? BoardDirty.Motion : BoardDirty.Motion | BoardDirty.Button);
        }
        Poll(dt);
    }

    /// <summary>Follows the controller's wait, which can also end without any message.</summary>
    void Poll(double dt)
    {
        var now = Wait();
        bool held = Held;
        if (now != last)
        {
            (last, waited) = (now, 0);
            if (now == BoardWait.None) Unask();
        }
        else if (now != BoardWait.None) waited += dt;
        if (held != Held) Mark(BoardDirty.Button);
    }
}
