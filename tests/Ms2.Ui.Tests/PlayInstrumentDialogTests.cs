using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

[DataFixture]
public class PlayInstrumentDialogTests
{
    static readonly PerDataSet<(PackSet, MovieSource)> dataBySet = new();

    static (PackSet, MovieSource) Data(string set)
    {
        if (dataBySet.Value.Item1 == null)
        {
            var p = TestData.Packs(DataSets.Dir());
            dataBySet.Value = (p, TestData.Movies(p));
        }
        return dataBySet.Value;
    }

    static IEnumerable<TestCaseData> Sets()
    {
        yield return DataSets.Name == "kms" ? new TestCaseData("restore").SetName("Restore") : new TestCaseData("gms2").SetName("Gms2");
    }

    const long InstrumentUid = 900, ScoreUidA = 901, ScoreUidB = 902;
    const int InstrumentId = 1;

    sealed class Rig
    {
        public UiHost Host;
        public PlayInstrumentDialogController C;
        public InstrumentManager M;
        public readonly List<IOutPacket> Sent = new();
        public readonly List<string> Boxes = new();
        public readonly List<MessageBoxData> CloseBoxes = new();
        public readonly Dictionary<long, Item> Items = new();
        public object Child(string n, object parent = null) => Host.Child(n, parent);
        public string Text(object o) => Rt.ToString(Host.Get(o, "text"));
        public void Settle() { for (int i = 0; i < 60; i++) Host.Player.Tick(); }
        public byte[] Bytes(IOutPacket p) { var w = new Maple2.PacketLib.Tools.ByteWriter(); p.Write(w); return w.ToArray(); }
        public List<byte> Modes() { var l = new List<byte>(); foreach (var p in Sent) l.Add(Bytes(p)[0]); return l; }
    }

    static Item ItemOf(int type, long uid, int uses = 5)
    {
        var d = new ItemData { Id = (int)uid, Type = type };
        var it = Item.Create(d, 1);
        it.Uid = uid;
        it.Record = new EquipItem { Id = d.Id, Uid = uid, RemainUses = uses };
        return it;
    }

