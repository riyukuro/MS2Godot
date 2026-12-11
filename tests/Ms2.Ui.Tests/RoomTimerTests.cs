using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>RoomTimerManager (roomtimermanager.cpp) over a recording window, and UITimerDialog (uitimerdialog.cpp) run by its
/// movie (the movie tests need MS2_DATA).</summary>
[DataFixture]
public class RoomTimerTests
{
    sealed class Window : IRoomTimerWindow
    {
        public readonly List<string> Calls = new();
        public void SetTime(uint start, uint duration, int offset) => Calls.Add($"time {start} {duration} {offset}");
        public void ShowIncreaseEffect() => Calls.Add("increase");
        public void ShowDecreaseEffect() => Calls.Add("decrease");
        public void SetLap(int id, int time) => Calls.Add($"lap {id} {time}");
        public void Open() => Calls.Add("open");
        public void CloseNow() => Calls.Add("close");
    }

    static (RoomTimerManager M, Window W, List<(string, int)> Notices, List<RoomTimerMessage> Unapplied) Manager()
    {
        var w = new Window();
        var notices = new List<(string, int)>();
        var unapplied = new List<RoomTimerMessage>();
        var m = new RoomTimerManager
        {
            GetTimer = t => t == RoomTimerMessage.TimerDialog ? w : null,
            Common = id => "c" + id + " {0}",
            Notice = (t, k) => notices.Add((t, k)),
            Unapplied = unapplied.Add,
        };
        return (m, w, notices, unapplied);
    }

    static RoomTimerMessage Start(byte type, int start, int duration, int offset = 0, byte command = RoomTimerMessage.Start) =>
        new(command) { Type = type, StartTick = start, Duration = duration, Offset = offset };

    [Test]
    public void StartOpensTheTypesWindowAndStopClosesIt()
    {
        var (m, w, _, _) = Manager();
        m.Dispatch(Start(1, 100, 5000, 2));
        Assert.That(w.Calls, Is.EqualTo(new[] { "time 100 5000 2", "open" }));
        Assert.That(m.IsActive, Is.True);
        m.Dispatch(new RoomTimerMessage(RoomTimerMessage.Stop));
        Assert.That(w.Calls[^1], Is.EqualTo("close"));
        Assert.That((m.IsActive, m.Timer), Is.EqualTo((false, (IRoomTimerWindow)null)));
    }

    [Test]
    public void StartWithoutADurationOrTypeOpensNothingButRestartTakesAnyType()
    {
        var (m, w, _, un) = Manager();
        m.Dispatch(Start(1, 100, 0));
        m.Dispatch(Start(0, 100, 5000));
        Assert.That(w.Calls, Is.Empty);
        m.Dispatch(Start(2, 100, 5000, command: RoomTimerMessage.Restart));      // the gauge: no window here
        Assert.That(un, Has.Count.EqualTo(1));
        m.Dispatch(Start(1, 100, 5000, command: RoomTimerMessage.Restart));
        Assert.That(w.Calls, Is.EqualTo(new[] { "time 100 5000 0", "open" }));
    }

