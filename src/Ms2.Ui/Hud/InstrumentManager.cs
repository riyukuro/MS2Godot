using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>What plays the notes: the General MIDI synth of the client (CMidiPlayer).
/// STILL-OPEN: the port holds no MIDI or MML synth, so the notes and scores are routed here and not heard; the host that gets a synth fills this in.</summary>
public interface IInstrumentSound
{
    void ProgramChange(int slot, int program);
    void NoteMessage(int slot, int message);
    void ClearChannel(int slot);
    void RemoveTrack(int key);
    /// <summary>PlayScoreText (kind 1) or PlayScoreFile (kind 0) of a score that starts at <paramref name="startTick"/>.</summary>
    void PlayScore(int slot, byte kind, string text, int startTick);
}

/// <summary>
/// CInstrumentManager (client/ms2/instrumentmanager.cpp; OnPacket @0x140d061b0, NoteOn @0x140d073b0, NoteOff @0x140d07840, PlayScore @0x140d07960,
/// PlayEnsemble @0x140d07f00, StopEnsemble @0x140d085a0, StopPerform @0x140d08600, SetEnsemble @0x140d07260, SetInstrument @0x140d07130,
/// OnPerformStart @0x140d09710, OnPerformEnd @0x140d098a0): the local player's instrument state, the 16 voice slots (slot 0 the local player,
/// 1 to 11 other players but 9, the drum channel 9 shared by every percussion voice, 0x10 none) and the recv/send PlayInstrument handling.
/// The texts, the notices, the sends and the player state change go to the host's delegates; the sound goes to <see cref="Sound"/>.
/// STILL-OPEN: the distance volume (UpdateVolume), the music fade of AddRef/Release (<see cref="MusicDuck"/> reports it), the blocked place
/// check FUN_141bdb660(3), the buddy block of IsBlocked and the end time of a score from its parsed MML (the item's play time stands in for it).
/// </summary>
public sealed partial class InstrumentManager
{
    public const int NoSlot = 0x10;
    /// <summary>The shared percussion channel.</summary>
    public const int DrumSlot = 9;
    /// <summary>The player state ids (SetPcState): 0x7d idle with an instrument, 0x7e playing notes, 0x7f solo score, 0x80 ensemble ready, 0x81 remote score.</summary>
    public const int StateIdle = 0x7d, StateNotes = 0x7e, StateScore = 0x7f, StateEnsemble = 0x80, StateRemote = 0x81;
    /// <summary>The player state id the instrument sub-states belong to (the "play instrument" state 0x2f).</summary>
    public const int PlayInstrumentState = 0x2f;

    readonly struct Voice
    {
        public readonly int Owner, Program, Percussion;
        public Voice(int owner, int program, int percussion) { Owner = owner; Program = program; Percussion = percussion; }
    }

    readonly Dictionary<int, int> slotOfKey = new();
    readonly bool[] slotUsed = new bool[0x10];
    readonly HashSet<int> remoteKeys = new();

    public IInstrumentSound Sound = new NullSound();
    sealed class NullSound : IInstrumentSound
    {
        public void ProgramChange(int slot, int program) { }
        public void NoteMessage(int slot, int message) { }
        public void ClearChannel(int slot) { }
        public void RemoveTrack(int key) { }
        public void PlayScore(int slot, byte kind, string text, int startTick) { }
    }

    // ---- the host --------------------------------------------------------------------------------------------------
    /// <summary>The local player's object id (key 0 of a packet when it is the owner), 0 without a player.</summary>
    public Func<int> LocalObjectId = () => 0;
    public Func<long, Item> FindItem = _ => null;
    public Func<int, InstrumentTable.Category?> CategoryOfInstrument = _ => null;
    public Action<IOutPacket> Send = _ => { };
    /// <summary>A system notice by its common string key.</summary>
    public Action<string> Notice = _ => { };
    /// <summary>A message box by its common string key (the client's ShowMessageBox of one text).</summary>
    public Action<string> Box = _ => { };
    /// <summary>The client's feature switch (feature 10 enables the ensemble).</summary>
    public Func<int, bool> FeatureEnabled = _ => true;
    public Func<bool> InParty = () => false;
    public Func<bool> CanPlayEnsemble = () => true;
    /// <summary>The player's instrument state (<see cref="PlayInstrumentState"/> with a sub-state): the manager keeps it, the host plays its animation.
    /// STILL-OPEN: the player state machine of the port has no play-instrument state, so nothing but this record changes.</summary>
    public event Action<int> PcStateChanged;
    public int PcState { get; private set; }
    public int PcSub { get; private set; }

