using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The quiz event's windows on their movies (needs MS2_DATA): the question and answer card (UIQuizDialog 0x4ee1,
/// uiquizdialog.cpp) and the UGC OX quiz event's dialogs (0x4f44, 0x4f45, 0x4f47, 0x4f48, 0x4f7d): each movie loads, every callback
/// the client answers is answered, and the sends carry the client's HomeAction sub types.</summary>
[DataFixture]
public class QuizDialogsTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static void Setup()
    {
        var d = DataSets.Dir();
        packs ??= TestData.Packs(d);
        src ??= TestData.Movies(packs);
        tables ??= new GameTables(packs, "en");
    }

    static (UiHost Host, Runtime Run) Load(UiController c)
    {
        Setup();
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1920; p.StageH = 1200;
        var h = new UiHost(p, c, new UiModel(tables)) { ClientStageW = 1920, ClientStageH = 1200 };
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 3; i++) p.Tick();
        return (h, rt);
    }

    static string TextOf(UiHost h, object clip, string clipName, string field = "textField")
    {
        var c = h.FindNamed(clipName, (AsDisplayObject)clip);
        var f = c == null ? null : h.FindNamed(field, c);
        return f == null ? null : Rt.ToString(h.Get(f, "text"));
    }

    [Test, GameData]
    public void TheQuestionPageShowsTheTextsAndCountsDown()
    {
        Setup();
        long now = 1000;
        var sounds = new List<string>();
        var c = new QuizDialogController { TickMs = () => now, Sound = sounds.Add };
        var (h, rt) = Load(c);
        Assert.That(h.Entity, Is.Not.Null);
        sounds.Clear();   // OnLoadComplete shows the (empty) page: the count of 0 sounds like the client's
        c.OnQuizPacket(new QuizQuestion("cat", "line1\\nline2", "!", 4));
        Assert.That(c.Question, Is.EqualTo("line1\nline2!"));
        Assert.That(c.Deadline, Is.EqualTo(5000));
        var q = h.Child("m_question");
        Assert.That(h.Get(q, "visible"), Is.EqualTo(true));
        Assert.That(h.Get(h.Child("m_answer"), "visible"), Is.EqualTo(false));
        Assert.That(TextOf(h, q, "questionText"), Is.EqualTo("line1\nline2!"));
        Assert.That(TextOf(h, q, "categoryText"), Is.EqualTo("cat"));
        Assert.That(c.CountDown.Remain, Is.EqualTo(4));
        Assert.That(sounds, Is.EqualTo(new[] { "Count04", CountDownTimer.NumberEffectSound }));
        now = 2500; c.Update();
        Assert.That(c.CountDown.Remain, Is.EqualTo(3), "a new second");
        now = 5000; c.Update();
        Assert.That(c.Deadline, Is.EqualTo(0), "the page is hidden at the deadline");
        Assert.That(c.CountDown.Remain, Is.EqualTo(0));
        Assert.That(rt.Errors, Is.Empty);
    }

    // uiquizdialog.cpp:171/119: the page's vfunc_13 is GotoAndPlay("show"/"hide") (asmovieclip.cpp:111). The "hide" label plays the
    // page out, and the movie's own last hide frame makes it invisible, so the page is gone some frames after the deadline.
    [Test, GameData]
    public void TheDeadlinePlaysThePageOut()
    {
        Setup();
        long now = 1000;
        var c = new QuizDialogController { TickMs = () => now, Sound = _ => { } };
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1920; p.StageH = 1200;
        var h = new UiHost(p, c, new UiModel(tables)) { ClientStageW = 1920, ClientStageH = 1200 };
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 3; i++) p.Tick();
        c.OnQuizPacket(new QuizQuestion("cat", "q", "", 4));
        var q = h.Child("m_question");
        for (int i = 0; i < 40; i++) p.Tick();
        Assert.That(h.Get(q, "visible"), Is.EqualTo(true), "the page stays up after its opening");
        now = 5000; c.Update();
        Assert.That(c.Deadline, Is.EqualTo(0));
        for (int i = 0; i < 40; i++) p.Tick();
        Assert.That(h.Get(q, "visible"), Is.EqualTo(false), "the hide label ran to its last frame");
        Assert.That(rt.Errors, Is.Empty);
    }

    [Test, GameData]
    public void TheCountdownWaitsForTheFifthSecond()
    {
        Setup();
        long now = 0;
        var sounds = new List<string>();
        var c = new QuizDialogController { TickMs = () => now, Sound = sounds.Add };
        Load(c);
        sounds.Clear();
        c.OnQuizPacket(new QuizQuestion("c", "q", "", 8));
        Assert.That(sounds, Is.Empty, "SetCount(5): a remain above it shows nothing");
        now = 3500; c.Update();
        Assert.That(c.CountDown.Remain, Is.EqualTo(5));
        Assert.That(sounds, Is.EqualTo(new[] { "Count05", CountDownTimer.NumberEffectSound }));
    }

    [Test, GameData]
    public void TheAnswerPageMarksCorrectAndIncorrect()
    {
        Setup();
        var c = new QuizDialogController();
        var (h, rt) = Load(c);
        c.OnQuizPacket(new QuizAnswer(true, "yes\\nno", 3));
        var a = h.Child("m_answer");
        Assert.That(h.Get(a, "visible"), Is.EqualTo(true));
        Assert.That(h.Get(h.Child("m_question"), "visible"), Is.EqualTo(false));
        Assert.That(TextOf(h, a, "answerText"), Is.EqualTo("yes\nno"));
        var mark = h.FindNamed("correctMark1", (AsDisplayObject)a);
        Assert.That(mark, Is.Not.Null);
        Assert.That(Rt.ToString(h.Get(mark, "currentLabel")), Is.EqualTo("correct"));
        c.OnQuizPacket(new QuizAnswer(false, "x", 3));
        Assert.That(Rt.ToString(h.Get(h.FindNamed("correctMark2", (AsDisplayObject)a), "currentLabel")), Is.EqualTo("incorrect"));
        Assert.That(rt.Errors, Is.Empty);
    }

    [Test, GameData]
    public void APacketWhileClosedOpensTheDialog()
    {
        var c = new QuizDialogController();
        int opened = 0;
        c.IsOpen = () => false;
        c.Open = () => opened++;
        c.OnQuizPacket(new QuizQuestion("c", "q", "", 1));
        Assert.That(opened, Is.EqualTo(1));
        Assert.That(c.Mode, Is.EqualTo(0));
    }

    [Test, GameData]
    public void TheWelcomeDialogStartsTheEvent()
    {
        Setup();
        var sent = new List<UgcOxRequest>();
        var c = new QuizOxWelcomeDialogController { Send = sent.Add };
        var (h, rt) = Load(c);
        Assert.That(h.Entity, Is.Not.Null);
        c.SetHost(true);
        Assert.That(c.OnCallback("OnClickStart", new object[] { 1 }), Is.True);
        Assert.That(sent.Select(s => s.Sub), Is.EqualTo(new[] { UgcOxRequest.SubStart }));
        Assert.That(rt.Errors, Is.Empty);
    }

    [Test, GameData]
    public void TheSelectDialogSendsTheAnswer()
    {
        Setup();
        var sent = new List<UgcOxRequest>();
        var c = new QuizOxSelectDialogController { Send = sent.Add };
        var (h, rt) = Load(c);
        Assert.That(h.Entity, Is.Not.Null);
        Assert.That(c.OnCallback("OnClickAnswer", new object[] { 1 }), Is.True);
        Assert.That(sent.Single(), Is.EqualTo(new UgcOxAnswer(1)));
        Assert.That(rt.Errors, Is.Empty);
    }

    [Test, GameData]
    public void TheHostDialogSubmitsTrimmedQuestionsAndFinishes()
    {
        Setup();
        var sent = new List<UgcOxRequest>();
        var notices = new List<string>();
        var boxes = new List<Action<int>>();
        var c = new QuizHostDialogController { Send = sent.Add, ChatNotice = notices.Add, ConfirmBox = (_, cb) => boxes.Add(cb) };
        var (h, rt) = Load(c);
        Assert.That(h.Entity, Is.Not.Null);
        c.OnCallback("OnQuestionSubmit", new object[] { "  " });
        Assert.That(sent, Is.Empty, "an empty question sends nothing");
        c.OnCallback("OnQuestionSubmit", new object[] { " hi " });
        Assert.That(sent.Single(), Is.EqualTo(new UgcOxQuestion("hi")));
        sent.Clear();
        c.OnCallback("OnFinishEvent", Array.Empty<object>());
        Assert.That(notices, Has.Count.EqualTo(1), "round 1: the notice");
        Assert.That(boxes, Is.Empty);
        c.SetRound(2);
        c.OnCallback("OnFinishEvent", Array.Empty<object>());
        Assert.That(boxes, Has.Count.EqualTo(1));
        boxes[0](1);
        Assert.That(sent, Is.Empty, "only OK sends");
        boxes[0](0);
        Assert.That(sent.Single().Sub, Is.EqualTo(UgcOxRequest.SubFinish));
        c.EnableSubmit(false);
        c.EnableFinish(true);
        Assert.That(rt.Errors, Is.Empty);
    }

    [Test, GameData]
    public void TheCreateDialogFillsTheFeesAndCreates()
    {
        Setup();
        var sent = new List<UgcOxRequest>();
        var c = new QuizOxCreateDialogController { Send = sent.Add };
        c.SetFees(new[] { 100, 500 });
        var (h, rt) = Load(c);
        Assert.That(h.Entity, Is.Not.Null);
        Assert.That(h.Child("m_dropdownEntryFee"), Is.Not.Null);
        Assert.That(Rt.ToString(h.Get(h.Child("m_textHostFee"), "text")), Is.EqualTo("100"));
        c.OnCallback("OnCreate", new object[] { 500, 2, 3 });
        Assert.That(sent.Single(), Is.EqualTo(new UgcOxCreateRequest(500, 2, 3)));
        Assert.That(c.OnCallback("OnCancel", Array.Empty<object>()), Is.True);
        Assert.That(rt.Errors, Is.Empty);
    }

    [Test, GameData]
    public void TheQuizButtonsPromoteAndCreate()
    {
        Setup();
        var sent = new List<UgcOxRequest>();
        var notices = new List<string>();
        bool shutdown = false;
        var c = new OxQuizDialogController { Send = sent.Add, SystemNotice = notices.Add, CreateShutdown = () => shutdown };
        var (h, rt) = Load(c);
        Assert.That(h.Has(h.Entity, "setQuizPromoteCooltime"), Is.True);
        c.OnCallback("OnQuizPromote", Array.Empty<object>());
        c.OnCallback("OnQuizCreate", Array.Empty<object>());
        Assert.That(sent.Select(s => s.Sub), Is.EqualTo(new[] { UgcOxRequest.SubPromote, UgcOxRequest.SubRequestCreate }));
        shutdown = true;
        c.OnCallback("OnQuizPromote", Array.Empty<object>());
        Assert.That(sent, Has.Count.EqualTo(2));
        Assert.That(notices, Has.Count.EqualTo(1));
        c.UpdatePromoteState(new UgcOxPromoteState(1, 30000, 5, 60000));
        Assert.That(rt.Errors, Is.Empty);
    }

    [Test, GameData]
    public void UgcOxHostQuickSlotsApplyAndReleaseWithKeyTableMode7()
    {
        Setup();
        var t = new ServerKeyTable();
        t.Apply(new Maple2.PacketLib.Tools.ByteReader(ServerKeyTable.Write(0, false, Array.Empty<KeyBinding>(), 0,
            new IReadOnlyList<(int, QuickSlotEntry)>[] { new[] { (3, new QuickSlotEntry(10500001, 0, 0)) } })));
        var m = new UiModel(tables) { HasLocalPlayer = true, ServerKeys = t };
        var sent = new List<Ms2.Net.Wire.IOutPacket>();
        var modes = new List<bool>();
        var info = new MainPlayerInfoController { Send = sent.Add };
        info.SkillSetModeChanged += modes.Add;
        var (rt, p) = src.Open(info.Movie, x => x.Budget = 40_000_000);
        p.StageW = 1280; p.StageH = 720;
        var h = new UiHost(p, info, m);
        Assert.That(h.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 30; i++) p.Tick();

        // FUN_140e00fd0 (unit_140dfef30_ugcoxevent.cpp:657-674) -> CKeyTable::ApplyItemListToQuickSlots (keytable.cpp:1836-1870)
        info.ApplyItemListToQuickSlots(QuizHostDialogController.HostQuickSlotItems);
        Assert.That((t.Locked, m.Keys.Locked), Is.EqualTo((true, true)));
        Assert.That(modes, Is.EqualTo(new[] { true }));
        for (int s = 0; s < 8; s++)
            Assert.That(info.ShownEntry(s), Is.EqualTo(default(QuickSlotEntry)), $"slot {s} cleared");
        int[] expected = { 0x1c9c703, 0x1c9c704, 0x1c9c705, 0x1c9c706, 0x1c9c707 };
        for (int k = 0; k < expected.Length; k++)
        {
            Assert.That(info.ShownEntry(8 + k), Is.EqualTo(new QuickSlotEntry(0, expected[k], 0)), $"slot {8 + k}");
            Assert.That(t.Entry(0, 8 + k), Is.EqualTo(new QuickSlotEntry(0, expected[k], 0)), $"page entry {8 + k}");
        }

        // SendKeyTableMode7 (keytable.cpp:2021-2034): unlocks, clears slots, sends KeyTableUnlockRequest
        info.ReleaseSkillSet();
        Assert.That((t.Locked, m.Keys.Locked), Is.EqualTo((false, false)));
        Assert.That(modes, Is.EqualTo(new[] { true, false }));
        Assert.That(info.ShownEntry(8), Is.EqualTo(default(QuickSlotEntry)));
        Assert.That(sent, Is.EqualTo(new Ms2.Net.Wire.IOutPacket[] { new KeyTableUnlockRequest() }));

        // the server's mode 7 pages are read again once unlocked (keytable.cpp:355-356) and fill the quick slots
        t.Apply(new Maple2.PacketLib.Tools.ByteReader(ServerKeyTable.Write(7, false, null, 0,
            new IReadOnlyList<(int, QuickSlotEntry)>[] { new[] { (3, new QuickSlotEntry(10500001, 0, 0)) } })));
        info.OnKeyTable();
        Assert.That(info.ShownEntry(3), Is.EqualTo(new QuickSlotEntry(10500001, 0, 0)), "the hotbar is back after the host's release");
        Assert.That(rt.Errors, Is.Empty);
    }

    [Test]
    public void AHostsLockedKeyTableIsLiftedWhenTheMyPcGoesWithNoSkillSet()
    {
        // the host leaves the field or logs out with the item list still applied: the new MyPC's CSkillSystem::Init applies
        // no set, so CKeyTable::SendKeyTableMode7 (keytable.cpp:2021-2034) unlocks; the next mode 7 pages are read again
        var page = new IReadOnlyList<(int, QuickSlotEntry)>[] { new[] { (3, new QuickSlotEntry(10500001, 0, 0)) } };
        var keys = new ServerKeyTable();
        keys.Apply(new Maple2.PacketLib.Tools.ByteReader(ServerKeyTable.Write(0, false, Array.Empty<KeyBinding>(), 0, page)));
        keys.Locked = true;                                    // ApplyItemListToQuickSlots (keytable.cpp:1836-1870)
        keys.ClearPages();
        var sets = new Ms2.Ui.Skills.SkillSetList();
        int applied = 0;

        sets.Drop(Ms2.Ui.Skills.SkillSetTable.Load(System.Xml.Linq.XDocument.Parse("<ms2/>"), _ => true), keys, () => applied++);
        Assert.That((keys.Locked, applied), Is.EqualTo((false, 1)));
        keys.Apply(new Maple2.PacketLib.Tools.ByteReader(ServerKeyTable.Write(7, false, null, 0, page)));
        Assert.That(keys.Entry(0, 3).SkillId, Is.EqualTo(10500001), "the next field's pages fill the quick slots");
    }
}
