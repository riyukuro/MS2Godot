using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>What of the drawn socket window looks different.</summary>
[Flags]
public enum SocketDirty
{
    None = 0,
    /// <summary>The page's or the film's frame.</summary>
    Motion = 1,
    /// <summary>What the board says.</summary>
    Info = 2,
    Button = 4,
    /// <summary>The slots of the lists and their marks.</summary>
    Lists = 8,
    Bars = 16,
    /// <summary>The light on the slot under the mouse.</summary>
    Light = 32,
    /// <summary>The tabs, the close button and the info buttons.</summary>
    Tabs = 64,
    All = 127,
}

/// <summary>
/// The rules of the socket window's five pages, the same for every layout: which page and board stand there, what a click may do and
/// when, and the page's frames. The frames are the original pages': an empty page comes to rest at 9, an item brings it on, a
/// success and a failure each have their own stretch.
/// </summary>
public abstract partial class SocketWindowState : ISocketWindow
{
    public const int Upgrade = 0, Equip = 1, Unlock = 2, Transfer = 3, Swap = 4, Pages = 5, MostLists = 2, MostHoles = 4, MostLines = 4;
    /// <summary>The names of the pages in the texts.</summary>
    public static readonly string[] PageNames = { "gemstone_upgrade", "gemstone_puton_off", "socket_unlock", "socket_transfer", "gemstone_swap" };
    /// <summary>How long the light of a success runs.</summary>
    public const int FilmTicks = 90;
    const int StartRest = 9, ContentLength = 10;
    const double Rate = 60, LongestStep = 0.1, WaitShows = 0.25, DoublePress = 0.4;

    protected readonly ISocketController Owner;
    readonly SocketList[] lists = new SocketList[MostLists];
    double frame, film = -1, waited, pressed, chosenAgo = DoublePress;
    int from, rest;
    BoardWait last;
    long chosen;

    protected SocketWindowState(ISocketController owner) => Owner = owner;

    public Func<UiHost, AsObject> Opening;
    public virtual bool CoversStage => false;
    public virtual (double Width, double Height) CentredSize => default;
    public IReadOnlyList<int> Tabs { get; private set; } = Array.Empty<int>();
    /// <summary>The page shown, by its number in the original (not its place among the tabs).</summary>
    public int Tab { get; private set; } = -1;
    public SocketBoard Board { get; private set; } = SocketBoard.Empty;
    /// <summary>The page's frame.</summary>
    public int Frame => (int)frame;
    /// <summary>Ticks since a success came, -1 without one.</summary>
    public int Film => (int)Math.Floor(film);
    /// <summary>The frame of what stands under the item: it starts with the page's own movement. The original keeps the three things it
    /// can say there (materials, nothing to use up or the last tier, all sockets open) one after another in one clip.</summary>
    public int Content => ContentStart + Math.Min(Math.Max(Frame - from, 0), ContentLength - 1);
    int ContentStart => Board.Notice.Length > 0 ? Tab == Unlock ? 2 * ContentLength : ContentLength
        : Tab == Unlock && Board.EquipNeed == 0 ? ContentLength : 0;
    public bool Rests => frame >= rest;
    public bool IsResult => Board.Moment is SocketMoment.Success or SocketMoment.Fail;

    AsObject ISocketWindow.Open(UiHost host) => Opening(host);

    // ---- what a layout does about a change

    protected abstract void Mark(SocketDirty what);
    /// <summary>The window has to count time from now on.</summary>
    public abstract void Wake();
    /// <summary>One slot is filled again.</summary>
    protected abstract void SlotFilled(string binding);
    /// <summary>The lists are others, or hold other items.</summary>
    protected virtual void ListsRead(bool page) { }
    /// <summary>What lies under the mouse may have moved.</summary>
    protected virtual void Moved() { }
    public virtual bool StepBack() => false;

    // ---- what the controller tells

