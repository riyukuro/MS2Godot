using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>What of the drawn lapenshard window looks different.</summary>
[Flags]
public enum LapenDirty
{
    None = 0,
    /// <summary>The fusion page's or the film's frame.</summary>
    Motion = 1,
    /// <summary>What the fusion page says, or the page itself.</summary>
    Info = 2,
    Button = 4,
    /// <summary>The slots of the lists and their marks.</summary>
    Lists = 8,
    Bars = 16,
    /// <summary>The light on the slot under the mouse.</summary>
    Light = 32,
    /// <summary>The tabs and the close button.</summary>
    Tabs = 64,
    /// <summary>The worn lapenshards, and which of their slots are lit.</summary>
    Worn = 128,
    All = 255,
}

/// <summary>
/// The rules of the lapenshard window's two pages, the same for every layout: what stands there, what a click may do and when, and the
/// frames of the fusion page. The frames are the original page's: the empty page rests at its first, a lapenshard put in brings it to 24,
/// a result to 58 with a film of its own on top.
/// </summary>
public abstract class LapenshardWindowState : ILapenshardWindow
{
    public const int Equip = 0, Fusion = 1, Pages = 2, MostLists = 2, MostLines = 5, WornSlots = LapenshardEquipTabPage.Slots;
    /// <summary>The names of the pages in the texts.</summary>
    public static readonly string[] TabKeys = { "s_lapenshard_tabname_equip", "s_lapenshard_tabname_upgrade" };
    /// <summary>The film: the work until here, then the success up to its last frame, or the failure up to its own.</summary>
    public const int WorkEnd = 71, SuccessLast = 161, FailFirst = 162, FailLast = 221;
    /// <summary>The clip of the success inside the film has fewer frames than its stretch and stops at its last.</summary>
    public const int SuccessClip = 77;
    const int PutIn = 9, PutInRest = 24, Ended = 25, EndedRest = 58;
    const double Rate = 60, LongestStep = 0.1, WaitShows = 0.25, DoublePress = 0.4;

    protected readonly ILapenshardController Owner;
    readonly LapenList[] lists = new LapenList[MostLists];
    double frame, film = -1, waited, pressed, givenAgo = DoublePress;
    int rest;
    long given;
    BoardWait last;

    protected LapenshardWindowState(ILapenshardController owner) => Owner = owner;

    public Func<UiHost, AsObject> Opening;
    public virtual bool CoversStage => false;
    public virtual (double Width, double Height) CentredSize => default;
    public int Tab { get; private set; } = -1;
    public LapenBoard Board { get; private set; } = LapenBoard.Empty;
    /// <summary>The fusion page's frame.</summary>
    public int Frame => (int)frame;
    /// <summary>The film's frame, -1 without a result.</summary>
    public int Film => film < 0 ? -1 : film < WorkEnd || Board.Moment == LapenMoment.Success ? (int)film : (int)film - WorkEnd + FailFirst;
    double FilmEnd => Board.Moment == LapenMoment.Success ? SuccessLast : WorkEnd + FailLast - FailFirst;
    public bool IsResult => Board.Moment is LapenMoment.Success or LapenMoment.Fail;
    /// <summary>The film has come to what the fusion ended with.</summary>
    public bool Told => IsResult && film >= WorkEnd;
    /// <summary>What stands in the result's place: the lapenshard put in, until the film tells what came of it.</summary>
    public string ResultBinding => !IsResult ? null : Told ? Board.Binding : Board.Before;
    public string ResultName => !IsResult ? "" : Told ? Board.Name : Board.BeforeName;

    AsObject ILapenshardWindow.Open(UiHost host) => Opening(host);

    // ---- what a layout does about a change

    protected abstract void Mark(LapenDirty what);
    /// <summary>The window has to count time from now on.</summary>
    public abstract void Wake();
    /// <summary>One slot is filled again.</summary>
    protected abstract void SlotFilled(string binding);
    /// <summary>The lists are others, or hold other items.</summary>
    protected virtual void ListsRead(bool page) { }
    /// <summary>What lies under the mouse may have moved.</summary>
    protected virtual void Moved() { }
    public virtual void Point(long uid) { }
    public virtual bool StepBack() => false;

