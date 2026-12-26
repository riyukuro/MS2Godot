using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>What of the drawn merge window looks different.</summary>
[Flags]
public enum MergeDirty
{
    None = 0,
    /// <summary>The film's frame.</summary>
    Motion = 1,
    /// <summary>The two lists and what is picked in them.</summary>
    Items = 2,
    Crystals = 4,
    ItemBar = 8,
    CrystalBar = 16,
    /// <summary>What lies in the moulds.</summary>
    Moulds = 32,
    /// <summary>The values that can come of it.</summary>
    Preview = 64,
    PreviewBar = 128,
    Button = 256,
    /// <summary>What came of it, and which of two values is chosen.</summary>
    Outcome = 512,
    /// <summary>The line that says what to do.</summary>
    Notice = 1024,
    /// <summary>The light on the slot under the mouse.</summary>
    Light = 2048,
    /// <summary>The marks with an explanation.</summary>
    Head = 4096,
    All = 8191,
}

/// <summary>Where the window is: its lists are out, the merge's film runs, what came of it is out.</summary>
public enum MergePhase { Lists, Film, Outcome }

/// <summary>
/// The rules of the item merge window, the same for every layout: what lies in the moulds, what the button does and when, and the film. The
/// film's frames are the original's: the mould is closed and drawn up, the fire burns, the new mould comes down and opens. It begins
/// when the server's answer is in; until then the window stands still.
/// </summary>
public abstract class MergeWindowState : IMergeWindow
{
    /// <summary>One of the movie's clips between two of its frames; -1 while it is not shown.</summary>
    struct Clip
    {
        double at;
        int stop;
        public readonly int Frame => (int)at;
        public readonly bool Runs => at >= 0 && at < stop;
        public void Play(int from, int to) => (at, stop) = (from, to);
        public void Hide() => (at, stop) = (-1, -1);
        /// <summary>Whether its frame changed.</summary>
        public bool Step(double ticks)
        {
            if (!Runs) return false;
            int was = Frame;
            at = Math.Min(stop, at + ticks);
            return Frame != was;
        }
    }

    public const int Columns = 4, ShownRows = 3, MostNeeds = 3;
    public const double Rate = 60, LongestStep = 0.1;
    /// <summary>A second press this soon belongs to the first one, whatever the button says by then.</summary>
    public const double DoublePress = 0.4;

    // the frames of the movie's clips: the item's mould on its chain, the moulds, a panel that comes and goes
    const int SlotRest = 24, SlotDown = 25, SlotReady = 39, SlotUp = 40, SlotLast = 119;
    const int MouldRest = 15, MouldGlow = 16, MouldReady = 30, MouldShut = 31, MouldLast = 43;
    const int PanelIn = 14, PanelOut = 15, PanelLast = 29;
    const int FireFirst = 10, FireLast = 73, NewFirst = 10, NewOpens = 125, NewGrows = 145, NewLast = 185, NewGone = 201, EffectLast = 59, OutcomeLast = 47;
    /// <summary>The film in ticks: when the fire begins, when the new mould comes, when it opens, and its end.</summary>
    public const int FireAt = SlotLast - SlotUp + 1, NewAt = FireAt + FireLast - FireFirst + 1, OpensAt = NewAt + NewOpens - NewFirst, FilmEnd = NewAt + NewLast - NewFirst;

    public Func<UiHost, AsObject> Opening = static _ => null;
    /// <summary>The button over the lists; it may ask first.</summary>
    public Action Merge;
    /// <summary>Which of the two values stays: true for the new one.</summary>
    public Action<bool> Decide;
    /// <summary>The button beside the result.</summary>
    public Action Leave;
    /// <summary>What came of it can be seen.</summary>
    public Action Shown;
    public Action<long> ItemPicked, CrystalPicked;
    /// <summary>A question is on the screen.</summary>
    public Func<bool> Asked = static () => false;

    Clip slot, mould, needs, needMould, preview, outcome, leaving;
    double film, pressed;

    protected MergeWindowState()
    {
        slot.Play(0, SlotRest);
        mould.Play(0, MouldRest);
        needs.Hide();
        needMould.Hide();
        preview.Hide();
        outcome.Hide();
        leaving.Hide();
    }

    public MergePhase Phase { get; private set; }
    public MergeBoard Board { get; private set; } = MergeBoard.Empty;
    public MergeOutcome Outcome { get; private set; }

    /// <summary>What lies in the item's mould: as in the original the last item stays until the server has said what the next one takes.</summary>
    public long ShownItem { get; private set; }
    public string ShownIcon { get; private set; } = "";
    /// <summary>What lies in the moulds under it; none while they wait for a crystal.</summary>
    public IReadOnlyList<MergeNeed> ShownNeeds { get; private set; } = [];
    public string ShownTitle { get; private set; } = "";
    public string ShownOptions { get; private set; } = "";
    long shownCrystal;

