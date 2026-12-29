using Ms2.Avm2;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The instrument window drawn by the engine, and what holds a note in either window.</summary>
public sealed partial class PlayInstrumentDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows the instrument.</summary>
    public PlayInstrumentView Native
    {
        get => native;
        set
        {
            native = value;
            if (value != null) value.Choose = Choose;
        }
    }
    PlayInstrumentView native;

    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);
    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } n) n.Layout(this, base.Layout, stageW, stageH); else base.Layout(stageW, stageH);
    }
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    bool HasScorePage => scorePage != null || Native != null;

    void SetNativeMode(int n)
    {
        Mode = n;
        string label = n switch
        {
            1 => Kind == 0 ? "s_play_instrument_ui_button_play_solo"
                : !Model.HasLocalPlayer ? null : IsPartyLeader() ? "s_play_instrument_ui_button_play_ensemble" : "s_play_instrument_ui_button_ready_ensemble",
            2 => Kind == 0 ? "s_play_instrument_ui_button_stop_solo" : "s_play_instrument_ui_button_stop_ready_ensemble",
            _ => Kind == 0 ? "s_play_instrument_ui_button_stop_solo" : "s_play_instrument_ui_button_stop_ensemble",
        };
        if (n != 3) Native.SetTime("");
        Native.SetMode(n, Kind, label == null ? null : Common(label));
        if (label != null) UpdateSlotCount();
    }

    InstrumentScore ShownScore(string name, Item it)
    {
        var (title, writer, instrument, time) = ScoreTexts(it);
        return new(new ItemInfoSlot(name, it, 0, 0x415, 0x20), it.Uid, title, writer, instrument, time);
    }

    void ShowPlaying(bool on)
    {
        Native?.SetPlaying(on ? Current : -1);
        Call(scorePage, "setPlaying", Current + 1, on);
    }

    void SetFoldText(string text)
    {
        if (Native != null) Native.SetFoldText(text);
        else if (fold != null) Host.Set(fold, "text", text);
    }

    /// <summary>What the manager says when a score begins and ends (checks without a server).</summary>
    public void ShowPlays(int start, int end) => OnScorePlayStart(start, end);
    public void ShowEnds() => OnScorePlayEnd();

    // ---- the window's other form

    bool loaded, reloading;

    /// <summary>The window took its other form while it was open: what plays goes on, and the page, the scores and the octave stay.</summary>
    void LoadedAgain()
    {
        ReleaseNotes();
        var kept = (Item[])Scores.Clone();
        UpdateMasteryBar();
        ShowInstrument();
        if (Native != null) Native.SetTab(TabIndex);
        else
        {
            reloading = true;       // the movie's own page change asks for the page's beginning
            try
            {
                Host.Set(tab, "selectedIndex", TabIndex);
                Call(Host.Entity, "onSelectTab", TabIndex);
            }
            finally { reloading = false; }
        }
        SetMode(Mode);
        shownElapsed = shownTotal = shownScore = -1;
        for (int i = 0; i < ScoreSlots; i++) if (kept[i] is { } it) ShowScore(i, it);
        if (Mode == 3 && EndTick != 0) { ShowPlaying(true); UpdatePlayTimer(Tick()); }
        if (Native is { HasBag: true }) FillBag();
    }

    /// <summary>A slot's score as it is: one that plays shows also when it has no use left.</summary>
    void ShowScore(int i, Item it)
    {
        Scores[i] = it;
        if (Native != null) Native.SetScore(i, ShownScore("score " + i, it));
        else if (ScoreInfo(it) is { } slot) Call(Host.Entity, "OnSetScore", i + 1, slot);
    }

    // ---- the notes that sound, by what holds them

    readonly int[] buttonNotes = new int[24];       // the note a key of the window began, -1 for none: the octave may change before it ends

    bool Sounds(int note) => Array.IndexOf(pressedNotes, note) >= 0 || Array.IndexOf(buttonNotes, note) >= 0;

    void Strike(int[] by, int key, int note)
    {
        int before = by[key];
        by[key] = note;
        if (before >= 0 && !Sounds(before)) Manager.NoteOff(before);
        Manager.NoteOn(note);
    }

    /// <summary>The note ends when nothing else holds it.</summary>
    void LetGo(int[] by, int key)
    {
        int note = by[key];
        by[key] = -1;
        if (note >= 0 && !Sounds(note)) Manager.NoteOff(note);
    }

    void ButtonDown(int key)
    {
        if (key is < 1 or > 24) return;
        Strike(buttonNotes, key - 1, NoteOf(key));
    }

    void ButtonUp(int key)
    {
        if (key is < 1 or > 24) return;
        LetGo(buttonNotes, key - 1);
    }

    void ReleaseKeyboard()
    {
        if (pressedCount == 0) return;
        for (int i = 0; i < pressedNotes.Length; i++)
        {
            if (pressedNotes[i] < 0) continue;
            LetGo(pressedNotes, i);
            Native?.Typed(i + 1, false);
            if (keyButtons[i] != null) Call(keyButtons[i], "onForceRelease");
        }
        pressedCount = 0;
        idleTick = Tick();
    }

    /// <summary>No key is held any more, whatever held it: the program lost the focus, the page changed or the window closes.</summary>
    public void ReleaseNotes()
    {
        if (Manager == null) return;
        Native?.Held.LetGo();
        for (int i = 0; i < buttonNotes.Length; i++) LetGo(buttonNotes, i);
        ReleaseKeyboard();
    }

    // ---- the scores of the bag in the phone's page

    /// <summary>The score items of the bag.</summary>
    public Func<IEnumerable<Item>> BagScores = static () => [];

    public void FillBag()
    {
        if (Native is not { HasBag: true } view || Model == null) return;
        var bag = new List<InstrumentScore>();
        foreach (var it in BagScores()) bag.Add(ShownScore("bag " + it.Uid.ToString(System.Globalization.CultureInfo.InvariantCulture), it));
        view.SetBag(bag);
    }

    /// <summary>A score of the bag goes to the next free slot, one that lies in a slot out of it.</summary>
    void Choose(long uid)
    {
        for (int i = 0; i < ScoreSlots; i++)
            if (Scores[i]?.Uid == uid) { if (Mode == 1) SetScore(i, null); return; }
        if (FindItem(uid) is not { } it) return;
        if (AddScoreError(it) is { } error) Notice(error); else AddScore(it);
    }
}