    [Test]
    public void UpdateMovesTheTimeAndShowsItsNotice()
    {
        var (m, w, notices, _) = Manager();
        m.Dispatch(new RoomTimerMessage(RoomTimerMessage.Update) { StartTick = 1, Duration = 10 });
        Assert.That(w.Calls, Is.Empty, "no window: nothing");
        m.Dispatch(Start(1, 100, 60_000, 3));
        w.Calls.Clear();
        m.Dispatch(new RoomTimerMessage(RoomTimerMessage.Update) { StartTick = 100, Duration = 90_000, NoticeType = 1, Delta = 30_000 });
        m.Dispatch(new RoomTimerMessage(RoomTimerMessage.Update) { StartTick = 100, Duration = 80_000, NoticeType = 1, Delta = -10_500 });
        m.Dispatch(new RoomTimerMessage(RoomTimerMessage.Update) { StartTick = 100, Duration = 70_000, NoticeType = 2 });
        m.Dispatch(new RoomTimerMessage(RoomTimerMessage.Update) { StartTick = 100, Duration = 70_000, NoticeType = 0, Delta = 5 });
        Assert.That(w.Calls, Is.EqualTo(new[] { "time 100 90000 3", "increase", "time 100 80000 3", "decrease", "time 100 70000 3", "increase", "time 100 70000 3" }),
            "the offset of the start is kept");
        Assert.That(notices, Is.EqualTo(new[] { ("c2463 30", 4), ("c2465 10", 2), ("c2464 {0}", 4) }));
        m.Dispatch(new RoomTimerMessage(RoomTimerMessage.Update) { StartTick = 100, Duration = 0 });
        Assert.That(w.Calls[^1], Is.EqualTo("close"));
        Assert.That(m.Timer, Is.Null);
    }

    [Test]
    public void ValuesGoToTheWindowInIdOrderKeepingTheFirstOfAnId()
    {
        var (m, w, _, _) = Manager();
        m.Dispatch(Start(1, 100, 5000));
        w.Calls.Clear();
        m.Dispatch(new RoomTimerMessage(RoomTimerMessage.Values) { Laps = new[] { (5, 50), (2, 20), (5, 99) } });
        Assert.That(w.Calls, Is.EqualTo(new[] { "lap 2 20", "lap 5 50" }));
    }

    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    sealed class Rig
    {
        public TimerDialogController C;
        public UiHost H;
        public Runtime RT;
        public Player P;
        public int Server = 1_000_000;
        public uint Ms = 50_000;
        public readonly List<string> Effects = new();
        public readonly List<int> Stopped = new();
        public void Step(int ms) { Server += ms; Ms += (uint)ms; C.Update(); }
    }

    static Rig Load(uint start, uint duration, int offset = 0, int ticks = 5)
    {
        var d = DataSets.Dir();
        if (packs == null)
        {
            packs = TestData.Packs(d);
            src = TestData.Movies(packs);
            tables = GameTables.Shared(packs, "en");
        }
        var g = new Rig();
        g.C = new TimerDialogController
        {
            ServerTick = () => g.Server,
            NowMs = () => g.Ms,
            PlayEffect = n => { g.Effects.Add(n); return 9; },
            StopEffectOf = g.Stopped.Add,
        };
        g.C.SetTime(start, duration, offset);
        var (rt, p) = src.Open(g.C.Movie, r => r.Budget = 20_000_000);
        p.StageW = 1920; p.StageH = 1080;
        g.RT = rt; g.P = p;
        g.H = new UiHost(p, g.C, new UiModel(tables));
        Assert.That(g.H.Load(), Is.True, g.C.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < ticks; i++) p.Tick();
        return g;
    }

    /// <summary>The clock (m_timer) as drawn: its alpha times its parents', whether it and every parent are visible, and its
    /// bounds on the stage.</summary>
    static (double Alpha, bool Visible, RectD Bounds) Drawn(Rig g)
    {
        var clock = (AsDisplayObject)g.H.Child("m_timer");
        double a = 1;
        bool visible = true;
        for (var d = clock; d != null; d = d.Parent) { a *= d.Color.Am; visible &= d.IsVisible; }
        return (a, visible, clock.GetBounds(null));
    }

    static void AssertClockDrawn(Rig g, string when)
    {
        var (a, visible, b) = Drawn(g);
        Assert.That(a, Is.EqualTo(1).Within(1e-9), when + ": the clock's alpha (its own and its parents')");
        Assert.That(visible, Is.True, when + ": visible");
        Assert.That(b.IsEmpty, Is.False, when + ": it has bounds");
        Assert.That(b.X >= 0 && b.Y >= 0 && b.X + b.W <= 1920 && b.Y + b.H <= 1080, Is.True, $"{when}: on the stage ({b.X}, {b.Y}, {b.W}, {b.H})");
    }

