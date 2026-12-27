using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using Ms2.Ui.Touch;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The bars of special fights drawn by the engine: the movie and the engine's part get the same values in the same frames and show the
/// same fills, texts, colours and turning numbers in each of them; a fight makes no garbage.
/// </summary>
[DataFixture]
public class NativeFightBarTests
{
    const double Frame = 1000.0 / 60 + .001;

    static UiHost Host(UiController c, INativeWindowHost part, Ms2.Formats.Options.WindowAnimationMode mode = default)
    {
        var packs = TestData.Packs(DataSets.Dir());
        var model = new UiModel(GameTables.Shared(packs, "en")) { WindowAnimation = () => mode };
        Player p;
        if (part != null) p = part.Player;
        else
        {
            (_, p) = TestData.Movies(packs).Open(c.Movie, r => r.Budget = 40_000_000, c.Libraries);
            (p.StageW, p.StageH) = (1920, 1080);
        }
        var h = new UiHost(p, c, model);
        h.Load();
        return h;
    }

    static AsObject Of(UiHost h, params string[] way) => way.Aggregate((AsObject)h.Entity, (o, name) => (AsObject)h.Get(o, name));
    static double Number(UiHost h, object o, string what) => Rt.ToNumber(h.Get(o, what));
    static int FrameOf(UiHost h, object o) => Rt.ToInt32(h.Get(o, "currentFrame"));

    /// <summary>The plate takes the mouse as the movie's does.</summary>
    static void SameHits(UiHost movie, UiHost ours, double width, double height)
    {
        for (double y = -3; y < height + 6; y += 5)
            for (double x = -3; x < width + 6; x += 13)
            {
                bool Hit(UiHost h)
                {
                    var e = (AsDisplayObject)h.Entity;
                    return WindowTargets.TargetAt(h.Player, e, e.x + x, e.y + y) != null;
                }
                Assert.That(Hit(ours), Is.EqualTo(Hit(movie)), $"at {x}, {y}");
            }
    }

    // ---- the gauge

    [Test, GameData]
    public void TheGaugeRunsAsTheMovies([Values("", "The title")] string title)
    {
        var rigs = new[] { false, true }.Select(native =>
        {
            var c = new ShadowExpeditionBossBarController();
            c.SetCurMax(500, 1000);
            c.SetTitle(title);
            return (C: c, H: Host(c, native ? NativeScoreGauge.NewHost(c) : null));
        }).ToArray();
        var part = rigs[1].C.Native;
        var clip = rigs[0].C.Gauge;
        string Text(string name) => Rt.ToString(rigs[0].H.Get(rigs[0].H.Get(clip, name), "text"));
        void Run(int frames, string when)
        {
            for (int i = 0; i < frames; i++)
            {
                foreach (var r in rigs) r.H.Player.Tick();
                part.Step(Frame);
                var mask = rigs[0].H.Get(rigs[0].H.Get(clip, "m_gauge"), "m_mask");
                Assert.That(Math.Max(1, 268 * part.Fill.Front), Is.EqualTo(Math.Min(268, Number(rigs[0].H, mask, "width"))).Within(part.Fill.Runs ? 3.5 : .4), $"{when}, frame {i}");    // the movie rounds its width in each frame
            }
            Assert.That(part.Percent, Is.EqualTo(Text("m_progressText")), when);
        }
        Run(30, "the first");
        if (title.Length > 0) Assert.That(part.Title, Is.EqualTo(Text("m_title")));
        foreach (int cur in new[] { 300, 900, 890, 0, 1200, 700 })
        {
            foreach (var r in rigs) { r.C.SetCur(cur); r.C.Refresh(); }
            Run(cur == 900 ? 3 : 20, cur + " of 1000");     // one change comes while the last one still runs
        }
        SameHits(rigs[0].H, rigs[1].H, NativeScoreGauge.Width, NativeScoreGauge.Height);
    }