    // ---- the frames, 0 based, -1 for a clip that is not shown

    int Ticks => (int)film;
    bool Lists => Phase == MergePhase.Lists;
    public int SlotFrame => Lists ? slot.Frame : Ticks < FireAt ? SlotUp + Ticks : -1;
    public int MouldFrame => Lists ? mould.Frame : Math.Min(MouldLast, MouldShut + Ticks);
    public int NeedsFrame => Lists ? needs.Frame : Closing(needs);
    public int NeedMouldFrame => needMould.Frame;
    public int PreviewFrame => Lists ? preview.Frame : Closing(preview);
    int Closing(Clip panel) => panel.Frame is >= 0 and < PanelOut && Ticks <= PanelLast - PanelOut ? PanelOut + Ticks : -1;
    /// <summary>The fire around the moulds, 0 at rest.</summary>
    public int FireFrame => !Lists && Ticks >= FireAt && Ticks < NewAt ? FireFirst + Ticks - FireAt : 0;
    public int NewFrame => Lists ? leaving.Frame : Ticks < NewAt ? -1 : Math.Min(NewLast, NewFirst + Ticks - NewAt);
    /// <summary>The light around the new item, which goes on by itself.</summary>
    public int EffectFrame => Phase == MergePhase.Outcome ? Math.Min(EffectLast, Ticks - OpensAt) : -1;
    /// <summary>The new item's picture has grown to its full size.</summary>
    public bool Grown => Phase == MergePhase.Outcome ? Ticks >= OpensAt + NewGrows - NewOpens : Lists;
    public int OutcomeFrame => outcome.Frame;

    // ---- what a layout does about a change

    protected abstract void Mark(MergeDirty what);
    /// <summary>The window has to count time from now on.</summary>
    public abstract void Wake();
    /// <summary>The lists or the values have another length.</summary>
    protected virtual void Listed() { }
    protected virtual void PreviewChanged() { }
    /// <summary>What lies under the mouse may have moved, or is another item.</summary>
    protected virtual void Moved() { }

    AsObject IMergeWindow.Open(UiHost host) => Opening(host);
    public abstract (double Width, double Height) Size { get; }

    // ---- what the controller tells

    public void Show(MergeBoard board)
    {
        bool waited = Board.Waiting;
        Board = board ?? MergeBoard.Empty;
        if (waited && !Board.Waiting) pressed = 0;                            // a refused merge can be tried again at once
        if (Lists) FillMoulds();
        Mark(MergeDirty.Items | MergeDirty.Crystals | MergeDirty.ItemBar | MergeDirty.CrystalBar | MergeDirty.Moulds | MergeDirty.Button | MergeDirty.Notice);
        Listed();
        Wake();
        Moved();
    }

    void FillMoulds()
    {
        if (Board.Item == 0)
        {
            if (ShownItem != 0) { slot.Play(0, SlotRest); mould.Play(0, MouldRest); }
            Empty();
            return;
        }
        if (!Board.Known) return;
        if (Board.Item != ShownItem)
        {
            (ShownItem, ShownNeeds, shownCrystal) = (Board.Item, [], 0);
            slot.Play(SlotDown, SlotReady);
            mould.Play(MouldGlow, MouldReady);
            needs.Play(0, PanelIn);
            needMould.Play(0, MouldRest);
            HidePreview();
        }
        ShownIcon = Board.ItemIcon;
        if (Board.Priced)
        {
            bool other = shownCrystal != Board.Crystal;
            (ShownNeeds, shownCrystal) = (Board.Needs, Board.Crystal);
            if (other)
            {
                needMould.Play(MouldGlow, MouldReady);
                preview.Play(0, PanelIn);
            }
            if (!other && ShownTitle == Board.Title && ShownOptions == Board.Options) return;
            (ShownTitle, ShownOptions) = (Board.Title, Board.Options);
            Mark(MergeDirty.Preview | MergeDirty.PreviewBar);
            PreviewChanged();
        }
        else if (Board.Crystal == 0 && shownCrystal != 0)
        {
            (ShownNeeds, shownCrystal) = ([], 0);
            needMould.Play(0, MouldRest);
            HidePreview();
        }
    }

    void HidePreview() { if (preview.Frame is >= 0 and < PanelOut) preview.Play(PanelOut, PanelLast); }

    void Empty()
    {
        (ShownItem, ShownIcon, ShownNeeds, shownCrystal) = (0, "", [], 0);
        needs.Hide();
        needMould.Hide();
        preview.Hide();
        Mark(MergeDirty.Motion);
    }

    /// <summary>The new value is chosen of the two; the old one is at first.</summary>
    public bool KeepNew { get; private set; }

    /// <summary>Which of the two values is chosen; nothing is sent yet.</summary>
    public void PickValue(bool keepNew)
    {
        if (!CanDecide || KeepNew == keepNew) return;
        KeepNew = keepNew;
        Mark(MergeDirty.Outcome);
    }