    // ---- what the controller tells

    public void ShowPage(int tab)
    {
        bool other = tab != Tab;
        var before = Board;
        (Tab, Board) = (tab, Owner.Board);
        // a page that is turned to stands as it was left
        if (other || before.Moment != Board.Moment) ToRest();
        ReadLists(other);
        Mark(LapenDirty.All);
        Moved();
    }

    void ToRest()
    {
        frame = rest = Board.Moment switch { LapenMoment.Start => 0, LapenMoment.Chosen => PutInRest, _ => EndedRest };
        film = IsResult ? FilmEnd : -1;
    }

    public void Show(LapenBoard board, bool withFilm)
    {
        if (Owner.CurrentTab != Tab) { ShowPage(Owner.CurrentTab); return; }
        var before = Board;
        Board = board;
        var what = LapenDirty.Info | LapenDirty.Button | LapenDirty.Lists | LapenDirty.Bars;
        if (withFilm || before.Moment != board.Moment)
        {
            ToRest();
            if (withFilm && board.Moment != LapenMoment.Start)
            {
                frame = IsResult ? Ended : PutIn;
                if (IsResult) film = 0;
            }
            what |= LapenDirty.Motion;
        }
        ReadLists(false);
        Mark(what);
        Moved();
    }

    public void ListsChanged()
    {
        if (Owner.CurrentTab != Tab) { ShowPage(Owner.CurrentTab); return; }
        ReadLists(false);
        Mark(LapenDirty.Lists | LapenDirty.Bars | LapenDirty.Button | LapenDirty.Worn);
        Moved();
    }

    void ReadLists(bool page)
    {
        for (int i = 0; i < MostLists; i++) lists[i] = i < Owner.ListCount ? Owner.List(i) : default;
        ListsRead(page);
    }

    public void LightsChanged() => Mark(LapenDirty.Worn);
    public void SlotChanged(string binding) { if (binding != null) SlotFilled(binding); }

    // ---- the lists

    public int ListCount => Owner.ListCount;
    public LapenList List(int list) => lists[list];
    public static string BindingOf(LapenList l, int index) => index >= 0 && index < l.Count ? $"{l.Bag}.{index}" : null;

    /// <summary>The second list has something to give once a lapenshard is put in.</summary>
    public bool ListShown(int list) => list < ListCount && (list == 0 || Board.Moment == LapenMoment.Chosen);

    /// <summary>How an item of a list is marked: the one put in, and those that go into it.</summary>
    public bool Marked(int list, int index)
    {
        var l = lists[list];
        if (index == l.Selected) return true;
        if (l.Picked is { } picked) for (int i = 0; i < picked.Count; i++) if (picked[i] == index) return true;
        return false;
    }

    // ---- what is worn

    public static string WornBinding(int index) => LapenshardEquipTabPage.SlotName(index);
    public bool IsWorn(int index) => Tab == Equip && Owner.WornItemId(index + 1) != 0;
    public static int KindOfSlot(int index) => LapenshardEquipTabPage.KindOfSlot(index + 1);
    /// <summary>The kind of the lapenshard that looks for a slot: the one dragged, or on the phone the one picked.</summary>
    public virtual int LitKind => Owner.SelectedKind;
    public bool IsLit(int index) => Tab == Equip && KindOfSlot(index) == LitKind;

    // ---- the fusion page

    public int Lines => Tab == Fusion && Board.Moment == LapenMoment.Chosen ? Math.Min(Board.Lines.Count, MostLines) : 0;
    public string LineBinding(int index) => index < Lines ? Board.Lines[index].Binding : null;
    public bool NextShown => Board.Moment == LapenMoment.Chosen && Board.NextBinding.Length > 0;

    public const string TitleKey = "$s_lapenshardsystemdialog_title", EquipHelp = "$s_lapenshardsystemdialog_equip_page_desc", StartHelp = "$s_lapenshardsystemdialog_upgrade_page_select",
        GivenTitle = "$s_lapenshardsystemdialog_upgrade_page_ingredient_title", FeeTitle = "$s_lapenshardsystemdialog_upgrade_cost", FuseKey = "$s_lapenshardsystemdialog_upgrade_btn_text",
        AgainKey = "$s_lapenshardsystemdialog_upgrade_btn_retry", SuccessKey = "$s_lapenshardsystemdialog_upgrade_btn_success", LimitKey = "$s_lapenshardsystemdialog_upgrade_btn_success_limit",
        FailKey = "$s_lapenshardsystemdialog_upgrade_btn_fail";

