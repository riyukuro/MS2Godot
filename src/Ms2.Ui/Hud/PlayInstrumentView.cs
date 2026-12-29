using Ms2.Ui.Items;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>A score that lies in the instrument window: its slot, and what stands beside it.</summary>
public sealed record InstrumentScore(ItemInfoSlot Slot, long Uid, string Title, string Writer, string Instrument, string Time);

/// <summary>What the instrument window shows: the keyboard with its octaves, or the scores and how the play goes. For the window with a mouse
/// and the page of the phone alike.</summary>
public sealed class PlayInstrumentView : WindowView
{
    public const int Keyboard = 0, ScorePage = 1, Keys = 24, Marks = 8, Slots = PlayInstrumentDialogController.ScoreSlots;
    public const int Solo = 0, Ensemble = 1;
    public const string TitleKey = "$s_playinstrument_main_title", EmptyKey = "$s_playinstrument_score_empty_score";
    static readonly string[] tabs = ["$s_playinstrument_main_play_direct_tab", "$s_playinstrument_main_play_score_tab"],
        kinds = ["$s_playinstrument_score_play_solo", "$s_playinstrument_score_play_ensemble"];
    public static string TabLabel(int tab) => tabs[tab];
    public static string KindLabel(int kind) => kinds[kind];

    /// <summary>The keys of the scale, from the left.</summary>
    static readonly bool[] black = [false, true, false, true, false, false, true, false, true, false, true, false];
    public static bool Black(int key) => black[(key - 1) % 12];
    /// <summary>How many white keys are left of a key.</summary>
    public static int WhitesBefore(int key)
    {
        int n = 0;
        for (int k = 1; k < key; k++) if (!Black(k)) n++;
        return n;
    }
    public const int Whites = 14;

    /// <summary>What of the window has to be drawn again: only its keys, or all of it.</summary>
    public Action<bool> Moved = static _ => { };
    void Say() => Moved(false);

    // ---- the keys

    public readonly string[] KeyNames = new string[Keys], MarkNames = new string[Marks];
    public string LowerName = "", UpperName = "";
    public readonly HeldKeys Held = new();
    readonly bool[] typed = new bool[Keys];
    public int Octave { get; private set; }
    /// <summary>The keyboard spans two octaves: the marks of both are lit.</summary>
    public bool Lit(int mark) => mark == Octave || mark == Octave + 1;
    public bool Down(int key) => typed[key - 1] || Held.Holds(key);

    public PlayInstrumentView()
    {
        Held.Down = key => { Tell("onKeyPress", key); Moved(true); };
        Held.Up = key => { Tell("onKeyUp", key); Moved(true); };
    }

    public void SetOctave(int octave) { if (octave != Octave) { Octave = octave; Moved(true); } }
    /// <summary>A key of the computer's keyboard plays it.</summary>
    public void Typed(int key, bool down) { if (typed[key - 1] != down) { typed[key - 1] = down; Moved(true); } }
    public void StepOctave(int by) => Tell("onOctave", by);

    // ---- the window

    public int Tab { get; private set; }
    public bool Folded { get; private set; }
    public string Instrument { get; private set; } = "";
    /// <summary>What the folded window says: what plays, and for how long.</summary>
    public string FoldText { get; private set; } = "";

    public void SetTab(int tab) { Held.LetGo(); Tab = tab; Say(); }
    public void SetInstrument(string name) { Instrument = name?.TrimEnd() ?? ""; Say(); }
    public void SetFoldText(string text) { if (text == FoldText) return; FoldText = text; Say(); }

    public void PickTab(int tab) { if (tab != Tab && !Locked) Tell("onSelectTab", tab); }
    public void Fold(bool folded)
    {
        if (folded == Folded) return;
        if (folded) Held.LetGo();
        Folded = folded;
        FoldChanged();
        Say();
    }
    /// <summary>The window has another size now.</summary>
    public Action FoldChanged = static () => { };

    // ---- the scores

    public int Kind { get; private set; }
    public int Mode { get; private set; }
    /// <summary>Asked to play, or playing: only the stop button takes a press.</summary>
    public bool Locked => Mode is 2 or 3;
    public string PlayLabel { get; private set; } = "";
    public string StopLabel { get; private set; } = "";
    public string TimeText { get; private set; } = "";
    public string MasteryText { get; private set; } = "";
    public string Grade { get; private set; } = "";
    public double Mastery { get; private set; }
    public int Count { get; private set; } = 1;
    /// <summary>The slot whose score plays, -1 for none.</summary>
    public int Playing { get; private set; } = -1;
    readonly InstrumentScore[] scores = new InstrumentScore[Slots];
    public InstrumentScore Score(int slot) => scores[slot];

    public void SetMastery(string text, double share, string grade) { (MasteryText, Mastery, Grade) = (text, Math.Clamp(share, 0, 1), grade); Say(); }
    public void SetScore(int slot, InstrumentScore score) { if (score == null && scores[slot] == null) return; scores[slot] = score; Say(); }
    public void SetCount(int count) { if (count == Count) return; Count = count; Say(); }
    public void SetTime(string text) { if (text == TimeText) return; TimeText = text; Say(); }
    public void SetPlaying(int slot) { Playing = slot; Say(); }
    /// <param name="label">What the button says that shows in this mode, null: as before.</param>
    public void SetMode(int mode, int kind, string label)
    {
        (Mode, Kind) = (mode, kind);
        if (label != null) { if (Locked) StopLabel = label; else PlayLabel = label; }
        Say();
    }

    public void PickKind(int kind) { if (kind != Kind && !Locked) Tell("onNoteRadioSelectChange", kind); }
    public void Play() { if (Mode == 1) Tell("onPlayNote"); }
    public void Stop() { if (Locked) Tell("onStopNote"); }
    public void TakeOut(int slot) { if (!Locked && scores[slot] != null) Tell("onClearSlot", slot + 1); }
    /// <summary>An item from the bag, by its slot's binding.</summary>
    public void PutIn(int slot, string binding) { if (!Locked && slot < Count) Tell("onItemDragEnd", slot + 1, binding); }
    /// <summary>The slot an item goes to that was dropped beside all of them.</summary>
    public int Free { get { for (int i = 0; i < Count; i++) if (scores[i] == null) return i; return 0; } }

    // ---- the page of a phone, which has the scores of the bag in it

    /// <summary>The page shows the bag's scores itself; no bag has to open beside it.</summary>
    public bool HasBag;
    public IReadOnlyList<InstrumentScore> Bag { get; private set; } = [];
    public void SetBag(IReadOnlyList<InstrumentScore> bag) { Bag = bag; Say(); }
    public Action<long> Choose = static _ => { };
}