    /// <summary>
    /// The room clock as the room opens it (20 min): the first time check runs before the movie's first frame, so the movie's
    /// setTime jumps the popup from its first frame (m_timer placed at alpha 0) to "_normal"; the clock is drawn after the open,
    /// at mid time and in the last 10 seconds ("_busy").
    /// </summary>
    [Test]
    [GameData]
    public void TheClockIsDrawnAfterTheOpenAtMidTimeAndInTheLastTenSeconds()
    {
        var g = Load(1_000_000, 1_200_000, ticks: 0);
        g.Step(0);
        Assert.That(g.C.ShownTime, Is.EqualTo("2000"));
        void Frames(int n) { for (int i = 0; i < n; i++) { g.H.Player.Tick(); g.Step(33); } }
        Frames(30);                                    // the open tween done
        AssertClockDrawn(g, "after the open");
        g.Step(600_000); Frames(10);
        Assert.That(g.C.ShownTime, Does.StartWith("09"));
        AssertClockDrawn(g, "at mid time");
        g.Step(1_000_000 + 1_200_000 - 8_000 - 40 * 33 - g.Server); Frames(40);   // 8 s left after the frames
        Assert.That(g.C.ShownTime, Does.StartWith("000"), "under 10 seconds");
        AssertClockDrawn(g, "in the last 10 seconds");
        Assert.That(g.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void TheDialogResetsThenSetsTheTimeEvery100Ms()
    {
        var g = Load(1_000_000, 75_000);
        g.Step(0);
        Assert.That((g.C.LastTimeCall, g.C.ShownTime), Is.EqualTo(("resetTime", "0115")));
        g.Step(50);                                 // within 100 ms: not checked
        Assert.That(g.C.ShownTime, Is.EqualTo("0115"));
        g.Step(1_000);
        Assert.That((g.C.LastTimeCall, g.C.ShownTime), Is.EqualTo(("setTime", "0113")));
        g.C.SetTime(1_000_000, 75_000, 0);         // a new time: the next change is a reset
        g.Step(1_000);
        Assert.That(g.C.LastTimeCall, Is.EqualTo("resetTime"));
        g.C.ShowIncreaseEffect();
        g.C.ShowDecreaseEffect();
        Assert.That(g.RT.Errors, Is.Empty);
    }

    /// <summary>
    /// The clock face (m_timer) is placed at alpha 0 and faded in by the popup's moves of frames 1-9. With more than 30 s left the
    /// first time call runs the normal function (TimerDialog fn_909: gotoAndStop "_normal", frame 14, whose own move sets only
    /// the matrix) while the fade is still playing. A goto applies the skipped moves as one timeline snapshot
    /// (Sprite::GotoFrame @0x1425db6b0), so the face shows at full alpha; the same after the busy jump and a reset back.
    /// </summary>
    [Test]
    [GameData]
    public void TheClockFaceShowsAtFullAlphaAfterTheJumpToNormal()
    {
        var g = Load(1_000_000, 75_000);
        object face = g.H.Child("m_timer"), popup = g.H.Get(face, "parent");
        int Frame() => (int)Rt.ToNumber(g.H.Get(popup, "currentFrame"));
        double Alpha() { for (int i = 0; i < 3; i++) g.P.Tick(); return Rt.ToNumber(g.H.Get(face, "alpha")); }
        Assert.That(Frame(), Is.LessThan(10), "still fading in");
        g.Step(0);
        Assert.That((g.C.LastTimeCall, Frame()), Is.EqualTo(("resetTime", 15)), "the jump to _normal");
        Assert.That(Alpha(), Is.EqualTo(1).Within(1e-6), "after the jump to _normal");
        g.Step(1_000);
        Assert.That(Alpha(), Is.EqualTo(1).Within(1e-6), "after a set");
        g.C.SetTime(1_000_000, 11_000, 0);         // 11 s left: reset, then the 10 s busy jump
        g.Step(200);
        g.Step(1_000);
        Assert.That(Frame(), Is.GreaterThanOrEqualTo(21), "the busy part");
        Assert.That(Alpha(), Is.EqualTo(1).Within(1e-6), "in the busy part");
        g.C.SetTime(1_000_000, 60_000, 0);         // a new time: back to _normal
        g.Step(200);
        Assert.That((g.C.LastTimeCall, Frame()), Is.EqualTo(("resetTime", 15)), "back to _normal");
        Assert.That(Alpha(), Is.EqualTo(1).Within(1e-6), "after the jump back to _normal");
        Assert.That(g.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void TheEffectRunsAtTenSecondsAndStopsWhenTimeIsAddedBack()
    {
        var g = Load(1_000_000, 12_000);
        g.Step(0);
        Assert.That(g.Effects, Is.Empty);
        g.Step(1_500);                              // 10.5 s left
        Assert.That(g.Effects, Has.Count.EqualTo(1));
        Assert.That(g.C.EffectRunning, Is.True);
        g.C.SetTime(1_000_000, 60_000, 0);         // time added
        g.Step(200);
        Assert.That(g.Stopped, Is.EqualTo(new[] { 9 }));
        Assert.That(g.C.EffectRunning, Is.False);
    }

    [Test]
    [GameData]
    public void ThePositiveOffsetAddsItsSecondsToTheTick()
    {
        var g = Load(1_000_000, 75_000, 5);
        g.Step(0);
        Assert.That(g.C.ShownTime, Is.EqualTo("0110"));
    }

    [Test]
    [GameData]
    public void CloseNowClosesWithoutTheTween()
    {
        var g = Load(1_000_000, 75_000);
        g.C.CloseNow();
        Assert.That(g.C.IsClosed, Is.True, "closed at once");
    }

    // ---- the gauge (UITimerGaugeDialog 0x4f61, uitimergaugedialog.cpp) ----------------------------------------------------

    sealed class GaugeRig
    {
        public TimerGaugeDialogController C;
        public UiHost H;
        public Runtime RT;
        public int Server = 1_000_000;
        public uint Ms = 50_000;
        public object Gauge => H.Child("m_gauge");
        public (int Cur, int Max) Bar => ((int)Rt.ToNumber(H.Get(Gauge, "m_curValue")), (int)Rt.ToNumber(H.Get(Gauge, "m_maxValue")));
        public void Step(int ms) { Server += ms; Ms += (uint)ms; C.Update(); }
        public double X(object clip) => Rt.ToNumber(H.Get(clip, "x"));
        public bool Lit(object clip) => Rt.ToBoolean(H.Get(H.Child("m_activateEffect", clip), "visible"));
    }

    static GaugeRig LoadGauge(uint start, uint duration, int offset = 0, params (int Id, int Time)[] lapsBeforeLoad)
    {
        var d = DataSets.Dir();
        if (packs == null)
        {
            packs = TestData.Packs(d);
            src = TestData.Movies(packs);
            tables = GameTables.Shared(packs, "en");
        }
        var g = new GaugeRig();
        g.C = new TimerGaugeDialogController { ServerTick = () => g.Server, NowMs = () => g.Ms };
        g.C.SetTime(start, duration, offset);
        foreach (var (id, t) in lapsBeforeLoad) g.C.SetLap(id, t);
        var (rt, p) = src.Open(g.C.Movie, r => r.Budget = 20_000_000);
        p.StageW = 1920; p.StageH = 1080;
        g.RT = rt;
        g.H = new UiHost(p, g.C, new UiModel(tables));
        Assert.That(g.H.Load(), Is.True, g.C.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 5; i++) p.Tick();
        Assert.That(g.Gauge, Is.Not.Null, "the movie's m_gauge (OnLoadComplete's SwfLoadError without it)");
        return g;
    }

    [Test]
    public void GetTimerMapsType1ToTheDialogAnd2ToTheGauge()
    {
        // GetTimer @0x140b8cd20 (roomtimermanager.cpp:130-136): 1 the timer dialog 0x4e3a, 2 the gauge 0x4f61, else none
        var dialog = new Window();
        var gauge = new Window();
        var get = RoomTimerManager.Windows(dialog, gauge);
        Assert.That(new[] { get(0), get(1), get(2), get(3) }, Is.EqualTo(new IRoomTimerWindow[] { null, dialog, gauge, null }));
        var un = new List<RoomTimerMessage>();
        var m = new RoomTimerManager { GetTimer = get, Unapplied = un.Add };
        m.Dispatch(Start(2, 100, 900_000));
        m.Dispatch(new RoomTimerMessage(RoomTimerMessage.Values) { Laps = new[] { (1, 300_000) } });
        Assert.That(gauge.Calls, Is.EqualTo(new[] { "time 100 900000 0", "open", "lap 1 300000" }));
        Assert.That((dialog.Calls.Count, un.Count), Is.EqualTo((0, 0)));
        Assert.That(new TimerGaugeDialogController().TypeName, Is.EqualTo("TimerGaugeDialog"));
        Assert.That(TimerGaugeDialogController.UiId, Is.EqualTo(20321));
    }

    [Test]
    [GameData]
    public void TheGaugeShowsTheElapsedTimeOverTheDurationEvery500Ms()
    {
        // UpdateGauge @0x140edf200 on vfunc_72's m_tick1 (500 ms): the bar's setValue(elapsed, duration)
        var g = LoadGauge(1_000_000, 900_000);
        g.Step(0);
        Assert.That(g.Bar, Is.EqualTo((0, 900_000)));
        g.Step(400);                                   // within 500 ms: not updated
        Assert.That(g.Bar, Is.EqualTo((0, 900_000)));
        g.Step(100);
        Assert.That(g.Bar, Is.EqualTo((500, 900_000)));
        g.Step(60_000);
        Assert.That(g.C.ShownValue, Is.EqualTo(((int Cur, int Max)?)(60_500, 900_000)));
        Assert.That(g.Bar, Is.EqualTo((60_500, 900_000)));
        Assert.That(g.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void BeforeTheStartTheGaugeIsEmptyAndTheOffsetAddsItsSeconds()
    {
        var early = LoadGauge(1_010_000, 900_000);
        early.Step(0);
        Assert.That(early.Bar, Is.EqualTo((0, 900_000)), "now before the start: elapsed 0");
        var ahead = LoadGauge(1_000_000, 900_000, offset: 5);
        ahead.Step(0);
        Assert.That(ahead.Bar, Is.EqualTo((5_000, 900_000)), "FUN_140edeba0: the offset's seconds added to the tick");
        var behind = LoadGauge(1_000_000, 900_000, offset: -5);
        behind.Step(0);
        Assert.That(behind.Bar, Is.EqualTo((0, 900_000)), "a negative offset is not used");
    }

    [Test]
    [GameData]
    public void LapIconsSitAlongTheBarAndLightUpInTheLast30Seconds()
    {
        // vfunc_87 @0x140edf060, CreateLapIcons @0x140edf530, SetLapIconPosition @0x140edf480 (678 * time / duration),
        // UpdateLapEffects @0x140edf2b0 on m_tick2 (1 s): m_activateEffect while the lap is less than 30 s ahead
        var g = LoadGauge(1_000_000, 900_000, 0, (2, 450_000), (1, 60_000));
        var laps = g.C.Laps.ToList();
        Assert.That(laps.Select(l => (l.Id, l.Time)), Is.EqualTo(new[] { (1u, 60_000u), (2u, 450_000u) }), "laps kept before the load, by id");
        Assert.That(laps.All(l => l.Clip != null), Is.True, "OnLoadComplete makes their icons");
        object a = laps[0].Clip, b = laps[1].Clip;
        Assert.That(g.H.Get(a, "parent"), Is.SameAs(g.H.Entity), "added to the dialog");
        Assert.That((g.X(a), g.X(b)), Is.EqualTo(((double)(uint)(678.0 * 60_000 / 900_000), (double)(uint)(678.0 * 450_000 / 900_000))));
        Assert.That((g.Lit(a), g.Lit(b)), Is.EqualTo((false, false)), "hidden at creation");
        g.Step(0);
        Assert.That(g.Lit(a), Is.False, "60 s ahead");
        g.Step(30_000);                                // 30 s ahead: not less than 30 s
        Assert.That(g.Lit(a), Is.False);
        g.Step(1_000);                                 // 29 s ahead
        Assert.That((g.Lit(a), g.Lit(b)), Is.EqualTo((true, false)));
        g.Step(500);                                   // within the second: not checked again
        g.Step(29_000);                                // 60.5 s elapsed: passed
        Assert.That(g.Lit(a), Is.False, "a passed lap goes out");
        g.C.SetLap(2, 90_000);                         // a known lap: moved, no new icon
        Assert.That(g.C.Laps.Single(l => l.Id == 2).Clip, Is.SameAs(b));
        Assert.That(g.X(b), Is.EqualTo((double)(uint)(678.0 * 90_000 / 900_000)));
        g.Step(1_000);
        Assert.That(g.Lit(b), Is.True, "now 28.5 s ahead");
        g.C.SetLap(7, 900_000);                        // a new lap after the load: its icon at once, at the bar's end
        var c = g.C.Laps.Single(l => l.Id == 7).Clip;
        Assert.That((c != null, g.X(c)), Is.EqualTo((true, 678.0)));
        Assert.That(g.RT.Errors, Is.Empty);
        g.C.CloseNow();
        g.H.Unload();
        Assert.That(g.C.Laps, Is.Empty, "vfunc_26: the laps cleared with the movie");
    }

    [Test]
    [GameData]
    public void EveryGaugeRoomOpensTheGaugeWithItsDuration()
    {
        // the whole list: every dungeon room whose timerType is "gauge" (Parse_14021ab60, type 2), started as the server does
        // (the room's durationSeconds), opens the gauge through GetTimer and fills the bar against that duration
        var d = DataSets.Dir();
        if (packs == null)
        {
            packs = TestData.Packs(d);
            src = TestData.Movies(packs);
            tables = GameTables.Shared(packs, "en");
        }
        var rooms = new Ms2.Formats.World.DungeonRoomTable(packs, FeatureElements.Constants(packs)).RoomList
            .Where(r => r.TimerType == RoomTimerMessage.TimerGauge).ToList();
        TestContext.Out.WriteLine($"gauge rooms: {rooms.Count} ({string.Join(", ", rooms.Select(r => $"{r.Id} {r.DurationSeconds}s"))})");
        if (rooms.Count == 0) Assert.Ignore("no gauge room in this data");
        foreach (var r in rooms)
        {
            Assert.That(r.DurationSeconds, Is.GreaterThan(0), $"room {r.Id}: a gauge without a duration opens nothing");
            var g = LoadGauge(0, 0);
            int opened = 0;
            g.C.OpenRequested = () => opened++;
            var m = new RoomTimerManager { GetTimer = RoomTimerManager.Windows(null, g.C) };
            m.Dispatch(Start(RoomTimerMessage.TimerGauge, g.Server, r.DurationSeconds * 1000));
            Assert.That((opened, m.Timer), Is.EqualTo((1, (IRoomTimerWindow)g.C)), $"room {r.Id}");
            g.Step(0);
            g.Step(r.DurationSeconds * 1000);
            Assert.That(g.Bar, Is.EqualTo((r.DurationSeconds * 1000, r.DurationSeconds * 1000)), $"room {r.Id}: full at the end");
            Assert.That(g.RT.Errors, Is.Empty, $"room {r.Id}");
        }
    }
}
