using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Quest;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The massive event entrance notice (UIGlobalPortalDialog, uiglobalportaldialog.cpp) run by its movie: the GlobalPortal
/// packet's modes, the delayed open and its gates, the texts and buttons, and the enter send (needs MS2_DATA).</summary>
[DataFixture]
public class GlobalPortalDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    sealed class Rig
    {
        public GlobalPortalController C;
        public UiHost H;
        public Runtime RT;
        public Player P;
        public uint Now = 50_000;
        public int? Level = 30;
        public int MinLevel;
        public int Scene = GlobalPortalController.GameSceneId;
        public bool Open;
        public int Opens;
        public readonly List<IOutPacket> Sent = new();
        public readonly List<(string Text, int Type, bool Log)> Notices = new();
        public readonly List<string> Sounds = new();
    }

    static Rig New()
    {
        var d = DataSets.Dir();
        if (packs == null)
        {
            packs = TestData.Packs(d);
            src = TestData.Movies(packs);
            tables = GameTables.Shared(packs, "en");
        }
        var g = new Rig();
        g.C = new GlobalPortalController
        {
            Tables = tables,
            NowMs = () => g.Now,
            RetryDelay = () => 4000,
            PlayerLevel = () => g.Level,
            MinLevel = () => g.MinLevel,
            SceneId = () => g.Scene,
            IsOpen = () => g.Open,
            OpenRequested = () => g.Opens++,
            Send = g.Sent.Add,
            Notice = (t, ty, l) => g.Notices.Add((t, ty, l)),
            PlaySound = g.Sounds.Add,
        };
        return g;
    }

    static void Load(Rig g)
    {
        var (rt, p) = src.Open(g.C.Movie, r => r.Budget = 20_000_000);
        p.StageW = 1920; p.StageH = 1080;
        g.RT = rt; g.P = p;
        g.H = new UiHost(p, g.C, new UiModel(tables));
        g.Open = true;
        Assert.That(g.H.Load(), Is.True, g.C.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 5; i++) p.Tick();
    }

    static GlobalPortalPacket.Notice Notice(int id, int param, string c1, string c2, string c3) =>
        new(id, param, "s_massive_event_message", "System_Quiz_Global_Portal", c1, c2, c3);

    [Test]
    [GameData]
    public void ANoticeOpensTheDialogAfterItsDelayOnlyInTheGameScene()
    {
        var g = New();
        g.C.OnPacket(Notice(0x13885, 0x2c, "s_massive_event_name_blood_mine", "", ""));
        Assert.That(g.C.RetryTime, Is.EqualTo(54_000u), "now + the random delay");
        Assert.That(g.C.Text, Is.EqualTo(tables.Common("s_massive_event_message")), "the key's common string");
        g.Now += 3999;
        g.C.Update();
        Assert.That(g.Opens, Is.Zero, "before the time");
        g.Now += 1;
        g.Level = null;
        g.C.Update();
        Assert.That((g.Opens, g.C.RetryTime), Is.EqualTo((0, 54_000u)), "no local player: it waits");
        g.Level = 30;
        g.C.Update();
        Assert.That((g.Opens, g.C.RetryTime), Is.EqualTo((1, 0u)), "opened once, disarmed");
        g.C.Update();
        Assert.That(g.Opens, Is.EqualTo(1));

        g.C.OnPacket(Notice(0x13886, 1, "s_massive_event_name_blood_mine", "", ""));
        g.Scene = 0x6200001;
        g.Now += 10_000;
        g.C.Update();
        Assert.That((g.Opens, g.C.RetryTime), Is.EqualTo((1, 0u)), "another scene: disarmed, not opened");
    }

    [Test]
    [GameData]
    public void AnEventThatEndsBeforeItsNoticeCameShowsNone()
    {
        var g = New();
        g.C.OnPacket(Notice(5, 6, "s_massive_event_name_blood_mine", "", ""));
        g.Now += 1000;
        g.C.OnPacket(new GlobalPortalPacket.End());
        g.Now += 20_000;
        g.C.Update();
        Assert.That((g.Opens, g.C.RetryTime), Is.EqualTo((0, 0u)));
        g.C.OnPacket(Notice(5, 6, "s_massive_event_name_blood_mine", "", ""));
        g.Now += 4000;
        g.C.Update();
        Assert.That(g.Opens, Is.EqualTo(1), "the next one comes as usual");
    }

    [Test]
    [GameData]
    public void ALevelUnderTheMinimumDisarmsTheOpen()
    {
        var g = New();
        g.MinLevel = 40;
        g.C.OnPacket(Notice(5, 6, "s_massive_event_name_blood_mine", "", ""));
        g.Now += 5000;
        g.C.Update();
        Assert.That((g.Opens, g.C.RetryTime), Is.EqualTo((0, 0u)));
        g.MinLevel = 0;
        g.C.OnPacket(Notice(5, 7, "s_massive_event_name_blood_mine", "", ""));
        g.Now += 5000;
        g.C.Update();
        Assert.That(g.Opens, Is.EqualTo(1), "0 is no limit");
    }

    [Test]
    [GameData]
    public void TheLoadShowsTheTextAndOneButtonPerCaptionAndAnEnterSendsTheEventAndButton()
    {
        var g = New();
        g.C.OnPacket(Notice(0x13885, 0x2c, "s_massive_event_name_blood_mine", "", "s_massive_event_name_crazy_runner"));
        Load(g);
        var text = g.H.Child("textField", g.H.Child("m_text"));
        Assert.That(g.H.Get(text, "text"), Is.EqualTo(tables.Common("s_massive_event_message")));
        string Label(string caption) => ClientFormat.Format(tables.Common("s_massive_event_enter_button") ?? "", tables.Common(caption) ?? "");
        Assert.That(g.C.ButtonLabels, Is.EqualTo(new[] { Label("s_massive_event_name_blood_mine"), "", Label("s_massive_event_name_crazy_runner") }));
        Assert.That(g.H.Get(g.H.Child("m_enterButton1"), "visible"), Is.EqualTo(true));
        Assert.That(g.H.Get(g.H.Child("m_enterButton2"), "visible"), Is.EqualTo(false));
        Assert.That(g.H.Get(g.H.Child("m_enterButton3"), "visible"), Is.EqualTo(true));
        Assert.That(g.H.Get(g.H.Child("m_enterButton3"), "label"), Is.EqualTo(g.C.ButtonLabels[2]));
        Assert.That(g.Sounds, Is.EqualTo(new[] { "System_Quiz_Global_Portal" }));
        g.C.ClickEnter(2);
        Assert.That(g.Sent, Is.EqualTo(new IOutPacket[] { new GlobalPortalEnter(0x13885, 2) }));
        for (int i = 0; i < 10; i++) g.P.Tick();
        Assert.That(g.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void NoCaptionClosesTheDialogAndMode1ClosesAnOpenOne()
    {
        var g = New();
        g.C.OnPacket(Notice(9, 9, "", "", ""));
        Load(g);
        Assert.That(g.Sounds, Is.Empty, "the close comes before the sound");
        for (int i = 0; i < 120 && !g.C.IsClosed; i++) g.P.Tick();
        Assert.That(g.C.IsClosed, Is.True);

        var h = New();
        h.C.OnPacket(Notice(9, 9, "s_massive_event_name_blood_mine", "", ""));
        Load(h);
        h.C.OnPacket(new GlobalPortalPacket.End());
        Assert.That(h.C.EventId, Is.Zero);
        for (int i = 0; i < 120 && !h.C.IsClosed; i++) h.P.Tick();
        Assert.That(h.C.IsClosed, Is.True);
    }

    [Test]
    [GameData]
    public void Modes3And4AreTheDeadAndLevelLimitNotices()
    {
        var g = New();
        g.C.OnPacket(new GlobalPortalPacket.Other(3));
        g.C.OnPacket(new GlobalPortalPacket.Other(4));
        g.C.OnPacket(new GlobalPortalPacket.Other(2));
        Assert.That(g.Notices, Is.EqualTo(new[]
        {
            (tables.Common("s_massive_event_error_cant_enter_dead"), 1, true),
            (tables.Common("s_massive_event_error_cant_enter_level_limit"), 1, true),
        }));
        Assert.That(g.Opens, Is.Zero);
    }

    // ---- drawn by the engine

    static NativeGlobalPortal LoadNative(Rig g)
    {
        NativeGlobalPortal.NewHost(g.C);
        g.P = g.C.PartHost.Player;
        (g.P.StageW, g.P.StageH) = (1920, 1080);
        g.H = new UiHost(g.P, g.C, new UiModel(tables));
        g.Open = true;
        Assert.That(g.H.Load(), Is.True);
        g.C.LayoutAndClear(1920, 1080);
        return g.C.Native;
    }

    static void Stand(Rig g)
    {
        for (int i = 0; i < 40; i++) { g.Now += 17; g.C.Native.Step(); }
        Assert.That(g.C.Native.Frame, Is.EqualTo(NativeGlobalPortal.Stands));
    }

    static (double X, double Y) Middle(NativeGlobalPortal n, NativeGlobalPortal.Spot spot)
    {
        var b = n.Box(spot);
        return n.Root.LocalToGlobal(b.X + b.W / 2, b.Y + b.H / 2);
    }

    static void Click(Rig g, NativeGlobalPortal.Spot spot)
    {
        var (x, y) = Middle(g.C.Native, spot);
        g.P.Click(x, y);
    }

    [Test]
    [GameData]
    public void TheDrawnNoticeSaysWhatTheMovieSaysAndAnEntryAsksOnce([Values] bool phone)
    {
        var g = New();
        g.C.OnPacket(Notice(0x13885, 0x2c, "s_massive_event_name_blood_mine", "", "s_massive_event_name_crazy_runner"));
        var n = LoadNative(g);
        n.Phone = phone;
        Assert.That(n.Text, Is.EqualTo(tables.Common("s_massive_event_message")));
        Assert.That((n.Label(0), n.Label(1), n.Label(2)), Is.EqualTo((g.C.ButtonLabels[0], "", g.C.ButtonLabels[2])));
        Assert.That((n.Has(NativeGlobalPortal.Spot.First), n.Has(NativeGlobalPortal.Spot.Second), n.Has(NativeGlobalPortal.Spot.Third)), Is.EqualTo((true, false, true)));
        Assert.That(g.Sounds, Is.EqualTo(new[] { "System_Quiz_Global_Portal" }));

        Click(g, NativeGlobalPortal.Spot.Third);
        Assert.That(g.Sent, Is.Empty, "nothing is to be seen yet");
        Stand(g);
        Click(g, NativeGlobalPortal.Spot.Third);
        Click(g, NativeGlobalPortal.Spot.Third);
        Click(g, NativeGlobalPortal.Spot.First);
        Assert.That(g.Sent, Is.EqualTo(new IOutPacket[] { new GlobalPortalEnter(0x13885, 2) }), "one request, however often it is pressed");
        g.Now += NativeGlobalPortal.EntryPause;
        Click(g, NativeGlobalPortal.Spot.First);
        Assert.That(g.Sent, Has.Count.EqualTo(2), "a refused one can be asked again");
        Click(g, NativeGlobalPortal.Spot.Close);
        for (int i = 0; i < 120 && !g.C.IsClosed; i++) g.P.Tick();
        Assert.That(g.C.IsClosed, Is.True, "it closes though no answer came");
        Assert.That(g.Sent, Has.Count.EqualTo(2));
    }

    [Test]
    [GameData]
    public void APressIsNoClickWhenItIsLetGoOnAnotherEntry()
    {
        var g = New();
        g.C.OnPacket(Notice(5, 5, "s_massive_event_name_blood_mine", "s_massive_event_name_crazy_runner", ""));
        LoadNative(g);
        Stand(g);
        var (x, y) = Middle(g.C.Native, NativeGlobalPortal.Spot.First);
        g.P.MouseMove(x, y);
        g.P.MouseButton(true);
        (x, y) = Middle(g.C.Native, NativeGlobalPortal.Spot.Second);
        g.P.MouseMove(x, y);
        g.P.MouseButton(false);
        Assert.That(g.Sent, Is.Empty);
    }

    /// <summary>The client shows a button whose name the tables lack, without a word on it.</summary>
    [Test]
    [GameData]
    public void AnEntryWhoseNameIsNotInTheTablesCanStillBePressed()
    {
        var g = New();
        g.C.OnPacket(Notice(5, 5, "no_such_name", "", ""));
        var n = LoadNative(g);
        Stand(g);
        Assert.That(n.Has(NativeGlobalPortal.Spot.First), Is.True);
        Click(g, NativeGlobalPortal.Spot.First);
        Assert.That(g.Sent, Has.Count.EqualTo(1));
    }

    [Test]
    [GameData]
    public void ANoticeWhileItStandsChangesItInPlaceAndTheSwitchOfTheOptionMakesNoSound()
    {
        var g = New();
        g.C.OnPacket(Notice(5, 5, "s_massive_event_name_blood_mine", "", ""));
        LoadNative(g);
        Stand(g);
        g.C.OnPacket(Notice(6, 5, "", "s_massive_event_name_crazy_runner", ""));
        g.Now += 5000;
        g.C.Update();
        var n = g.C.Native;
        Assert.That((n.Has(NativeGlobalPortal.Spot.First), n.Has(NativeGlobalPortal.Spot.Second), n.Frame), Is.EqualTo((false, true, NativeGlobalPortal.Stands)));
        Click(g, NativeGlobalPortal.Spot.Second);
        Assert.That(g.Sent, Is.EqualTo(new IOutPacket[] { new GlobalPortalEnter(6, 1) }));
        Assert.That(g.Sounds, Has.Count.EqualTo(2));
        g.C.KeepNotice();
        LoadNative(g);
        Assert.That(g.C.Native.Label(1), Is.EqualTo(g.C.ButtonLabels[1]));
        Assert.That(g.Sounds, Has.Count.EqualTo(2), "it was heard before");
    }

    /// <summary>All of a phone's card is in the card, large enough for a finger, and nothing lies on something else.</summary>
    [Test]
    [GameData]
    public void ThePartsOfAPhonesCardStandApart([Range(1, 7)] int which)
    {
        var g = New();
        string Name(int i) => (which & 1 << i) != 0 ? "s_massive_event_name_blood_mine" : "";
        g.C.OnPacket(Notice(5, 5, Name(0), Name(1), Name(2)));
        var n = LoadNative(g);
        n.Phone = true;
        var card = n.PhoneBox;
        var all = Enum.GetValues<NativeGlobalPortal.Spot>().Where(n.Has).ToList();
        foreach (var spot in all)
        {
            var b = n.Box(spot);
            Assert.That(b.W >= NativeGlobalPortal.EntryH && b.H >= NativeGlobalPortal.EntryH, $"{spot} {b}");
            Assert.That(b.X >= 0 && b.Y >= 0 && b.X + b.W <= card.W && b.Y + b.H <= card.H, $"{spot} {b} in {card}");
            foreach (var other in all.Where(o => o > spot).Select(n.Box))
                Assert.That(b.X + b.W <= other.X || other.X + other.W <= b.X || b.Y + b.H <= other.Y || other.Y + other.H <= b.Y, $"{spot} {b} and {other}");
        }
        Assert.That(card.H, Is.LessThan(NativeSystemText.StageH / 3.0));
    }
}
