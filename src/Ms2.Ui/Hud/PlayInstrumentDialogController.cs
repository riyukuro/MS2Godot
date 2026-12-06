using Ms2.Avm2;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIPlayInstrumentDialog (client/ms2/uiplayinstrumentdialog.cpp, "PlayInstrumentDialog", UI id 0x4eec, movie uiplayinstrumentdialog): the
/// instrument window opened by the server's answer to the OpenInstrument item use (<see cref="InstrumentManager.SetInstrument"/>). Tab 0
/// is the keyboard (OnKeyPress / OnKeyUp play <c>octave * 12 + 11 + key</c> through <see cref="InstrumentManager.NoteOn"/> and NoteOff,
/// OnOctave moves the octave inside 1..7, default 4), tab 1 is the score page: three score slots (drag a score item in, onClearSlot empties
/// one), onPlayNote plays the first filled slot solo or as the party's ensemble, onStopNote stops it. SetMode: 1 idle (play button), 2 locked
/// waiting for the server, 3 playing (stop button and the time text).
/// STILL-OPEN: the mastery bar (UpdateMasteryBar, the player's instrument mastery is not held), the keyboard-key handling of the ensemble
/// (the dialog's per-frame key scan with its 5 s idle reset) and the auto-play pane 0x4f07 (<see cref="AutoPlay"/> only keeps the flag).
/// </summary>
public sealed class PlayInstrumentDialogController : UiController
{
    public const int UiId = 0x4eec;
    public const int ScoreSlots = 3, MinOctave = 1, MaxOctave = 7, DefaultOctave = 4;

    public override string Movie => "uiplayinstrumentdialog";
    protected override string EntityMethod => "";
    const string EntityClass = "scaleform.ms2.controls.dialog.Instrument.PlayInstrumentDialog";
    public override string TypeName => "PlayInstrumentDialog";

    public override AsObject FindEntity()
    {
        static bool Is(AsClass k) { for (; k != null; k = k.Super) if (k.Name == EntityClass) return true; return false; }
        static Ms2.Avm2.Flash.AsDisplayObject Walk(Ms2.Avm2.Flash.AsDisplayObject o)
        {
            if (Is(o.Class)) return o;
            if (o is Ms2.Avm2.Flash.AsContainer c) foreach (var k in c.Children) if (Walk(k) is { } r) return r;
            return null;
        }
        return Host.Player.Root == null ? null : Walk(Host.Player.Root);
    }

    public InstrumentManager Manager;
    public InstrumentTable Table = InstrumentTable.Of(Array.Empty<InstrumentTable.Instrument>(), Array.Empty<InstrumentTable.Category>());
    public Func<long, Item> FindItem = _ => null;
    /// <summary>The bag slot that was dragged (the movie sends the slot's uid text).</summary>
    public Action<string> Notice = _ => { };
    public Action<Ms2.Ui.Hud.MessageBoxData> ShowBox = MessageBoxQueue.Show;
    /// <summary>The local player is the leader of the party (the play button of an ensemble reads "play" instead of "ready").</summary>
    public Func<bool> IsPartyLeader = () => false;
    /// <summary>The client tick in ms (the playing time text).</summary>
    public Func<int> Tick = () => 0;
    /// <summary>The unfinished score page's saved tab and ensemble choice (the movie's history).</summary>
    public int SavedTab;

    string Common(string key) => Model.Tables.Common(key) ?? "";

    // ---- the state (m_nMode, m_nKind, m_nTab, m_nOctave, the slots) -------------------------------------------------
    public int Mode { get; private set; }
    /// <summary>0 solo, 1 ensemble (the radio of the score page).</summary>
    public int Kind { get; private set; }
    public int TabIndex { get; private set; }
    public int Octave { get; private set; } = DefaultOctave;
    public int Current { get; private set; }
    public bool Stopped { get; private set; }
    public bool AutoPlay { get; private set; }
    public int StartTick { get; private set; }
    public int EndTick { get; private set; }
    public int SlotCount { get; private set; }
    public readonly Item[] Scores = new Item[ScoreSlots];