    /// <summary>The frames a page goes through to a moment; <paramref name="change"/>: another item took the place of one.</summary>
    public static (int From, int End) FramesOf(int tab, SocketMoment moment, bool change) => moment switch
    {
        SocketMoment.Start => (0, StartRest),
        SocketMoment.Success => tab == Swap ? (20, 29) : (31, 49),
        SocketMoment.Fail => (50, 59),
        _ => tab switch
        {
            Swap => (10, 19),
            Equip => change ? (24, 39) : (10, 23),
            _ => change ? (21, 30) : (10, 20),
        },
    };

    public void Start(IReadOnlyList<int> tabs, int tab)
    {
        (Tabs, Tab) = (tabs, -1);
        ShowPage(tab);
    }

    public void ShowPage(int tab)
    {
        bool other = tab != Tab;
        var before = Board.Moment;
        (Tab, Board) = (tab, Owner.Board);
        if (other || before != Board.Moment)
        {
            (from, rest) = FramesOf(tab, Board.Moment, false);
            // an empty page comes in, one that was left with an item stands as it was
            frame = Board.Moment == SocketMoment.Start ? from : rest;
            film = -1;
        }
        if (other) chosen = 0;
        ReadLists(other);
        Mark(SocketDirty.All);
        Moved();
    }

    public void Show(SocketBoard board, bool withFilm)
    {
        if (Owner.CurrentTab != Tab) { ShowPage(Owner.CurrentTab); return; }
        var before = Board.Moment;
        Board = board;
        var what = SocketDirty.Info | SocketDirty.Button;
        if (withFilm || before != board.Moment)
        {
            bool stands = Tab == Swap && board.Moment == SocketMoment.Chosen && before == SocketMoment.Chosen;
            if (!stands)
            {
                (from, rest) = FramesOf(Tab, board.Moment, before == SocketMoment.Chosen);
                frame = withFilm ? from : rest;
                film = withFilm && board.Moment == SocketMoment.Success ? 0 : -1;
                what |= SocketDirty.Motion;
            }
        }
        ReadLists(false);
        Mark(what | SocketDirty.Lists | SocketDirty.Bars | SocketDirty.Tabs);
        Moved();
    }

    public void ListsChanged()
    {
        ReadLists(false);
        Mark(SocketDirty.Lists | SocketDirty.Bars | SocketDirty.Button);
        Moved();
    }

    void ReadLists(bool page)
    {
        for (int i = 0; i < MostLists; i++) lists[i] = i < Owner.ListCount ? Owner.List(i) : default;
        ListsRead(page);
    }

    public void SlotChanged(string binding) { if (binding != null) SlotFilled(binding); }

    // ---- the lists

    public int ListCount => Owner.ListCount;
    public SocketList List(int list) => lists[list];

    /// <summary>The second list stands there once an item is put in that takes something from it; before, after and for any other item its
    /// place holds the page's help.</summary>
    public bool ListShown(int list) => list < ListCount
        && (list == 0 || (Tab == Unlock ? EquipShown : Board.Moment == SocketMoment.Chosen) || Tab == Swap && Board.Moment == SocketMoment.Success);
    public bool HelpShown => ListCount > 1 && !ListShown(1);

    /// <summary>How an item of a list is marked. A click marks its item at once, before the answer.</summary>
    public bool Marked(int list, int index)
    {
        var l = lists[list];
        if (list == 0 && chosen != 0) return Owner.ItemAt(BindingOf(l, index))?.Uid == chosen;
        if (index == l.Selected) return true;
        if (l.Picked is { } picked) for (int i = 0; i < picked.Count; i++) if (picked[i] == index) return true;
        return false;
    }

    public static string BindingOf(SocketList l, int index) => index >= 0 && index < l.Count ? $"{l.Bag}.{index}" : null;

    // ---- what a click does

    /// <summary>The answer is late enough to show.</summary>
    bool Held => last == BoardWait.Pay || last != BoardWait.None && waited >= WaitShows;