    /// <summary>One of the two values can be chosen now.</summary>
    public bool CanDecide => Phase == MergePhase.Outcome && Outcome.Choice && !Board.Waiting;

    public void Play(MergeOutcome what, MergePlay how)
    {
        // a refused choice is out once more: what was chosen stays
        if (!(how == MergePlay.End && Phase == MergePhase.Outcome && what.Choice)) KeepNew = false;
        Outcome = what;
        pressed = 0;
        leaving.Hide();
        if (how == MergePlay.Film)
        {
            (Phase, film) = (MergePhase.Film, 0);
            outcome.Hide();
        }
        else
        {
            (Phase, film) = (MergePhase.Outcome, FilmEnd);
            outcome.Play(how == MergePlay.Result ? 0 : OutcomeLast, OutcomeLast);
        }
        Mark(MergeDirty.All);
        Wake();
        Moved();
        if (how == MergePlay.End) Shown?.Invoke();
    }

    public void Reset()
    {
        if (Lists && ShownItem == 0) return;
        if (Phase == MergePhase.Outcome) leaving.Play(NewLast + 1, NewGone);
        else outcome.Hide();
        Phase = MergePhase.Lists;
        Board = Board with { Item = 0, Crystal = 0, Known = false, Priced = false, Needs = [] };
        slot.Play(0, SlotRest);
        mould.Play(0, MouldRest);
        Empty();
        Mark(MergeDirty.All);
        Wake();
        Moved();
    }

    public bool Merging => !Lists;

    // ---- the button

    public const string ApplyText = "$s_item_merge_select_option", AgainText = "$s_item_merge_reset", MergeText = "$s_item_merge_do",
        EmptyText = "$s_itemmergeoption_select_item", TitleText = "$s_item_merge_title", ItemsText = "$s_itemmergeoption_merge_bag",
        CrystalsText = "$s_itemmergeoption_material_bag", ItemsTip = "$s_itemmergeoption_merge_info", CrystalsTip = "$s_itemmergeoption_material_info", NeedsText = "$s_item_merge_ingredients";

    /// <summary>The movie has these two lines beside the values to choose from as Korean letters in every language. The remake scroll's
    /// window says the same two things, in a colour of its own.</summary>
    public const string ChooseText = "$s_itemremake_scroll_notice_top_select_option", UnchosenText = "$s_itemremake_scroll_notice_bottom_select_option";

    /// <summary>The price while the lists are out, else what the button does next.</summary>
    public string ButtonLabel => Lists ? Board.Price : Outcome.Choice ? ApplyText : AgainText;
    /// <summary>With an ingredient missing it is lit all the same and says so when it is pressed, as in the original.</summary>
    public bool ButtonOn => !Board.Waiting && (Lists ? Board.Priced : Phase == MergePhase.Outcome);

    /// <summary>The large button. A second press right after another does nothing, and neither does one beside an open question.</summary>
    public void Press()
    {
        bool twice = pressed > 0;
        pressed = DoublePress;
        Wake();                                              // the count runs even when nothing is drawn anew
        if (twice || !ButtonOn || Asked()) return;
        if (Lists) Merge?.Invoke();
        else if (Outcome.Choice) Decide?.Invoke(KeepNew);
        else Leave?.Invoke();
    }

    /// <summary>The line over the button's side: what to pick next, null while a merge is shown.</summary>
    public string Notice => !Lists ? null : Board.Item == 0 ? "$s_item_merge_select_mergeitem" : !Board.Priced ? "$s_item_merge_select_ingredient" : null;

    // ---- time

    /// <summary>Something moves.</summary>
    protected bool Runs => pressed > 0 || leaving.Runs || outcome.Runs || (Lists
        ? slot.Runs || mould.Runs || needs.Runs || needMould.Runs || preview.Runs
        : film < FilmEnd);

    protected void Step(double dt)
    {
        pressed = Math.Max(0, pressed - dt);
        double ticks = Math.Min(dt, LongestStep) * Rate;
        bool moved = false;
        if (Lists) moved = slot.Step(ticks) | mould.Step(ticks) | needs.Step(ticks) | preview.Step(ticks);
        moved |= needMould.Step(ticks) | outcome.Step(ticks);
        if (leaving.Step(ticks))
        {
            moved = true;
            if (!leaving.Runs) { leaving.Hide(); outcome.Hide(); }
        }
        if (!Lists && film < FilmEnd)
        {
            int was = Ticks;
            film = Math.Min(FilmEnd, film + ticks);
            moved |= Ticks != was;
            if (Phase == MergePhase.Film && Ticks >= OpensAt)
            {
                Phase = MergePhase.Outcome;
                outcome.Play(0, OutcomeLast);
                Mark(MergeDirty.Button | MergeDirty.Outcome);
                Moved();
                Shown?.Invoke();
            }
        }
        if (moved) Mark(MergeDirty.Motion);
    }
}