    object page, playPage, scorePage, tab, stopButton, playButton, timeText;

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        page = Host.Child("m_playDirectPage");
        scorePage = Host.Child("m_playScorePage");
        tab = Host.Child("m_tab");
        if (page == null || scorePage == null || tab == null) { Close(); return; }
        Manager.InstrumentSet += OnInstrumentSet;
        Manager.ScorePlayStarted += OnScorePlayStart;
        Manager.ScorePlayEnded += OnScorePlayEnd;
        Manager.PlayModeReset += ResetMode;
        var cat = Table.CategoryOfInstrument(Manager.InstrumentId);
        Octave = cat is { DefaultOctave: >= MinOctave and <= MaxOctave } c ? c.DefaultOctave : DefaultOctave;
        SetText("m_currentInstrument", InstrumentName());
        SlotCount = Table.FindInstrument(Manager.InstrumentId)?.SoloRelayScoreCount ?? 0;
        Call(scorePage, "setSlotCount", SlotCount);
        Call(page, "setOctave", Octave);
        Select(SavedTab);
    }

    void OnInstrumentSet(int id) { SetText("m_currentInstrument", InstrumentName()); }

    /// <summary>"{category name} {instrument name}": only instruments 1 and 2 have a name key (the table's name text).</summary>
    public string InstrumentName()
    {
        int id = Manager.InstrumentId;
        string cat = Common("s_play_instrument_instrument_category_name_" + (Table.FindInstrument(id)?.Category ?? 0));
        string name = id is 1 or 2 ? Common("s_play_instrument_instrument_name_" + id) : "";
        return (cat + " " + name).Trim();
    }

    void SetText(string child, string text)
    {
        if (Host.Child(child) is { } f) Host.Set(f, "text", text ?? "");
    }

    /// <summary>A call on the movie's own page that a movie without that method skips.</summary>
    void Call(object target, string method, params object[] args)
    {
        if (target != null) Host.RT.Guard("play instrument " + method, () => Host.Invoke(target, method, args));
    }

    // ---- the callbacks of the movie ---------------------------------------------------------------------------------
    public override bool OnCallbackBeforeDialog(string name, object[] args)
    {
        if (!string.Equals(name, "OnCloseDialog", StringComparison.OrdinalIgnoreCase)) return false;
        RequestClose();
        return true;
    }

    public override bool OnCallback(string name, object[] args)
    {
        int Arg(int i) => args != null && args.Length > i ? (int)Rt.ToNumber(args[i]) : 0;
        switch (name.ToLowerInvariant())
        {
            case "onkeypress": Manager.NoteOn(NoteOf(Arg(0))); return true;
            case "onkeyup": Manager.NoteOff(NoteOf(Arg(0))); return true;
            case "onoctave": Octave = Math.Clamp(Octave + Arg(0), MinOctave, MaxOctave); Call(page, "setOctave", Octave); return true;
            case "onselecttab": Select(Arg(0)); return true;
            case "onnoteradioselectchange": Kind = Arg(0); SetMode(Mode); return true;
            case "onplaynote": OnPlayNote(); return true;
            case "onstopnote": OnStopNote(); return true;
            case "onclearslot": SetScore(Arg(0) - 1, null); return true;
            case "onitemdragend":
                if (args != null && args.Length > 2) OnItemDragEnd(Arg(0), args[2]);
                return true;
            default: return false;
        }
    }

    /// <summary>OnKeyPress / OnKeyUp: the note of key <paramref name="key"/> of the octave.</summary>
    public int NoteOf(int key) => Octave * 12 + 11 + key;

    /// <summary>SetPage (OnSelectTab): the keyboard tab is the ensemble (SetEnsemble true, the score play stopped), the score tab
    /// leaves it (SetEnsemble false, the slots cleared).</summary>
    void Select(int n)
    {
        TabIndex = SavedTab = n;
        if (n == 0)
        {
            Manager.SetEnsemble(true);
            Manager.StopPerform();
            SetMode(0); // SetPage (uiplayinstrumentdialog.cpp:782)
        }
        else
        {
            Manager.SetEnsemble(false);
            for (int i = 0; i < ScoreSlots; i++) SetScore(i, null);
            SetMode(1);
        }
    }

    // ---- the score slots ------------------------------------------------------------------------------------------
    /// <summary>OnItemDragEnd(index, name, value): only on the score page; a score item dragged in a slot fills it and leaves the other slots.</summary>
    void OnItemDragEnd(int index, object value)
    {
        if (Mode != 1) return;
        long uid;
        if (value is string s) { if (!long.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out uid)) return; }
        else uid = (long)Rt.ToNumber(value);
        var it = FindItem(uid);
        if (it == null) return;
        SetScore(index - 1, it);
        for (int i = 0; i < ScoreSlots; i++)
            if (i != index - 1 && Scores[i]?.Uid == uid) SetScore(i, null);
    }

    /// <summary>SetScore(i, item): an item with a use left, a valid score; the slot's info goes to OnSetScore(i + 1, ...).</summary>
    public bool SetScore(int i, Item it)
    {
        if (scorePage == null || Mode != 1 || i < 0 || i >= ScoreSlots || i >= SlotCount) return false;
        if (it == null)
        {
            Scores[i] = null;
            Call(scorePage, "OnSetScore", i + 1, null);
            return true;
        }
        if ((it.Record?.RemainUses ?? 0) < 1 || !it.Data.IsScoreItem || !Manager.IsValid(it)) return false;
        Scores[i] = it;
        Call(scorePage, "OnSetScore", i + 1, ScoreInfo(it));
        return true;
    }

    /// <summary>The slot object of OnSetScore: title, writer (only a written one), the recommended instrument, the play time and the item uid.</summary>
    AsObject ScoreInfo(Item it)
    {
        var o = new AsObject(Host.RT.ObjectClass);
        var rec = it.Record;
        string title = ItemTooltip.MusicTitle(it, Model.Tables.ItemName(it.Data.Id));
        Host.Set(o, "title", ClientFormat.Format(Common("s_play_instrument_ui_score_info_title"), title));
        if (rec is { HasMusic: true, MusicWriter.Length: > 0 })
            Host.Set(o, "writer", ClientFormat.Format(Common("s_play_instrument_ui_score_info_writer"), rec.MusicWriter));
        int category = rec is { HasMusic: true, MusicTitle.Length: > 0 } ? rec.MusicCategory : it.Data.MusicRecommendCategory;
        Host.Set(o, "recommendInstrument", ClientFormat.Format(Common("s_play_instrument_ui_score_info_instrument"), Common("s_play_instrument_instrument_category_name_" + category)));
        int ms = InstrumentManager.ScoreDuration(it);
        Host.Set(o, "playTime", ClientFormat.Format(Common("s_writemusic_text_playtimer_cur"), ms / 60000, ms / 1000 % 60));
        Host.Set(o, "itemGUID", it.Uid.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return o;
    }

    /// <summary>FUN: the first filled slot is the current one, none gives the "need a score" box.</summary>
    public bool OnPlayNote()
    {
        Current = -1;
        for (int i = 0; i < ScoreSlots; i++) if (Scores[i] != null) { Current = i; break; }
        if (Current < 0) { Current = 0; Box("s_play_instrument_ui_need_score"); return false; }
        Stopped = false;
        bool ok = PlayCurrentScore();
        if (ok) AutoPlay = true;
        return ok;
    }

    /// <summary>PlayCurrentScore: kind 0 solo, kind 1 ensemble; a sent request locks the dialog (mode 2).</summary>
    bool PlayCurrentScore()
    {
        var it = Scores[Current];
        if (it == null) return false;
        bool ok = Kind == 0 ? Manager.PlayScore(it.Uid) : Manager.PlayEnsemble(it.Uid);
        if (ok) SetMode(2);
        return ok;
    }

    public void OnStopNote()
    {
        Stopped = true;
        if (Mode == 3) Manager.StopPerform();
        else if (Mode == 2) { if (Kind == 0) Manager.StopPerform(); else Manager.StopEnsemble(); }
        AutoPlay = false;
    }

    void Box(string key) => Manager.Box(key);

    // ---- the mode ------------------------------------------------------------------------------------------------------
    /// <summary>SetMode(n) (0 does nothing): 1 idle, 2 locked, 3 playing.</summary>
    public void SetMode(int n)
    {
        Mode = n;
        if (n == 0 || scorePage == null) return;
        stopButton = Host.Child("m_stop", scorePage);
        playButton = Host.Child("m_play", scorePage);
        timeText = Host.Child("m_timeText", scorePage);
        bool leader = IsPartyLeader();
        switch (n)
        {
            case 1:
                Call(scorePage, "UnLockComponent");
                Show(stopButton, false); Show(playButton, true); Show(timeText, false);
                SetLabel(playButton, Kind == 0 ? "s_play_instrument_ui_button_play_solo" : leader ? "s_play_instrument_ui_button_play_ensemble" : "s_play_instrument_ui_button_ready_ensemble");
                break;
            case 2:
                Call(scorePage, "LockComponent");
                Show(stopButton, true); Show(playButton, false); Show(timeText, false); // SetMode (uiplayinstrumentdialog.cpp:1160-1221)
                SetLabel(stopButton, Kind == 0 ? "s_play_instrument_ui_button_stop_solo" : "s_play_instrument_ui_button_stop_ready_ensemble");
                break;
            case 3:
                Show(stopButton, true); Show(playButton, false); Show(timeText, true);
                SetLabel(stopButton, Kind == 0 ? "s_play_instrument_ui_button_stop_solo" : "s_play_instrument_ui_button_stop_ensemble");
                break;
        }
        Call(scorePage, "setSlotCount", SlotCount);
    }

    void Show(object o, bool on) { if (o != null) Host.SetVisible(o, on); }
    void SetLabel(object button, string key) { if (button != null) Host.Set(button, "label", Common(key)); }

    void ResetMode() { if (Mode != 0) SetMode(1); }

    /// <summary>OnScorePlayStart(start, end): the play time window and the playing mode with the score's title in the fold text.</summary>
    void OnScorePlayStart(int start, int end)
    {
        StartTick = start; EndTick = end;
        SetMode(3);
        Call(scorePage, "setPlaying", Current + 1, true);
        string title = Scores[Current] is { } it ? ItemTooltip.MusicTitle(it, Model.Tables.ItemName(it.Data.Id)) : "";
        SetText("m_foldText", ClientFormat.Format(Common(Kind == 0 ? "s_play_instrument_ui_unfold_solo_text" : "s_play_instrument_ui_unfold_ensemble_text"), title));
    }

    /// <summary>OnScorePlayEnd: back to idle; the next filled slot plays on unless stopped, else the slots are redrawn from the first.</summary>
    void OnScorePlayEnd()
    {
        StartTick = EndTick = 0;
        SetMode(1);
        Call(scorePage, "setPlaying", Current + 1, false);
        SetText("m_foldText", "");
        int next = Current + 1;
        while (next < ScoreSlots && Scores[next] == null) next++;
        if (!Stopped && next < ScoreSlots)
        {
            Current = next;
            PlayCurrentScore();
            return;
        }
        for (int i = 0; i < ScoreSlots; i++) SetScore(i, Scores[i]);
        Current = 0;
    }

    /// <summary>The dialog's per-frame work: a finished score stops (end tick passed) and the time text counts.</summary>
    public void Update()
    {
        if (Host?.Entity == null || IsClosed) return;
        int now = Tick();
        if (EndTick != 0 && now > EndTick) { Manager.StopPerform(); EndTick = 0; }
        if (Mode == 3 && timeText != null && StartTick != 0)
        {
            int cur = Math.Max(0, now - StartTick), total = Math.Max(0, EndTick - StartTick);
            Host.Set(timeText, "text",
                ClientFormat.Format(Common("s_writemusic_text_playtimer_cur"), cur / 60000, cur / 1000 % 60) + " " +
                ClientFormat.Format(Common("s_writemusic_text_playtimer_total"), total / 60000, total / 1000 % 60));
        }
    }

    /// <summary>A score is playing: the close asks first.</summary>
    public bool NeedsCloseAsk => Manager.Performing;

    public const string AskCloseKey = "s_play_instrument_ui_ask_close_while_playing_score", AskCloseTag = "askClose";

    /// <summary>The close box (ShowMessageBox of <see cref="AskCloseKey"/>, tag askClose): yes closes.</summary>
    public Action<MessageBoxData> ShowCloseBox = MessageBoxQueue.Show;

    /// <summary>vfunc_71 (@0x14100b0f0): while a score plays the close asks first; else the dialog closes.</summary>
    public void RequestClose()
    {
        if (!NeedsCloseAsk) { Close(); return; }
        var box = MessageBoxQueue.Create(1, Common(AskCloseKey), null, AskCloseTag);
        box.Callback = (result, _) => { if (result == 0 && !IsClosed) Close(); return true; };
        ShowCloseBox(box);
    }

    bool closing;

    /// <summary>The manager's Stop raises its Closed event, which the host answers by closing this dialog; the flag keeps that call from re-entering.</summary>
    public override void Close()
    {
        if (closing || IsClosed) return;
        closing = true;
        try
        {
            if (Manager != null)
            {
                Manager.InstrumentSet -= OnInstrumentSet;
                Manager.ScorePlayStarted -= OnScorePlayStart;
                Manager.ScorePlayEnded -= OnScorePlayEnd;
                Manager.PlayModeReset -= ResetMode;
                // the state exit (stateplayinstrumentdata.cpp:381) runs the manager's Stop once, never onStopNote
                Stopped = true; AutoPlay = false;
                Manager.Stop();
            }
            base.Close();
            page = scorePage = tab = stopButton = playButton = timeText = null;
            Mode = 0; AutoPlay = false;
            Array.Clear(Scores);
        }
        finally { closing = false; }
    }
}