    /// <summary>The item use that opened the instrument (OpenInstrument @0x140d23c50): the player enters state 0x2f with sub-state 0x7d.</summary>
    public void EnterPcState() { PcState = PlayInstrumentState; PcSub = StateIdle; PcStateChanged?.Invoke(StateIdle); }

    /// <summary>SetPcState(s): only while the player's state is 0x2f.</summary>
    void SetPcState(int sub)
    {
        if (PcState != PlayInstrumentState) return;
        PcSub = sub; PcStateChanged?.Invoke(sub);
    }
    public Func<long> ServerTime = () => 0;
    /// <summary>The client tick in ms and the server tick the packets' start ticks count against (vfunc_1: base = tick - server tick).</summary>
    public Func<int> ClientTick = () => 0;
    public Func<int> ServerTick = () => 0;
    /// <summary>GetBlocked / IsBlocked: a player the local one blocks makes no sound.</summary>
    public Func<int, bool> IsBlocked = _ => false;
    /// <summary>Music ducking: true on the first reference (fade out music 2, 300 ms), false when the last is released (fade in, 5000 ms).</summary>
    public Action<bool> MusicDuck = _ => { };
    /// <summary>The ensemble effect over a player (kind 1 own, 3 another's): the effect service is the host's.</summary>
    public Action<int, int> EnsembleEffect = (_, _) => { };

    // ---- the state --------------------------------------------------------------------------------------------------
    public int InstrumentId { get; private set; }
    public long InstrumentUid { get; private set; }
    public long ScoreUid { get; private set; }
    public bool Ensemble { get; private set; }
    public bool Playing { get; private set; }
    public bool Performing { get; private set; }
    public bool Remote { get; private set; }
    public int Refs { get; private set; }
    int baseTime;

    // ---- events the play dialog and the write dialog take ---------------------------------------------------------
    public event Action<int> InstrumentSet;
    public event Action<int, int> ScorePlayStarted;
    public event Action ScorePlayEnded;
    public event Action<byte> ComposeResult;
    public event Action<long> ScoreMade;
    public event Action<long, string> ScoreTextShown;
    public event Action<long> ItemChanged;
    /// <summary>The play dialog's keyboard mode back to solo (SetMode(1)).</summary>
    public event Action PlayModeReset;
    public event Action Closed;

    public bool InstrumentSelected => InstrumentUid != 0;

    /// <summary>SetInstrument @0x140d07130: called by the local player's StatePlayInstrument::vfunc_4 (stateplayinstrumentdata.cpp:320) with the item's instrument id
    /// (GetInstrumentId: the item's property param1, <see cref="ItemData.InstrumentId"/>) and uid; the play dialog opens.</summary>
    public void SetInstrument(int id, long uid)
    {
        InstrumentId = id; InstrumentUid = uid;
        InstrumentSet?.Invoke(id);
    }

    /// <summary>vfunc_1(map) and vfunc_4(map): a map entered sets the time base, a map left clears everything.</summary>
    public void OnMapEntered() => baseTime = ClientTick() - ServerTick();

    public void OnMapLeft()
    {
        Clear();
        Performing = false; Ensemble = false;
    }

    // ---- the slots ------------------------------------------------------------------------------------------------
    public int SlotOf(int key) => slotOfKey.TryGetValue(key, out int s) ? s : NoSlot;

    int GetSlot(int key, in Voice v)
    {
        if (slotOfKey.TryGetValue(key, out int s)) return s;
        // AllocSlot @0x140d0a1a0: a drum part (Voice::IsRemote) takes slot 9 before key 0 takes slot 0
        if (v.Percussion != 0) { remoteKeys.Add(key); slotOfKey[key] = DrumSlot; return DrumSlot; }
        if (key == 0) { slotOfKey[0] = 0; slotUsed[0] = true; return 0; }
        for (int i = 1; i <= 0xb; i++)
        {
            if (i == DrumSlot || slotUsed[i]) continue;
            slotUsed[i] = true; slotOfKey[key] = i; return i;
        }
        return NoSlot;
    }