    /// <summary>A field game that names itself anew while its gauge is open: the movie writes the title at every refresh, but keeps the
    /// plate it was loaded with.</summary>
    [Test, GameData]
    public void TheGaugeTakesANewTitle([Values("", "The title")] string title)
    {
        var c = new ShadowExpeditionBossBarController();
        c.SetCurMax(500, 1000);
        c.SetTitle(title);
        Host(c, NativeScoreGauge.NewHost(c));
        var part = c.Native;
        part.TakeMarks();
        c.Refresh();
        Assert.That(part.TakeMarks(), Is.EqualTo(NativeScoreGauge.Marks.None), "nothing new");
        c.SetTitle("Another");
        c.Refresh();
        Assert.That((part.Title, part.Titled), Is.EqualTo(("Another", title.Length > 0)));
        Assert.That(part.TakeMarks(), Is.EqualTo(title.Length > 0 ? NativeScoreGauge.Marks.Texts : NativeScoreGauge.Marks.None));
    }

    static UiController Bar(bool duel) => duel ? new NpcDuelHpBarController { NowMs = () => 0 } : new ShadowExpeditionBossBarController();
    static NativePartHost Drawn(UiController c) => c is NpcDuelHpBarController d ? NativeDuelBar.NewHost(d) : NativeScoreGauge.NewHost((ShadowExpeditionBossBarController)c);

    static string Stand(UiHost h)
    {
        var e = (AsDisplayObject)h.Entity;
        return FormattableString.Invariant($"{e.x:0.#},{e.y:0.#} x{e.scaleX:0.##} y{e.scaleY:0.##} a{e.alpha:0.##} {e.visible}");
    }

    /// <summary>A bar that opens and closes: where it stands, how large and how clear it is in each frame, and the frame it is gone in;
    /// also one closed while it opens.</summary>
    [Test, GameData]
    public void ABarOpensAndClosesAsItsMovie([Values] bool duel, [Values] Ms2.Formats.Options.WindowAnimationMode mode, [Values(0, 1, 5, 12, 40)] int openFor)
    {
        List<string> Motion(bool native)
        {
            var c = Bar(duel);
            int gone = 0;
            c.Unloaded += () => gone++;
            var h = Host(c, native ? Drawn(c) : null, mode);
            var seen = new List<string> { "open " + Stand(h) };
            for (int i = 0; i < openFor; i++) { h.Player.Tick(); seen.Add("open " + Stand(h)); }
            c.Close();
            for (int i = 0; i < 40 && gone == 0; i++) { h.Player.Tick(); seen.Add("close " + Stand(h)); }
            for (int i = 0; i < 20; i++) h.Player.Tick();
            seen.Add($"gone {gone} closed {c.IsClosed}");
            return seen;
        }
        var movie = Motion(false);
        Assert.That(movie[^1], Is.EqualTo("gone 1 closed True"));
        Assert.That(Motion(true), Is.EqualTo(movie));
    }

    /// <summary>Closed at once in the middle of its closing, a bar is gone then, and nothing of the motion comes after.</summary>
    [Test, GameData]
    public void ABarThatClosesCanGoAtOnce([Values] bool duel)
    {
        var c = Bar(duel);
        int gone = 0;
        c.Unloaded += () => gone++;
        var h = Host(c, Drawn(c));
        for (int i = 0; i < 40; i++) h.Player.Tick();
        c.Close();
        h.Player.Tick();
        Assert.That(gone, Is.Zero);
        c.CloseAtOnce();
        Assert.That(gone, Is.EqualTo(1));
        for (int i = 0; i < 20; i++) h.Player.Tick();
        Assert.That(gone, Is.EqualTo(1));
    }

    /// <summary>Whoever measures a bar that moves finds its place, and one that stands is not worked on.</summary>
    [Test, GameData]
    public void ABarThatMovesTellsItsPlace([Values] bool duel)
    {
        var c = Bar(duel);
        var part = Drawn(c);
        var h = Host(c, part);
        double place = part.Entity.y - part.Drop;
        Assert.That(part.Drop, Is.EqualTo(25));
        for (int i = 0; i < 40; i++) { h.Player.Tick(); Assert.That(part.Entity.y - part.Drop, Is.EqualTo(place).Within(1e-9)); }
        Assert.That((part.Drop, part.Entity.y, part.Entity.alpha), Is.EqualTo((0.0, place, 1.0)));
        Assert.That(part.Entity.hasEventListener("enterFrame"), Is.False);
    }

    // ---- the duel