    static Rig Open(string set, int slotCount = 3, int defaultOctave = 5, bool percussion = false)
    {
        var (packs, src) = Data(set);
        var r = new Rig();
        var table = InstrumentTable.Of(
            new[] { new InstrumentTable.Instrument(InstrumentId, 7, 0, slotCount) },
            new[] { new InstrumentTable.Category(7, 40, percussion ? 38 : 0, defaultOctave) });
        r.Items[InstrumentUid] = ItemOf(1, InstrumentUid);
        r.Items[ScoreUidA] = ItemOf(0xc, ScoreUidA);
        r.Items[ScoreUidB] = ItemOf(0xc, ScoreUidB);
        r.M = new InstrumentManager
        {
            Send = r.Sent.Add,
            Box = r.Boxes.Add,
            LocalObjectId = () => 5,
            FindItem = u => r.Items.TryGetValue(u, out var i) ? i : null,
            CategoryOfInstrument = table.CategoryOfInstrument,
        };
        r.M.SetInstrument(InstrumentId, InstrumentUid);
        r.M.EnterPcState();
        r.C = new PlayInstrumentDialogController
        {
            Manager = r.M,
            Table = table,
            FindItem = r.M.FindItem,
            ShowCloseBox = r.CloseBoxes.Add,
        };
        var model = new UiModel(new GameTables(packs, "en")) { HasLocalPlayer = true };
        var (rt, p) = src.Open(r.C.Movie, x => x.Budget = 40_000_000);
        p.StageW = 1600; p.StageH = 1200;
        r.Host = new UiHost(p, r.C, model);
        Assert.That(r.Host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 30; i++) p.Tick();
        return r;
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void Loads_with_the_octave_and_the_slot_count_of_the_instrument(string set)
    {
        var r = Open(set, slotCount: 2, defaultOctave: 5);
        Assert.That(r.C.IsClosed, Is.False);
        Assert.That(r.C.Octave, Is.EqualTo(5));
        Assert.That(r.C.SlotCount, Is.EqualTo(2));
        Assert.That(r.C.TabIndex, Is.EqualTo(0));
        Assert.That(r.M.Ensemble, Is.True, "the keyboard tab is the ensemble mode");
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void A_key_press_starts_the_solo_then_sends_the_note_and_release_sends_velocity_zero(string set)
    {
        var r = Open(set);
        Assert.That(r.C.OnCallback("OnKeyPress", new object[] { 3 }), Is.True);
        Assert.That(r.Modes(), Is.EqualTo(new List<byte> { 0, 1 }));
        int note = 5 * 12 + 11 + 3;
        Assert.That(r.Sent[1], Is.EqualTo(PlayInstrumentRequest.Note(InstrumentManager.NoteMessage(0, note, 100))));
        Assert.That(r.M.PcSub, Is.EqualTo(InstrumentManager.StateNotes));
        Assert.That(r.C.OnCallback("OnKeyUp", new object[] { 3 }), Is.True);
        Assert.That(r.Sent[2], Is.EqualTo(PlayInstrumentRequest.Note(InstrumentManager.NoteOffMessage(0, note, 0))));
        Assert.That(InstrumentManager.NoteOffMessage(0, note, 0), Is.EqualTo(0x80 | (note << 8)), "a release is a note off, not a note on of velocity 0");
        r.C.OnCallback("OnKeyPress", new object[] { 4 });
        Assert.That(r.Modes(), Is.EqualTo(new List<byte> { 0, 1, 1, 1 }), "only the first note sends the start");
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void A_percussion_instrument_plays_its_own_note_and_sends_no_release(string set)
    {
        var r = Open(set, percussion: true);
        var snd = new Sound();
        r.M.Sound = snd;
        r.C.OnCallback("OnKeyPress", new object[] { 2 });
        Assert.That(r.Sent[1], Is.EqualTo(PlayInstrumentRequest.Note(0x99 | (38 << 8) | (100 << 16))), "a drum part plays on slot 9 and the note carries that channel");
        Assert.That(snd.Notes, Is.EqualTo(new[] { (9, 0x99 | (38 << 8) | (100 << 16)) }));
        int before = r.Sent.Count;
        r.C.OnCallback("OnKeyUp", new object[] { 2 });
        Assert.That(r.Sent, Has.Count.EqualTo(before));
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void The_octave_stays_inside_1_to_7(string set)
    {
        var r = Open(set, defaultOctave: 6);
        r.C.OnCallback("OnOctave", new object[] { 1 });
        r.C.OnCallback("OnOctave", new object[] { 1 });
        Assert.That(r.C.Octave, Is.EqualTo(7));
        for (int i = 0; i < 9; i++) r.C.OnCallback("OnOctave", new object[] { -1 });
        Assert.That(r.C.Octave, Is.EqualTo(1));
        Assert.That(r.C.NoteOf(1), Is.EqualTo(1 * 12 + 11 + 1));
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void The_score_tab_leaves_the_keyboard_mode_and_fills_a_slot(string set)
    {
        var r = Open(set);
        r.C.OnCallback("OnSelectTab", new object[] { 1 });
        Assert.That(r.M.Ensemble, Is.False);
        Assert.That(r.C.Mode, Is.EqualTo(1));
        r.C.OnCallback("OnItemDragEnd", new object[] { 1, "", ScoreUidA.ToString() });
        Assert.That(r.C.Scores[0]?.Uid, Is.EqualTo(ScoreUidA));
        r.C.OnCallback("OnItemDragEnd", new object[] { 2, "", ScoreUidA.ToString() });
        Assert.That(r.C.Scores[0], Is.Null, "the same score moves to the new slot");
        Assert.That(r.C.Scores[1]?.Uid, Is.EqualTo(ScoreUidA));
        Assert.DoesNotThrow(() => r.C.OnCallback("OnItemDragEnd", new object[] { 3, "", "not a uid" }), "a value that is no uid is ignored");
        Assert.That(r.C.Scores[1]?.Uid, Is.EqualTo(ScoreUidA));
        r.C.OnCallback("onClearSlot", new object[] { 2 });
        Assert.That(r.C.Scores[1], Is.Null);
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void A_score_with_no_use_left_does_not_fill_a_slot(string set)
    {
        var r = Open(set);
        r.Items[ScoreUidA] = ItemOf(0xc, ScoreUidA, uses: 0);
        r.C.OnCallback("OnSelectTab", new object[] { 1 });
        r.C.OnCallback("OnItemDragEnd", new object[] { 1, "", ScoreUidA.ToString() });
        Assert.That(r.C.Scores[0], Is.Null);
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void Play_without_a_score_asks_for_one_and_play_with_a_score_sends_mode_3(string set)
    {
        var r = Open(set);
        r.C.OnCallback("OnSelectTab", new object[] { 1 });
        r.Sent.Clear();
        r.C.OnCallback("onPlayNote", Array.Empty<object>());
        Assert.That(r.Boxes, Is.EqualTo(new[] { "s_play_instrument_ui_need_score" }));
        Assert.That(r.Sent, Is.Empty);
        r.C.OnCallback("OnItemDragEnd", new object[] { 1, "", ScoreUidB.ToString() });
        r.C.OnCallback("onPlayNote", Array.Empty<object>());
        Assert.That(r.Sent, Is.EqualTo(new IOutPacket[] { PlayInstrumentRequest.PlayScore(InstrumentUid, ScoreUidB) }));
        Assert.That(r.C.Mode, Is.EqualTo(2), "locked until the server answers");
        r.C.OnCallback("onStopNote", Array.Empty<object>());
        Assert.That(r.Modes(), Is.EqualTo(new List<byte> { 3 }), "a solo stop while waiting sends nothing: no performance yet");
        r.C.OnCallback("onPlayNote", Array.Empty<object>());
        r.M.OnPacket(new InstrumentMessage.ScoreStart(0, 0, 5, default, 100, 40, 0, false, ""));
        r.C.OnCallback("onStopNote", Array.Empty<object>());
        Assert.That(r.Modes(), Is.EqualTo(new List<byte> { 3, 3, 4 }));
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void The_ensemble_play_needs_a_party_and_then_sends_mode_5(string set)
    {
        var r = Open(set);
        r.C.OnCallback("OnSelectTab", new object[] { 1 });
        r.C.OnCallback("OnItemDragEnd", new object[] { 1, "", ScoreUidA.ToString() });
        r.C.OnCallback("onNoteRadioSelectChange", new object[] { 1 });
        r.Sent.Clear();
        r.C.OnCallback("onPlayNote", Array.Empty<object>());
        Assert.That(r.Boxes, Is.EqualTo(new[] { "s_play_instrument_ui_need_party_for_ensemble" }));
        Assert.That(r.Sent, Is.Empty);
        r.M.InParty = () => true;
        r.C.OnCallback("onPlayNote", Array.Empty<object>());
        Assert.That(r.Sent, Is.EqualTo(new IOutPacket[] { PlayInstrumentRequest.PlayEnsemble(InstrumentUid, ScoreUidA) }));
        r.C.OnCallback("onStopNote", Array.Empty<object>());
        Assert.That(r.Modes(), Is.EqualTo(new List<byte> { 5, 6 }), "a stop while waiting stops the ensemble");
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void A_score_start_packet_moves_the_dialog_to_playing_and_the_end_back(string set)
    {
        var r = Open(set);
        r.C.OnCallback("OnSelectTab", new object[] { 1 });
        r.C.OnCallback("OnItemDragEnd", new object[] { 1, "", ScoreUidA.ToString() });
        r.C.OnCallback("onPlayNote", Array.Empty<object>());
        r.M.OnPacket(new InstrumentMessage.ScoreStart(0, 0, 5, default, 100, 40, 0, false, ""));
        Assert.That(r.M.Performing, Is.True);
        Assert.That(r.C.Mode, Is.EqualTo(3));
        Assert.That(r.M.PcSub, Is.EqualTo(InstrumentManager.StateScore));
        r.M.OnPacket(new InstrumentMessage.Stop(0, 5, true));
        Assert.That(r.M.Performing, Is.False);
        Assert.That(r.C.Mode, Is.EqualTo(1));
        Assert.That(r.M.PcSub, Is.EqualTo(InstrumentManager.StateIdle));
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void Closing_while_a_score_plays_asks_first_and_a_yes_closes(string set)
    {
        var r = Open(set);
        r.C.OnCallback("OnSelectTab", new object[] { 1 });
        r.C.OnCallback("OnItemDragEnd", new object[] { 1, "", ScoreUidA.ToString() });
        r.C.OnCallback("onPlayNote", Array.Empty<object>());
        r.M.OnPacket(new InstrumentMessage.ScoreStart(0, 0, 5, default, 100, 40, 0, false, ""));
        r.Sent.Clear();
        Assert.That(r.C.OnCallbackBeforeDialog("OnCloseDialog", null), Is.True);
        Assert.That(r.CloseBoxes, Has.Count.EqualTo(1));
        Assert.That(r.M.InstrumentSelected, Is.True);
        r.CloseBoxes[0].Callback(1, r.CloseBoxes[0]);
        r.Settle();
        Assert.That(r.C.IsClosed, Is.False, "a no keeps it open");
        Assert.That(r.M.InstrumentSelected, Is.True);
        r.CloseBoxes[0].Callback(0, r.CloseBoxes[0]);
        r.Settle();
        Assert.That(r.C.IsClosed, Is.True);
        Assert.That(r.M.InstrumentSelected, Is.False);
        Assert.That(r.Modes().FindAll(b => b == 4), Has.Count.EqualTo(1), "closing stops the performance once");
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void Closing_with_no_score_playing_closes_at_once_and_leaves_the_instrument(string set)
    {
        var r = Open(set);
        Assert.That(r.C.OnCallbackBeforeDialog("OnCloseDialog", null), Is.True);
        r.Settle();
        Assert.That(r.C.IsClosed, Is.True);
        Assert.That(r.M.InstrumentSelected, Is.False);
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void Closing_when_the_host_closes_the_dialog_on_the_manager_closing_does_not_recurse(string set)
    {
        var r = Open(set);
        int closes = 0;
        r.M.Closed += () => { closes++; r.C.Close(); };   // the host's wiring (EnsureInstrumentManager)
        Assert.That(r.C.OnCallbackBeforeDialog("OnCloseDialog", null), Is.True);
        r.Settle();
        Assert.That(r.C.IsClosed, Is.True);
        Assert.That(closes, Is.EqualTo(1), "the manager stops once");
    }

    [Test]
    public void Packets_other_players_note_plays_in_a_slot_of_their_own()
    {
        var sound = new Sound();
        var m = new InstrumentManager { LocalObjectId = () => 5, Sound = sound };
        m.OnPacket(new InstrumentMessage.Program(1, 9, default, 40, 0));
        m.OnPacket(new InstrumentMessage.Note(1, 9, InstrumentManager.NoteMessage(0, 60, 100)));
        Assert.That(sound.Notes, Has.Count.EqualTo(1));
        Assert.That(sound.Notes[0].slot, Is.Not.EqualTo(0), "slot 0 is the local player");
        m.OnPacket(new InstrumentMessage.Note(2, 10, InstrumentManager.NoteMessage(0, 61, 100)));
        Assert.That(sound.Notes, Has.Count.EqualTo(1), "a voice with no program has no slot");
    }

    [Test]
    public void A_blocked_player_makes_no_sound()
    {
        var sound = new Sound();
        var m = new InstrumentManager { LocalObjectId = () => 5, Sound = sound, IsBlocked = id => id == 9 };
        m.OnPacket(new InstrumentMessage.Program(1, 9, default, 40, 0));
        m.OnPacket(new InstrumentMessage.Note(1, 9, InstrumentManager.NoteMessage(0, 60, 100)));
        Assert.That(sound.Notes, Is.Empty);
    }

    [Test]
    public void The_ensemble_effect_kind_is_own_or_other()
    {
        var got = new List<(int, int)>();
        var m = new InstrumentManager { LocalObjectId = () => 5, EnsembleEffect = (o, k) => got.Add((o, k)) };
        m.OnPacket(new InstrumentMessage.EnsembleEffect(5));
        m.OnPacket(new InstrumentMessage.EnsembleEffect(9));
        Assert.That(got, Is.EqualTo(new[] { (5, 1), (9, 3) }));
    }

    [Test]
    public void A_score_value_packet_sets_the_remaining_uses_and_a_map_change_clears_the_state()
    {
        var score = ItemOf(0xc, 40, uses: 5);
        int changed = 0;
        var m = new InstrumentManager { FindItem = u => u == 40 ? score : null };
        m.ItemChanged += _ => changed++;
        m.OnPacket(new InstrumentMessage.ScoreValue(40, 2));
        Assert.That(score.Record.RemainUses, Is.EqualTo(2));
        Assert.That(changed, Is.EqualTo(1));
        m.SetInstrument(1, 7);
        m.OnMapLeft();
        Assert.That(m.Ensemble, Is.False);
    }

    [Test]
    public void A_custom_score_is_empty_by_its_writer_and_times_by_its_own_block()
    {
        var m = new InstrumentManager();
        var custom = ItemOf(0xc, 41, uses: 0);
        custom.Data.CustomNote = true; custom.Data.MusicPlayTime = 9000;
        custom.Record.HasMusic = true; custom.Record.MusicTitle = "title"; custom.Record.MusicWriter = ""; custom.Record.MusicDuration = 1234;
        Assert.That(m.IsValid(custom), Is.True, "no writer: an empty score, so no use is needed (IsEmpty is the writer only)");
        custom.Record.MusicWriter = "writer";
        Assert.That(m.IsValid(custom), Is.False, "a written score with no use left");
        custom.Record.MusicTitle = "";
        Assert.That(InstrumentManager.ScoreDuration(custom), Is.EqualTo(1234), "a custom score's own time even with no title");
        custom.Record.HasMusic = false;
        Assert.That(InstrumentManager.ScoreDuration(custom), Is.EqualTo(0), "a custom score without a block has no time");
        var table = ItemOf(0xc, 42);
        table.Data.MusicPlayTime = 9000;
        table.Record.HasMusic = true; table.Record.MusicTitle = "title"; table.Record.MusicDuration = 1234;
        Assert.That(InstrumentManager.ScoreDuration(table), Is.EqualTo(9000), "a table score takes the table's play time");
    }

    [Test]
    public void The_note_message_packs_channel_note_and_velocity()
    {
        Assert.That(InstrumentManager.NoteMessage(0, 60, 100), Is.EqualTo(0x90 | (60 << 8) | (100 << 16)));
        Assert.That(InstrumentManager.NoteMessage(9, 200, 200), Is.EqualTo(0x99 | (200 << 8) | (200 << 16)), "midimessage.cpp masks note and velocity with 0xff");
        Assert.That(InstrumentManager.NoteOffMessage(0, 60, 0), Is.EqualTo(0x80 | (60 << 8)));
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void A_stop_for_a_performer_without_a_slot_ends_nothing(string set)
    {
        var r = Open(set);
        int ended = 0;
        r.M.ScorePlayEnded += () => ended++;
        r.M.OnPacket(new InstrumentMessage.Stop(0, 5, true));
        Assert.That(ended, Is.EqualTo(0), "instrumentmanager.cpp:435 returns before the end when the key holds no slot");
        r.M.OnPacket(new InstrumentMessage.ScoreStart(0, 0, 5, default, 100, 40, 0, false, ""));
        r.M.OnPacket(new InstrumentMessage.Stop(0, 5, true));
        Assert.That(ended, Is.EqualTo(1));
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void The_solo_checks_the_score_first_and_the_ensemble_the_instrument_first(string set)
    {
        var r = Open(set);
        r.M.InParty = () => true;
        r.Items.Clear();
        Assert.That(r.M.PlayScore(ScoreUidA), Is.False);
        Assert.That(r.M.PlayEnsemble(ScoreUidA), Is.False);
        Assert.That(r.Boxes, Is.EqualTo(new[] { "s_play_instrument_invalid_music_score", "s_play_instrument_invalid_instrument" }));
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void A_note_without_the_instrument_item_shows_no_notice(string set)
    {
        var r = Open(set);
        var notices = new List<string>();
        r.M.Notice = notices.Add;
        r.Items.Remove(InstrumentUid);
        Assert.That(r.M.NoteOn(60), Is.False);
        Assert.That(notices, Is.Empty, "instrumentmanager.cpp:602 returns quietly on a missing item");
        r.Items[InstrumentUid] = ItemOf(1, InstrumentUid);
        r.Items[InstrumentUid].ExpiryTime = 1;
        r.M.ServerTime = () => 100;
        Assert.That(r.M.NoteOn(60), Is.False);
        Assert.That(notices, Is.EqualTo(new[] { "s_play_instrument_invalid_instrument" }));
    }

    sealed class Sound : IInstrumentSound
    {
        public readonly List<(int slot, int msg)> Notes = new();
        public void ProgramChange(int slot, int program) { }
        public void NoteMessage(int slot, int message) => Notes.Add((slot, message));
        public void ClearChannel(int slot) { }
        public void RemoveTrack(int key) { }
        public void PlayScore(int slot, byte kind, string text, int startTick) { }
    }
}