    public string ButtonLabel => Owner.ButtonLabel;
    public bool ButtonShown => ButtonLabel.Length > 0 && Board.Moment != SocketMoment.Start;
    public bool ButtonOn => ButtonShown && Owner.ButtonOn && !Held && (!IsResult || Rests);
    /// <summary>The lists and the sockets take a click.</summary>
    public bool CanChoose => Owner.Waits == BoardWait.None;

    public void ChooseTab(int tab) { if (tab != Tab) Owner.ChooseTab(tab); }

    public void ChooseItem(int list, long uid)
    {
        if (uid == 0 || !CanChoose) return;
        // the second click of a double click on a gemstone does not ask again
        bool twice = list == 1 && Tab == Equip && uid == chosenGem && chosenAgo < DoublePress;
        (chosenGem, chosenAgo) = (list == 1 ? uid : 0, 0);
        Wake();
        if (twice) return;
        chosen = list == 0 ? uid : 0;
        Mark(SocketDirty.Lists);
        Owner.ChooseItem(list, uid);
        Poll(0);
        if (last == BoardWait.None) Unask();
    }
    long chosenGem;

    void Unask()
    {
        if (chosen == 0) return;
        chosen = 0;
        Mark(SocketDirty.Lists);
    }

    /// <summary>One press counts, and only while the page stands still and nothing is awaited.</summary>
    bool Once()
    {
        bool twice = pressed > 0;
        pressed = DoublePress;
        Wake();                                              // the count runs even when nothing is drawn anew
        return !twice && Rests && CanChoose;
    }

    /// <summary>The large button. It pays only for what stands on the board; a second press right after another does nothing.</summary>
    public void Press()
    {
        if (!Once() || !ButtonOn) return;
        Owner.PressButton(Board.Uid);
        Poll(0);
    }

    /// <summary>The small button on a filled socket.</summary>
    public void TakeOut(int socket)
    {
        if (!Once() || !CanTakeOut(socket)) return;
        Owner.TakeOut(Board.Uid, socket);
        Poll(0);
    }

    public bool CanTakeOut(int socket) => Tab == Equip && Board.Moment == SocketMoment.Chosen && socket >= 0 && socket < Board.Holes.Count
        && Board.Holes[socket] is { Locked: false } hole && HasGem(hole);
    /// <summary>The text beside a socket: the window's own words by their key, or a gemstone's name and values as they are.</summary>
    public static string TextOf(SocketHole hole, Func<string, string> words) => hole.Text.StartsWith('$') ? words(hole.Text) : hole.Text;

    /// <summary>A gemstone is in the socket.</summary>
    public bool HasGem(SocketHole hole) => !string.IsNullOrEmpty(hole.Binding) && Owner.ItemAt(hole.Binding) != null;

    // ---- time

    bool FilmRuns => film >= 0 && film < FilmTicks;

    /// <summary>Something moves, or an answer is out.</summary>
    protected bool Runs => !Rests || FilmRuns || pressed > 0 || chosenAgo < DoublePress || last != BoardWait.None || Owner.Waits != BoardWait.None;

    protected void Step(double dt)
    {
        pressed = Math.Max(0, pressed - dt);
        chosenAgo = Math.Min(DoublePress, chosenAgo + dt);
        double ticks = Math.Min(dt, LongestStep) * Rate;
        if (!Rests)
        {
            frame = Math.Min(rest, frame + ticks);
            Mark(Rests ? SocketDirty.Motion | SocketDirty.Button : SocketDirty.Motion);
            if (Rests) Moved();
        }
        if (FilmRuns) { film += ticks; Mark(SocketDirty.Motion); }
        Poll(dt);
    }

    /// <summary>Follows the controller's wait, which can also end without any message.</summary>
    void Poll(double dt)
    {
        var now = Owner.Waits;
        bool held = Held;
        if (now != last)
        {
            (last, waited) = (now, 0);
            if (now == BoardWait.None) Unask();
        }
        else if (now != BoardWait.None) waited += dt;
        if (held != Held) Mark(SocketDirty.Button);
    }
}