    sealed class Duel
    {
        public uint Now = 10_000;
        public long NpcHp = 1000, NpcMost = 1000, Hp = 800;
        public readonly NpcDuelHpBarController C;
        public UiHost H { get; private set; }

        public Duel(bool native, int ms, int bars)
        {
            C = new NpcDuelHpBarController
            {
                NowMs = () => Now,
                LocalPlayer = () => new NpcDuelHpBarController.Player("Tester", 100, "", Hp, 800),
                LocalHp = () => (Hp, 800),
                FindNpc = id => id == 77 ? new NpcDuelHpBarController.Npc(21000003, 0, "", 37, NpcHp, NpcMost) : null,
            };
            C.StartDuelBar(77, ms, bars);
            Show(native);
        }

        /// <summary>Opens the bar in one of its views, or gives the open one the other view.</summary>
        public void Show(bool native)
        {
            H?.Unload();
            C.PartHost = null;
            H = Host(C, native ? NativeDuelBar.NewHost(C) : null);
        }

        public void Go()
        {
            Now += 17;
            C.Update();
            H.Player.Tick();
            C.Native?.Step(Frame);
        }
    }

    [Test, GameData]
    public void TheDuelBarRunsAsTheMovies()
    {
        var (movie, ours) = (new Duel(false, 65_000, 4), new Duel(true, 65_000, 4));
        var part = ours.C.Native;
        var h = movie.H;
        (double, double, double, double, bool, bool)? was = null;
        // the movie's run stands still for one frame before its end now and then: it may be where ours was a frame ago
        static void Follows(double before, double now, double movie, string at) => Assert.That(movie, Is.InRange(Math.Min(before, now) - 1.6, Math.Max(before, now) + 1.6), at);
        void Run(int frames, string when)
        {
            for (int i = 0; i < frames; i++)
            {
                movie.Go();
                ours.Go();
                string at = $"{when}, frame {i}";
                double Left(string side) => Number(h, Of(h, side, "m_mask"), "x");
                double Right(string side) => Number(h, Of(h, side, "m_mask"), "width");
                var now = (Math.Min(308, 309 * (1 - part.Left.Front)), Math.Min(308, 309 * (1 - part.Left.Trail)), Math.Max(1, 309 * part.Right.Front), Math.Max(1, 225 * part.Right.Trail), part.Left.Runs, part.Right.Runs);
                var before = was ?? now;
                was = now;
                Follows(before.Item1, now.Item1, Math.Max(0, Left("m_leftHp")), at + ": the player's");
                Follows(before.Item2, now.Item2, Math.Max(0, Left("m_leftHpUnder")), at + ": the player's trail");
                Follows(before.Item3, now.Item3, Right("m_rightHp"), at + ": the npc's");
                // the movie's trail is too short there: 225 of 309 for a whole bar
                Follows(before.Item4, now.Item4, Right("m_rightHpUnder"), at + ": the npc's trail");
                if (i > 0 || when != "the first")
                {
                    Assert.That(Rt.ToBoolean(h.Get(Of(h, "m_leftHp", "m_line"), "visible")), Is.EqualTo(now.Item5).Or.EqualTo(before.Item5), at + ": the player's light");
                    Assert.That(Rt.ToBoolean(h.Get(Of(h, "m_rightHp", "m_line"), "visible")), Is.EqualTo(now.Item6).Or.EqualTo(before.Item6), at + ": the npc's light");
                }
                Assert.That(part.BarText, Is.EqualTo(Rt.ToBoolean(h.Get(Of(h, "m_rightBarCount"), "visible")) ? Rt.ToString(h.Get(Of(h, "m_rightBarCount"), "text")) : ""), at);
                Assert.That(part.Busy, Is.EqualTo(FrameOf(h, Of(h, "m_timer")) > 10), at + ": the time's warning");
                for (int d = 0; d < NativeDuelBar.Digits; d++)
                {
                    var clip = Of(h, "m_timer", "t" + (d + 1));
                    var ourDigit = part.Time[d];
                    int frame = (FrameOf(h, clip) - 1) % NativeDuelBar.TurnFrames;      // it stands on the turn's last frame, which looks like the first
                    if (i > 1 || when != "the first") Assert.That(ourDigit.Frame, Is.EqualTo(frame), $"{at}: number {d} turns");
                    string Text(string n) => Rt.ToString(h.Get(h.Get(h.Get(clip, n), "textField"), "text"));
                    Assert.That((frame > 0 ? ourDigit.Was : ourDigit.Now).ToString(), Is.EqualTo(Text("num1")), $"{at}: number {d}");
                    if (frame > 0) Assert.That(ourDigit.Now.ToString(), Is.EqualTo(Text("num2")), $"{at}: number {d}, the new one");
                }
            }
        }
        void Both(Action<Duel> what) { what(movie); what(ours); }
        Run(100, "the first");
        Assert.That((part.LeftName, part.Level.ToString()), Is.EqualTo((Rt.ToString(h.Get(Of(h, "m_leftName"), "text")), Rt.ToString(h.Get(Of(h, "m_rightLevel"), "text")))));
        Both(d => (d.NpcHp, d.Hp) = (900, 500));
        Run(40, "both lose");
        Both(d => d.NpcHp = 700);
        Run(3, "the next bar");
        Both(d => d.NpcHp = 650);
        Run(3, "a hit at once after it");
        Both(d => d.NpcHp = 620);
        Run(40, "a hit while the bar runs");
        Both(d => d.NpcHp = 240);
        Run(40, "two bars at once");
        Both(d => (d.NpcHp, d.Hp) = (740, 700));
        Run(40, "both gain");
        Both(d => d.Now = 10_000 + 65_000 - 11_600);
        Run(120, "eleven seconds left");
        Both(d => (d.Now, d.NpcHp, d.Hp) = (10_000 + 65_000 - 1_600, 0, 0));
        Run(120, "the end");
        SameHits(movie.H, ours.H, NativeDuelBar.Width, NativeDuelBar.Height);
    }