    void RemoveSlot(int key, int slot)
    {
        if (slot >= NoSlot) return;
        if (slot == DrumSlot) Sound.RemoveTrack(key); else Sound.ClearChannel(slot);
        remoteKeys.Remove(key);
        slotOfKey.Remove(key);
        if (slot != DrumSlot) slotUsed[slot] = false;
    }

    /// <summary>Clear(): every slot reset, no voices, no references.</summary>
    public void Clear()
    {
        foreach (var kv in slotOfKey.ToArray()) RemoveSlot(kv.Key, kv.Value);
        slotOfKey.Clear(); remoteKeys.Clear(); Array.Clear(slotUsed);
        Refs = 0;
        flags = 0; // instrumentmanager.cpp:1139
    }

    void AddRef() { if (++Refs == 1) MusicDuck(true); }
    void Release() { if (Refs > 0) Refs--; if (Refs == 0) MusicDuck(false); }

    // ---- recv PlayInstrument (OnPacket @0x140d061b0) ----------------------------------------------------------------
    public void OnPacket(InstrumentMessage m)
    {
        int local = LocalObjectId();
        switch (m)
        {
            case InstrumentMessage.Program p:
            {
                int key = p.Owner == local ? 0 : p.Key;
                int slot = GetSlot(key, new Voice(p.Owner, p.GmProgram, p.Percussion));
                if (slot == NoSlot) return;
                Sound.ProgramChange(slot, p.GmProgram);
                return;
            }
            case InstrumentMessage.Note n:
            {
                int key = n.Owner == local ? 0 : n.Key;
                if (IsBlocked(n.Owner)) return;
                if (!slotOfKey.TryGetValue(key, out int slot)) return;
                Sound.NoteMessage(slot, n.Message);
                return;
            }
            case InstrumentMessage.ScoreStart s:
            {
                int key = s.Owner == local ? 0 : s.Key;
                int slot = GetSlot(key, new Voice(s.Owner, s.GmProgram, s.Percussion));
                if (slot == NoSlot) return;
                int bt = baseTime;
                int start = s.StartTick + 300 + bt;
                if (s.Percussion == 0) Sound.ProgramChange(slot, s.GmProgram);
                Sound.PlayScore(slot, s.Kind, s.Text, start);
                OnPerformStart(s.Owner, start, EndOf(s, start), s.Remote);
                return;
            }
            case InstrumentMessage.EnsembleCancelled:
                PlayModeReset?.Invoke();
                SetPcState(StateIdle);
                return;
            case InstrumentMessage.Stop st:
            {
                int key = st.Owner == local ? 0 : st.Key;
                if (!slotOfKey.TryGetValue(key, out int slot)) return; // instrumentmanager.cpp:435: no slot, no end
                RemoveSlot(key, slot);
                if (st.ScoreEnded) OnPerformEnd(st.Owner);
                return;
            }
            case InstrumentMessage.ScoreMade made:
                ScoreMade?.Invoke(made.ItemUid);
                return;
            case InstrumentMessage.ScoreValue v:
                if (FindItem(v.ItemUid) is { Record: { } rec }) { rec.RemainUses = v.Value; ItemChanged?.Invoke(v.ItemUid); }
                return;
            case InstrumentMessage.ScoreText t:
                if (FindItem(t.ItemUid) != null) ScoreTextShown?.Invoke(t.ItemUid, t.Text);
                return;
            case InstrumentMessage.EnsembleEffect e:
                EnsembleEffect(e.ObjectId, e.ObjectId == local ? 1 : 3);
                return;
            case InstrumentMessage.ComposeResult c:
                ComposeResult?.Invoke(c.Result);
                PlayModeReset?.Invoke();
                return;
        }
    }

    /// <summary>The end of a score: the played item's play time from its start (STILL-OPEN: the client takes it from the parsed events).</summary>
    int EndOf(InstrumentMessage.ScoreStart s, int start)
    {
        if (s.Owner != LocalObjectId() || FindItem(ScoreUid) is not { } it) return 0;
        return start + ScoreDuration(it);
    }

