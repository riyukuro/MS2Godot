using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>UIHomePasswordDialog (uihomepassworddialog.cpp) and UIHomeSummonDialog (unit_141299650) on their movies (needs MS2_DATA).</summary>
[DataFixture]
public class HomeAccessDialogTests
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
        tables ??= GameTables.Shared(packs, "en");
    }

    static (Runtime, Player) Load(UiController c)
    {
        Setup();
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, new UiModel(tables));
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors) + " missing: " + string.Join("; ", rt.Missing.Keys));
        for (int i = 0; i < 5; i++) p.Tick();
        return (rt, p);
    }

    const long Now = 1_800_000_000;
    static ResponseCubeHomeInfo Info(long expiry) => new(1, 2, 0, 0, "", 5, expiry, 1, 1);

    sealed class Pw
    {
        public readonly List<IOutPacket> Sent = new();
        public readonly List<int> Commons = new();
        public readonly List<(string Text, int Type, string Tag)> Boxes = new();
        public int Nexts;
        public HomePasswordDialogController C;
        public Runtime Rt;
        public Player P;

        public Pw(ResponseCubeHomeInfo info)
        {
            C = new HomePasswordDialogController
            {
                OwnInfo = () => info,
                ServerTime = () => Now,
                Common = id => "c" + id.ToString("x") + " {0}-{1}-{2} {3}:{4}",
                Send = Sent.Add,
                ShowCommon = Commons.Add,
                ShowMessage = (t, type, _, tag) => Boxes.Add((t, type, tag)),
                NextBox = () => Nexts++,
            };
            C.SetPassword("cube_9");
            (Rt, P) = Load(C);
        }

        public string State => Ms2.Avm2.Rt.ToString(C.Host.Get(C.Host.Child("m_stateText"), "text"));
        public void Input(string text)
        {
            C.Host.Set(C.Host.Child("m_input"), "text", text);
            C.Host.Set(C.Host.Get(C.Host.Child("m_input"), "textField"), "text", text);
            P.Tick();
        }
        /// <summary>A MouseEvent.CLICK on the button, which the movie's listeners take.</summary>
        public void Click(string n) => C.Host.Invoke(C.Host.Child(n), "dispatchEvent",
            C.Host.RT.Construct(C.Host.RT.GetClass("flash.events.MouseEvent"), new object[] { "click" }));
        public void ClickTick(string n) { Click(n); P.Tick(); }
        public bool StopVisible => Ms2.Avm2.Rt.ToBoolean(C.Host.Get(C.Host.Child("m_stop"), "visible"));
    }

    [Test]
    [GameData]
    public void ARunningPasswordShowsItsExpiryAndTheStopButton()
    {
        long expiry = Now + 3600;
        var t = MsTime.LocalTm(expiry);
        var w = new Pw(Info(expiry));
        Assert.That(w.State, Is.EqualTo($"cb08 {t.Year}-{t.Month}-{t.Day} {t.Hour}:{t.Minute}"));
        Assert.That(w.StopVisible, Is.True);
    }

    [Test]
    [GameData]
    public void NoPasswordShowsTheUnsetLineWithoutStop()
    {
        var w = new Pw(Info(Now - 1));
        Assert.That(w.State, Is.EqualTo("cb09 {0}-{1}-{2} {3}:{4}"));
        Assert.That(w.StopVisible, Is.False);
    }

    [Test]
    [GameData]
    public void TheMovieButtonsReachTheirCallbacks()
    {
        var w = new Pw(Info(Now + 60));
        w.Input("12345");
        w.ClickTick("m_confirm");
        Assert.That((w.Commons, w.Sent.Count), Is.EqualTo((new List<int> { 0xb0a }, 0)));
        w.ClickTick("m_stop");
        Assert.That(w.Boxes.Select(b => (b.Type, b.Tag)), Is.EqualTo(new[] { (1, HomePasswordDialogController.StopTag) }));
        w.ClickTick("m_close");
        Assert.That(w.Sent, Is.EqualTo(new IOutPacket[] { new HomePasswordCloseRequest("cube_9") }));
        Assert.That(w.Rt.Missing.Keys.Where(k => k.Contains("HomePassword")), Is.Empty);

        // m_confirm's ButtonDelayTimer drops a second click inside its delay, so the six digits go on a new window
        var six = new Pw(Info(Now + 60));
        six.Input("123456");
        six.ClickTick("m_confirm");
        Assert.That(six.Sent, Is.EqualTo(new IOutPacket[] { new HomePasswordRequest(1, "123456") }));
        Assert.That(six.C.Host.Unhandled, Is.Empty);
    }

    [Test]
    [GameData]
    public void StopAsksOnlyWhileAPasswordRunsAndYesClearsIt()
    {
        var off = new Pw(Info(Now));
        Assert.That(off.C.OnCallback("OnStop", []), Is.True);
        Assert.That(off.Boxes, Is.Empty);

        var on = new Pw(Info(Now + 60));
        Assert.That(on.C.OnMessageBox(null, 1, HomePasswordDialogController.StopTag), Is.False);
        Assert.That(on.C.OnMessageBox(null, 0, HomePasswordDialogController.StopTag), Is.True);
        Assert.That(on.Sent, Is.EqualTo(new IOutPacket[] { new HomePasswordRequest(0, "") }));
        Assert.That(on.Nexts, Is.EqualTo(2));
    }

    [Test]
    [GameData]
    public void NoHomeInfoSendsNothing()
    {
        var w = new Pw(null);
        w.C.OnCallback("OnConfirm", ["123456", false]);
        Assert.That(w.Sent, Is.Empty);
    }

    sealed class Sm
    {
        public readonly List<IOutPacket> Sent = new();
        public readonly List<(bool, int)> Keys = new();
        public HomeSummonDialogController C;
        public int Unloads;
        public Player P;
        public Sm()
        {
            C = new HomeSummonDialogController { Send = Sent.Add, MoveKeys = (r, id) => Keys.Add((r, id)) };
            C.SetName("cube_7");
            C.Unloaded += () => Unloads++;
            (_, P) = Load(C);
        }
        public void Finish() { for (int i = 0; i < 120 && !C.IsClosed; i++) P.Tick(); }
        public void Type(string s) => C.Host.Set(C.Host.Child("m_textInput"), "text", s);
        public string Text => Ms2.Avm2.Rt.ToString(C.Host.Get(C.Host.Child("m_textInput"), "text"));
    }

    [Test]
    [GameData]
    public void SummonHoldsTheMoveKeysAndSendsANameOfTwoOrMore()
    {
        var w = new Sm();
        Assert.That(w.Keys, Is.EqualTo(new[] { (false, HomeSummonDialogController.UiId) }));
        w.Type("M");
        w.C.Summon();
        Assert.That((w.Sent.Count, w.Text), Is.EqualTo((0, "")));
        w.Type("Mira");
        Assert.That(w.C.EnterKey(), Is.False);
        Assert.That(w.Sent, Is.EqualTo(new IOutPacket[] { new HomeSummonRequest("cube_7", "Mira") }));
        w.Finish();
        Assert.That(w.Unloads, Is.EqualTo(1));
        Assert.That(w.Keys.Last(), Is.EqualTo((true, HomeSummonDialogController.UiId)));
    }

    [Test]
    [GameData]
    public void SummonEscapeClosesWithoutSending()
    {
        var w = new Sm();
        w.Type("Mira");
        Assert.That(w.C.EscapeKey(), Is.True);
        Assert.That(w.Sent, Is.Empty);
        w.Finish();
        Assert.That(w.Unloads, Is.EqualTo(1));
    }
}