    /// <summary>The colours of a bar and of the one below it, by its number.</summary>
    [Test, GameData]
    public void TheNpcsBarsHaveTheMoviesColours()
    {
        const int bars = 12;
        var movie = new Duel(false, 65_000, bars);
        var h = movie.H;
        for (int bar = bars; bar >= 1; bar--)
        {
            movie.NpcHp = (bar * 1000 - 500) / bars;
            movie.Go();
            movie.Go();
            Assert.That(movie.C.RightBar.Bar, Is.EqualTo(bar));
            string Label(object clip) => Rt.ToString(h.Get(clip, "currentLabel"));
            Assert.That(Label(Of(h, "m_rightHp", "m_hpBar")), Is.EqualTo("Step" + NativeDuelBar.StepOf(bar)), $"bar {bar}");
            var below = Of(h, "m_rightHP_BG");
            Assert.That(Rt.ToBoolean(h.Get(below, "visible")), Is.EqualTo(bar > 1), $"below bar {bar}");
            if (bar > 1) Assert.That(Label(below), Is.EqualTo("Step" + NativeDuelBar.StepOf(bar - 1)), $"below bar {bar}");
        }
    }

    // ---- the shield

    [Test, GameData]
    public void TheShieldBarRunsAsTheMovies()
    {
        uint now = 1000, server = 500_000;
        var tables = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");
        var list = new AdditionalBuffList(tables.Additional.GetLevel) { OwnerIsNpc = true, ServerTick = () => server };
        list.Apply(new Net.Packets.BuffPacket(Net.Packets.BuffPacket.Add, 30, 7, 30, 0, new Net.Packets.BuffState(server, server + 15_000, 62100016, 1, 1, 1), 95_000));
        var buff = list.ShieldBuff;
        Assert.That(buff, Is.Not.Null);
        var hidden = new int[2];
        var rigs = new[] { false, true }.Select(native =>
        {
            UiHost host = null;
            var c = new LapenshardShieldBarController { NowMs = () => now, ServerTick = () => server };
            c.OpenRequested = () => host = Host(c, native ? NativeShieldBar.NewHost(c) : null);
            c.CloseRequested = () => hidden[native ? 1 : 0]++;
            c.SetBuff(buff);
            return (C: c, H: host);
        }).ToArray();
        var (h, part) = (rigs[0].H, rigs[1].C.Native);
        object gauge = Of(h, "m_gauge");
        double whole = Number(h, h.Get(gauge, "m_guideShield"), "width");
        void Run(int frames, string when)
        {
            for (int i = 0; i < frames && hidden[0] == 0; i++)
            {
                now += 17;
                server += 17;
                foreach (var r in rigs) { r.C.Process(); r.H.Player.Tick(); }
                part.Step(Frame);
                string at = $"{when}, frame {i}";
                Assert.That(hidden[1], Is.EqualTo(hidden[0]), at + ": gone");
                if (hidden[0] > 0) return;
                Assert.That(whole * part.Share, Is.EqualTo(Number(h, h.Get(gauge, "m_renderShield"), "width")).Within(.2), at);
                int frame = FrameOf(h, gauge) - 1;
                if (part.Frame > 0 || frame >= NativeShieldBar.GlowFrame) Assert.That(part.Frame, Is.EqualTo(frame), at);
                if (part.Breaks) continue;
                Assert.That(part.Hp.ToString(), Is.EqualTo(Rt.ToString(h.Get(h.Get(gauge, "m_hp"), "text"))), at);
                Assert.That(part.Time.ToString(), Is.EqualTo(Rt.ToString(h.Get(h.Get(gauge, "m_remainTime"), "text"))), at);
            }
        }
        Run(60, "whole");
        buff.Shield = 40_000;
        Run(60, "hit");
        server += 8_000;
        Run(200, "about to run out");
        buff.Shield = 3_210;
        Run(20, "hit again");
        foreach (var r in rigs) r.C.PlayEnd();
        Run(200, "breaks");
        Assert.That(hidden, Is.EqualTo(new[] { 1, 1 }));
    }

