using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>What of the drawn dismantle window looks different.</summary>
[Flags]
public enum BreakDirty
{
    None = 0,
    /// <summary>The film's frame.</summary>
    Motion = 1,
    /// <summary>The listed items or, in their place, the result.</summary>
    Items = 2,
    ItemBar = 4,
    /// <summary>What is expected.</summary>
    Preview = 8,
    PreviewBar = 16,
    /// <summary>The button that starts, and the one that lists many.</summary>
    Buttons = 32,
    /// <summary>The two choices and their open list.</summary>
    Choices = 64,
    Texts = 128,
    /// <summary>The light on the slot under the mouse.</summary>
    Light = 256,
    /// <summary>The lights over the result's rows.</summary>
    Sparks = 512,
    /// <summary>The close button and the mark with the explanation.</summary>
    Head = 1024,
    All = 2047,
}

/// <summary>Where the window is: items are listed, they are being taken apart, the result is out.</summary>
public enum BreakPhase { List, Running, Result }

/// <summary>
/// The rules of the dismantle and the donation window, the same for every layout: the listed items, the two choices, what the button does
/// and when, and the film. The film's frames are the original's: it plays up to the point where the start is sent and goes round there until
/// the answer is in; no time ends that.
/// </summary>
public abstract class BreakWindowState : IBreakWindow
{
    /// <summary>The frames of a film: where it begins, where the start is sent and the round begins and ends, the result's first and last.</summary>
    public readonly record struct Frames(int First, int Send, int RoundEnd, int Result, int Last);
    public static Frames FramesOf(BreakKind kind) => kind == BreakKind.Donation ? new(2, 76, 101, 104, 148) : new(2, 64, 79, 82, 113);

    /// <summary>The lights over the result's shown rows: when the first row's begin, how much later each next one's, and how long one plays.</summary>
    public const int SparksFrom = 15, SparksStep = 10, SparkTicks = 61;
    const int AllSparks = SparksFrom + (ShownRows - 1) * SparksStep + SparkTicks;
    public const int Columns = 5, ShownRows = 3;
    public const double Rate = 60, LongestStep = 0.1;
    /// <summary>A second press this soon belongs to the first one, whatever the button says by then.</summary>
    public const double DoublePress = 0.4;

    protected BreakWindowState(BreakKind kind) => (Kind, Film) = (kind, FramesOf(kind));

    public BreakKind Kind { get; }
    public Frames Film { get; }

    public Func<UiHost, AsObject> Opening = static _ => null;
    /// <summary>The button over the listed items; it may ask first, and then nothing runs yet.</summary>
    public Action Break;
    /// <summary>The film is where the start is sent.</summary>
    public Action SendStart;
    /// <summary>The button beside the result.</summary>
    public Action Leave;
    public Action<int> TypeChosen, RankChosen;
    public Action ListMany;
    /// <summary>A question is on the screen.</summary>
    public Func<bool> Asked = static () => false;
    /// <summary>What the button says; with a result out or not.</summary>
    public Func<bool, string> Label = static _ => "";

    double frame = 1, sparks = -1, elapsed, pressed, listed;
    bool sent;

    public BreakPhase Phase { get; private set; }
    /// <summary>The film's frame, 1 at rest.</summary>
    public int Frame => (int)frame;
    /// <summary>Ticks since the film began: a clip inside it goes on while the film goes round.</summary>
    public int Elapsed => (int)elapsed;
    /// <summary>The frame of the lights over a shown row of the result, -1 for none.</summary>
    public int SparksOf(int row)
    {
        int at = (int)Math.Floor(sparks) - SparksFrom - row * SparksStep;
        return SparksRun && row < Result.Count && at is >= 0 and < SparkTicks ? at : -1;
    }
    public bool Ready { get; private set; }
    public string Description { get; private set; } = "";
    public string Tip { get; private set; } = "";
    public IReadOnlyList<BreakChoice> Types { get; private set; } = [];
    public IReadOnlyList<BreakChoice> Ranks { get; private set; } = [];
    /// <summary>The rows of the two choices that are chosen.</summary>
    public int Type { get; private set; }
    public int Rank { get; private set; }
    public IReadOnlyList<BreakRow> Result { get; private set; } = [];
    public IReadOnlyList<BreakRow> Preview { get; private set; } = [];

    AsObject IBreakWindow.Open(UiHost host) => Opening(host);

    // ---- what a layout does about a change

    protected abstract void Mark(BreakDirty what);
    /// <summary>The window has to count time from now on.</summary>
    public abstract void Wake();
    /// <summary>One slot is filled again, or all of them (null).</summary>
    protected abstract void SlotFilled(string binding);
    public abstract int TopRow { get; }
    /// <summary>The first row of the result in view.</summary>
    public virtual int ResultTop => 0;
    /// <summary>The names of the list's slots.</summary>
    public IReadOnlyList<string> Slots { get; private set; } = [];
    public virtual void SetSlots(IReadOnlyList<string> slots) => Slots = slots;
    public abstract void ScrollTo(int row);
    public abstract (double Width, double Height) CentredSize { get; }
    protected virtual void ResultChanged() { }
    protected virtual void PreviewChanged() { }
    /// <summary>What lies under the mouse may have moved.</summary>
    protected virtual void Moved() { }

    // ---- what the controller tells

    /// <summary>A donation's result covers nothing: its film stands over the items for a moment only.</summary>
    public bool BagShown => Phase != BreakPhase.Result || Kind == BreakKind.Donation;

    public void SetTexts(string description, string tip)
    {
        (Description, Tip) = (description ?? "", tip ?? "");
        Mark(BreakDirty.Texts);
    }