    public string ButtonLabel => IsResult ? AgainKey : FuseKey;
    public bool ButtonShown => Tab == Fusion && Board.Moment != LapenMoment.Start;
    /// <summary>What is missing is said by the press, as in the original.</summary>
    public bool ButtonOn => ButtonShown && !Held && (!IsResult || Told);

    // ---- what a click does

    /// <summary>The answer is late enough to show.</summary>
    bool Held => last == BoardWait.Pay || last != BoardWait.None && waited >= WaitShows;
    /// <summary>The lists and the slots take a click.</summary>
    public bool CanChoose => Owner.Waits == BoardWait.None && !(IsResult && !Told);
    /// <summary>The same for how they look: a short wait does not show.</summary>
    public bool LooksFree => !Held;

    public void ChooseTab(int tab) { if (tab != Tab) Owner.ChooseTab(tab); }

    /// <summary>An item of the fusion page's lists.</summary>
    public void ChooseItem(int list, long key)
    {
        if (Tab != Fusion || key == 0 || !CanChoose) return;
        // the second click of a double click does not take back what the first one gave
        bool twice = list == 1 && key == given && givenAgo < DoublePress;
        (given, givenAgo) = (list == 1 ? key : 0, 0);
        Wake();
        if (!twice) Owner.ChooseItem(list, key);
    }

    /// <summary>One press counts; a second one right after it does nothing.</summary>
    bool Once()
    {
        bool twice = pressed > 0;
        pressed = DoublePress;
        Wake();                                              // the count runs even when nothing is drawn anew
        return !twice && CanChoose;
    }

    /// <summary>The large button: it pays only for what stands on the page, once the page stands still.</summary>
    public void Press()
    {
        if (!Once() || !ButtonOn || frame < rest) return;
        Owner.PressButton(Board);
        Poll(0);
    }

    public void PutOn(long uid) { if (Tab == Equip && uid != 0 && Once()) { Owner.PutOn(uid); Poll(0); } }
    /// <summary>On one of the six slots, counted from 0.</summary>
    public void PutInto(long uid, int index) { if (Tab == Equip && uid != 0 && Once()) { Owner.PutInto(uid, index + 1); Poll(0); } }
    public void TakeOff(int index) { if (IsWorn(index) && Once()) { Owner.TakeOff(index + 1); Poll(0); } }
    public void UseWorn(int index) { if (IsWorn(index) && Once()) Owner.UseWorn(index + 1); }

    // ---- time

    bool FilmRuns => film >= 0 && film < FilmEnd;

    /// <summary>Something moves, or an answer is out.</summary>
    protected bool Runs => frame < rest || FilmRuns || pressed > 0 || givenAgo < DoublePress || last != BoardWait.None || Owner.Waits != BoardWait.None;

    protected void Step(double dt)
    {
        pressed = Math.Max(0, pressed - dt);
        givenAgo = Math.Min(DoublePress, givenAgo + dt);
        double ticks = Math.Min(dt, LongestStep) * Rate;
        if (frame < rest)
        {
            frame = Math.Min(rest, frame + ticks);
            Mark(LapenDirty.Motion);
            if (frame >= rest) Moved();
        }
        if (FilmRuns)
        {
            bool told = Told;
            film = Math.Min(FilmEnd, film + ticks);
            Mark(LapenDirty.Motion);
            if (Told && !told)
            {
                Mark(LapenDirty.Info | LapenDirty.Button);
                Moved();
                Owner.FilmDone();                            // the lists are the bag's again
            }
        }
        Poll(dt);
    }

    /// <summary>Follows the controller's wait, which can also end without any message.</summary>
    void Poll(double dt)
    {
        var now = Owner.Waits;
        bool held = Held;
        if (now != last) (last, waited) = (now, 0);
        else if (now != BoardWait.None) waited += dt;
        if (held != Held) Mark(LapenDirty.Button | LapenDirty.Worn);
    }
}