    /// <summary>The option "Original windows" changed while the bar is open: it goes on where it was, also in the middle of its end, and
    /// the skill's message is not said again.</summary>
    [Test, GameData]
    public void TheShieldBarGoesOnInItsOtherView([Values] bool toMovie, [Values] bool ending)
    {
        uint now = 1000, server = 500_000;
        var tables = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");
        var list = new AdditionalBuffList(tables.Additional.GetLevel) { OwnerIsNpc = true, ServerTick = () => server };
        list.Apply(new Net.Packets.BuffPacket(Net.Packets.BuffPacket.Add, 30, 7, 30, 0, new Net.Packets.BuffState(server, server + 15_000, 62100016, 1, 1, 1), 95_000));
        int hidden = 0, said = 0;
        var c = new LapenshardShieldBarController { NowMs = () => now, ServerTick = () => server };
        UiHost View(bool movie) { c.PartHost = null; return Host(c, movie ? null : NativeShieldBar.NewHost(c)); }
        UiHost host = null;
        c.SkillMessage = (_, _) => said++;
        c.OpenRequested = () => host = View(!toMovie);
        c.CloseRequested = () => hidden++;
        c.SetBuff(list.ShieldBuff);
        int first = said;
        void Run(int frames)
        {
            for (int i = 0; i < frames && hidden == 0; i++)
            {
                now += 17;
                server += 17;
                c.Process();
                host.Player.Tick();
                c.Native?.Step(Frame);
            }
        }
        Run(30);
        if (ending) { c.PlayEnd(); Run(3); }
        Assert.That(hidden, Is.Zero);
        host.Unload();
        host = View(toMovie);
        Assert.That((c.Native == null, c.Ended, said), Is.EqualTo((toMovie, ending, first)));
        Run(200);
        Assert.That(hidden, Is.EqualTo(ending ? 1 : 0));
    }

    /// <summary>The option "Original windows" changed in the middle of a duel: the npc, the bars left and the end stay.</summary>
    [Test, GameData]
    public void TheDuelGoesOnInItsOtherView()
    {
        var d = new Duel(true, 65_000, 4);
        void Run(int frames) { for (int i = 0; i < frames; i++) d.Go(); }
        Run(60);
        d.NpcHp = 600;
        Run(60);
        var (bars, name) = (d.C.Native.BarText, d.C.Native.LeftName);
        d.Show(false);
        Run(5);
        Assert.That((d.C.Native, d.C.ObjectId, d.C.BarCount), Is.EqualTo(((NativeDuelBar)null, 77, 4)));
        Assert.That(Rt.ToString(d.H.Get(Of(d.H, "m_rightBarCount"), "text")), Is.EqualTo(bars));
        int left = d.C.LeftMs;
        d.Show(true);
        Run(60);
        Assert.That((d.C.Native.BarText, d.C.Native.LeftName), Is.EqualTo((bars, name)));
        Assert.That(d.C.LeftMs, Is.EqualTo(left - 60 * 17));
        Assert.That(string.Concat(d.C.Native.Time.Select(t => t.Now)), Is.EqualTo("0101"));
    }