    public void SetChoices(IReadOnlyList<BreakChoice> types, int type, IReadOnlyList<BreakChoice> ranks, int rank)
    {
        (Types, Ranks) = (types ?? [], ranks ?? []);
        (Type, Rank) = (RowOf(Types, type), RowOf(Ranks, rank));
        Mark(BreakDirty.Choices);
    }

    static int RowOf(IReadOnlyList<BreakChoice> of, int value)
    {
        for (int i = 0; i < of.Count; i++) if (of[i].Value == value) return i;
        return 0;
    }

    public void SetReady(bool any)
    {
        if (Ready == any) return;
        Ready = any;
        Mark(BreakDirty.Buttons);
    }

    public void SlotChanged(string binding) => SlotFilled(binding);

    public void StartBreak(bool sent)
    {
        this.sent = sent;
        Enter(BreakPhase.Running, sent ? Film.Send : Film.First);
    }

    public void EndBreak()
    {
        Enter(BreakPhase.Result, Film.Result);
        if (Kind == BreakKind.Dismantle) sparks = 0;
        ResultChanged();
    }

    public void ResetBreak()
    {
        bool result = Phase == BreakPhase.Result;
        Enter(BreakPhase.List, 1);
        if (result) ResultChanged();
    }

    void Enter(BreakPhase phase, int at)
    {
        (Phase, frame, sparks) = (phase, at, -1);
        if (phase == BreakPhase.Running) elapsed = at - Film.First;
        Mark(BreakDirty.Motion | BreakDirty.Items | BreakDirty.ItemBar | BreakDirty.Buttons | BreakDirty.Choices | BreakDirty.Sparks);
        Wake();
        Moved();
    }

    public void SetResult(IReadOnlyList<BreakRow> rows)
    {
        Result = rows ?? [];
        if (Phase != BreakPhase.Result) return;
        Mark(BreakDirty.Items | BreakDirty.ItemBar);
        ResultChanged();
        Moved();
    }

    public void SetPreview(IReadOnlyList<BreakRow> rows)
    {
        Preview = rows ?? [];
        Mark(BreakDirty.Preview | BreakDirty.PreviewBar);
        PreviewChanged();
        Moved();
    }

    // ---- what a click does

    /// <summary>The result's film has come to its end.</summary>
    public bool FilmDone => Phase == BreakPhase.Result && frame >= Film.Last;

    /// <summary>Nothing moves over the result any more.</summary>
    public bool FilmOver => FilmDone && !SparksRun;

    /// <summary>A donation's button is gone while its film runs.</summary>
    public bool ButtonShown => Kind == BreakKind.Dismantle || Phase != BreakPhase.Running;

    /// <summary>The button is lit. A donation is refused by a notice when nothing is listed, so its button always is.</summary>
    public bool ButtonOn => Phase switch
    {
        BreakPhase.List => Kind == BreakKind.Donation || Ready,
        BreakPhase.Result => Kind == BreakKind.Donation || FilmDone,
        _ => false,
    };

    public string ButtonLabel => Label(Phase == BreakPhase.Result);

    /// <summary>Items go in and out: not while a break runs, and not where the result stands in their place.</summary>
    public bool CanChange => Phase == BreakPhase.List || Phase == BreakPhase.Result && Kind == BreakKind.Donation;

    /// <summary>The large button. A second press right after another does nothing, and neither does one beside an open question.</summary>
    public void Press()
    {
        bool twice = pressed > 0;
        pressed = DoublePress;
        Wake();                                              // the count runs even when nothing is drawn anew
        if (twice || !ButtonOn || Asked()) return;
        (Phase == BreakPhase.Result ? Leave : Break)?.Invoke();
    }

    /// <summary>Lists everything of the chosen type up to the chosen rank.</summary>
    public void PressMany()
    {
        bool twice = listed > 0;
        listed = DoublePress;
        Wake();
        if (!twice && CanChange && Kind == BreakKind.Dismantle) ListMany?.Invoke();
    }

    public void PickType(int row)
    {
        if ((uint)row >= (uint)Types.Count || row == Type) return;
        Type = row;
        Mark(BreakDirty.Choices);
        TypeChosen?.Invoke(Types[row].Value);
    }

    public void PickRank(int row)
    {
        if ((uint)row >= (uint)Ranks.Count || row == Rank) return;
        Rank = row;
        Mark(BreakDirty.Choices);
        RankChosen?.Invoke(Ranks[row].Value);
    }

    // ---- time

    bool FilmRuns => Phase == BreakPhase.Running || Phase == BreakPhase.Result && frame < Film.Last;
    bool SparksRun => sparks >= 0 && sparks < AllSparks;

    /// <summary>Something moves.</summary>
    protected bool Runs => FilmRuns || SparksRun || pressed > 0 || listed > 0;

    protected void Step(double dt)
    {
        (pressed, listed) = (Math.Max(0, pressed - dt), Math.Max(0, listed - dt));
        double ticks = Math.Min(dt, LongestStep) * Rate;
        int was = Frame;
        if (Phase == BreakPhase.Result && frame < Film.Last)
        {
            frame = Math.Min(Film.Last, frame + ticks);
            if (FilmDone) Mark(BreakDirty.Buttons);
        }
        else if (Phase == BreakPhase.Running)
        {
            frame += ticks;
            elapsed += ticks;
            if (frame >= Film.Send && !sent)
            {
                (sent, frame) = (true, Film.Send);
                SendStart?.Invoke();                         // it may take the break back and ask instead
            }
            else if (frame >= Film.RoundEnd + 1) frame = Film.Send + (frame - Film.Send) % (Film.RoundEnd + 1 - Film.Send);
        }
        if (Frame != was) Mark(BreakDirty.Motion);
        if (!SparksRun) return;
        sparks += ticks;
        Mark(BreakDirty.Sparks);
    }
}