    /// <summary>GetMusicDuration (item.cpp:2426): a custom score's own time (0 without a music block), else the table's play time.</summary>
    public static int ScoreDuration(Item it) => it.Data.CustomNote ? (it.Record is { HasMusic: true } r ? r.MusicDuration : 0) : it.Data.MusicPlayTime;

    // ---- the item rules --------------------------------------------------------------------------------------------
    /// <summary>CItem::FUN_140528980: an item that is not expired; a score item also with a use left and, when custom, a written block in state 0 or 1.</summary>
    public bool IsValid(Item it)
    {
        if (it == null) return false;
        if (it.ExpiryTime > 0 && it.ExpiryTime <= ServerTime() && !it.Data.IsPetItem && !it.Data.HasMaidId) return false;
        if (!it.Data.IsScoreItem) return true;
        bool custom = it.Data.CustomNote;
        bool empty = custom && (it.Record == null || !it.Record.HasMusic || it.Record.MusicWriter.Length == 0); // IsEmpty: the writer string only (itemsocketsystemutil.cpp:1794)
        if (!empty && (it.Record?.RemainUses ?? 0) < 1) return false;
        if (custom && (it.Record is not { HasMusic: true } m || m.MusicState > 1)) return false;
        return true;
    }

    // ---- send ---------------------------------------------------------------------------------------------------------
    InstrumentTable.Category? Category() => CategoryOfInstrument(InstrumentId);

    /// <summary>NoteOn(note) @0x140d073b0.</summary>
    public bool NoteOn(int note)
    {
        if (!Ensemble) return false;
        var inst = FindItem(InstrumentUid);
        if (inst == null) return false; // instrumentmanager.cpp:602: no item, no notice
        if (!IsValid(inst)) { Notice("s_play_instrument_invalid_instrument"); return false; }
        if (LocalObjectId() == 0 || Category() is not { } cat) return false;
        int slot = GetSlot(0, new Voice(LocalObjectId(), cat.GmId, cat.PercussionId));
        if (slot == NoSlot) return false;
        if (!Playing)
        {
            Playing = true;
            Send(PlayInstrumentRequest.Start(InstrumentUid));
            Sound.ProgramChange(slot, cat.GmId);
            SetPcState(StateNotes);
        }
        if (cat.PercussionId != 0) note = cat.PercussionId;
        int msg = NoteMessage(slot, note, 100); // instrumentmanager.cpp:643: NoteOn(nSlot, ...)
        Sound.NoteMessage(slot, msg);
        Send(PlayInstrumentRequest.Note(msg));
        return true;
    }

    /// <summary>NoteOff(note) @0x140d07840: a percussion instrument sends none.</summary>
    public bool NoteOff(int note)
    {
        if (Category() is not { } cat || cat.IsPercussion) return false;
        int msg = NoteOffMessage(0, note, 0); // instrumentmanager.cpp:660: NoteOff(0, ...) sent to slot 0
        Sound.NoteMessage(0, msg);
        Send(PlayInstrumentRequest.Note(msg));
        return true;
    }

    /// <summary>CMidiMessage::NoteOn (midimessage.cpp:59): 0x90 | channel, note, velocity.</summary>
    public static int NoteMessage(int channel, int note, int velocity) => 0x90 | (channel & 0xf) | ((note & 0xff) << 8) | ((velocity & 0xff) << 16);

    /// <summary>CMidiMessage::NoteOff (midimessage.cpp:65): 0x80 | channel, note, velocity.</summary>
    public static int NoteOffMessage(int channel, int note, int velocity) => 0x80 | (channel & 0xf) | ((note & 0xff) << 8) | ((velocity & 0xff) << 16);

    /// <summary>PlayScore checks the score first (instrumentmanager.cpp:671-691), PlayEnsemble the instrument first (:724-744).</summary>
    bool CheckScorePlay(long scoreUid, bool instrumentFirst = false)
    {
        var score = FindItem(scoreUid);
        if (instrumentFirst && !IsValid(FindItem(InstrumentUid))) { Box("s_play_instrument_invalid_instrument"); return false; }
        if (!IsValid(score)) { Box("s_play_instrument_invalid_music_score"); return false; }
        if (!instrumentFirst && !IsValid(FindItem(InstrumentUid))) { Box("s_play_instrument_invalid_instrument"); return false; }
        return score.Data.IsScoreItem;
    }