    [Test, GameData]
    public void ADuelOfHoursStandsAtTheMostMinutes()
    {
        var d = new Duel(true, 101 * 60_000 + 40_500, 1);
        d.Go();
        Assert.That(string.Concat(d.C.Native.Time.Select(t => t.Now)), Is.EqualTo("9940"));
    }

    [Test]
    public void AShareOfNothingIsNoLength()
    {
        var fill = new SteadyFill(1);
        fill.Set(double.NaN);
        Assert.That((fill.Front, fill.Trail), Is.EqualTo((0.0, 0.0)));
    }

    [Test, GameData]
    public void AShieldOfNothingIsAnEmptyBar([Values(0, 5)] long shield)
    {
        var c = new LapenshardShieldBarController();
        Host(c, NativeShieldBar.NewHost(c));
        c.Native.Set(5, 10, "1");
        Assert.That(c.Native.Share, Is.EqualTo(.5));
        c.Native.Set(shield, 0, "1");
        Assert.That(c.Native.Share, Is.Zero);
    }

    [Test, GameData]
    public void TheDuelsEffectsStandInItsOwnStrip()
    {
        var d = new Duel(true, 65_000, 1);
        Assert.That(d.C.Effects.Strip, Is.SameAs(d.C.Native.Strip));
    }

    /// <summary>The time runs out with nothing left of the shield: the bar does not break, it is gone.</summary>
    [Test, GameData]
    public void AnEmptyShieldGoesWithoutBreaking([Values(0, 5)] long shield)
    {
        var c = new LapenshardShieldBarController();
        Host(c, NativeShieldBar.NewHost(c));
        int gone = 0;
        c.Native.Gone = () => gone++;
        c.Native.End(shield);
        Assert.That((gone, c.Native.Breaks), Is.EqualTo(shield > 0 ? (0, true) : (1, false)));
    }

    [Test, GameData]
    public void ADuelInWhichNothingHappensIsNotDrawn()
    {
        var d = new Duel(true, 65_000, 12);
        for (int i = 0; i < 60; i++) d.Go();
        var part = d.C.Native;
        part.SetTime(0, 7);
        for (int i = 0; i < 60; i++) part.Step(Frame);
        part.TakeMarks();
        part.SetTime(0, 7);
        part.Step(Frame);
        Assert.That(part.TakeMarks(), Is.EqualTo(NativeDuelBar.Marks.None));
        part.SetTime(1, 7);
        Assert.That(part.TakeMarks(), Is.Not.EqualTo(NativeDuelBar.Marks.None), "the warning is over");
    }

    // ---- what it costs

    [Test, GameData]
    public void AFightMakesNoGarbage()
    {
        var duel = new Duel(true, 65_000, 12);
        uint now = 1000, server = 500_000;
        var tables = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");
        var list = new AdditionalBuffList(tables.Additional.GetLevel) { OwnerIsNpc = true, ServerTick = () => server };
        list.Apply(new Net.Packets.BuffPacket(Net.Packets.BuffPacket.Add, 30, 7, 30, 0, new Net.Packets.BuffState(server, server + 15_000, 62100016, 1, 1, 1), 95_000));
        var shield = new LapenshardShieldBarController { NowMs = () => now, ServerTick = () => server };
        shield.OpenRequested = () => Host(shield, NativeShieldBar.NewHost(shield));
        shield.SetBuff(list.ShieldBuff);
        void Go(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                duel.Now += 17;
                duel.NpcHp = 990 - i % 60;
                duel.Hp = 700 - i % 90;
                duel.C.Update();
                duel.C.Native.Step(Frame);
                now += 17;
                server += 5;
                shield.Buff.Shield = 90_000 - i * 7;
                shield.Process();
                shield.Native.Step(Frame);
            }
        }
        Go(200);
        Assert.That(Alloc.Least(() => Go(400)), Is.Zero);
    }
}