    /// <summary>PlayScore(scoreUid) @0x140d07960: solo.</summary>
    public bool PlayScore(long scoreUid)
    {
        if (!CheckScorePlay(scoreUid)) return false;
        ScoreUid = scoreUid;
        Send(PlayInstrumentRequest.PlayScore(InstrumentUid, scoreUid));
        return true;
    }

    /// <summary>PlayEnsemble(scoreUid) @0x140d07f00: a party's ensemble.</summary>
    public bool PlayEnsemble(long scoreUid)
    {
        if (!InParty()) { Box("s_play_instrument_ui_need_party_for_ensemble"); return false; }
        if (!CheckScorePlay(scoreUid, instrumentFirst: true)) return false;
        ScoreUid = scoreUid;
        Send(PlayInstrumentRequest.PlayEnsemble(InstrumentUid, scoreUid));
        SetPcState(StateEnsemble);
        return true;
    }

    /// <summary>StopEnsemble @0x140d085a0.</summary>
    public void StopEnsemble() => Send(PlayInstrumentRequest.StopEnsemble());

    /// <summary>StopPerform @0x140d08600: only while performing.</summary>
    public void StopPerform()
    {
        if (Performing) Send(PlayInstrumentRequest.StopPerform());
    }

    /// <summary>SetEnsemble(b) @0x140d07260: the keyboard mode; needs feature 10.</summary>
    public void SetEnsemble(bool on)
    {
        if (!FeatureEnabled(10) || Ensemble == on) return;
        Ensemble = on;
        if (!on) { Playing = false; Send(PlayInstrumentRequest.StopSolo()); }
        SetPcState(StateIdle);
    }

    /// <summary>
    /// OnPerformStart(owner, start, end, remote) @0x140d09710 (instrumentmanager.cpp:973-1006): for the local owner the score
    /// starts (left at once by StopPerform when the player left state 0x2f), then the AddRef for every owner. STILL-OPEN: the
    /// platform's vfunc_52(scoreUid, remote) and the ensemble's auto-play pane 0x4f07 SetMode(5).
    /// </summary>
    void OnPerformStart(int owner, int start, int end, bool remote)
    {
        if (owner == LocalObjectId())
        {
            Performing = true; Remote = remote;
            if (PcState != PlayInstrumentState) { StopPerform(); return; }
            ScorePlayStarted?.Invoke(start, end);
            SetPcState(remote ? StateRemote : StateScore);
        }
        AddRef();
    }

    /// <summary>
    /// OnPerformEnd(owner) @0x140d098a0 (instrumentmanager.cpp:1008-1030): for the local owner the score ends (performing off,
    /// score uid 0, the dialog's OnScorePlayEnd, state 0x7d, remote off); the Release of the score's AddRef runs last, for
    /// every owner. STILL-OPEN: the owner's animation speed reset FUN_14165ebb0(1.0) first (it undoes PlayEvents' tempo
    /// speed, which is not ported) and the platform's vfunc_53(scoreUid, remote).
    /// </summary>
    void OnPerformEnd(int owner)
    {
        if (owner == LocalObjectId())
        {
            Performing = false; ScoreUid = 0;
            ScorePlayEnded?.Invoke();
            SetPcState(StateIdle);
            Remote = false;
        }
        Release();
    }

    /// <summary>Stop(): leave the instrument.</summary>
    public void Stop()
    {
        InstrumentId = 0; InstrumentUid = 0; ScoreUid = 0;
        SetEnsemble(false);
        StopPerform();
        PcState = 0; PcSub = 0;
        Closed?.Invoke();
    }

    /// <summary>CheckPlayState: the player's state 0x2f with sub-state 0x80 leaves the ensemble, else the dialog takes its mode again.</summary>
    public bool CheckPlayState()
    {
        if (PcState != PlayInstrumentState) return false;
        if (PcSub == StateEnsemble) StopEnsemble(); else PlayModeReset?.Invoke();
        return true;
    }
}
