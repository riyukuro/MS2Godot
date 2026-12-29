using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The three timers as the engine draws them: what they show, when they move, and that they stand where their movies stand.</summary>
[DataFixture]
public class NativeTimerTests
{
    static MovieSource Source => TestData.Movies(TestData.Packs(DataSets.Dir()));

    static UiModel Model => new(GameTables.Shared(TestData.Packs(DataSets.Dir()), "en"));

    static UiHost Drawn(UiController c, NativePartHost part)
    {
        var h = new UiHost(part.Player, c, Model);
        Assert.That(h.Load(), Is.True);
        return h;
    }

    static UiHost Movie(UiController c)
    {
        var (rt, p) = Source.Open(c.Movie, r => r.Budget = 20_000_000);
        (p.StageW, p.StageH) = (1920, 1080);
        var h = new UiHost(p, c, Model);
        Assert.That(h.Load(), Is.True, string.Join("; ", rt.Errors));
        for (int i = 0; i < 40; i++) p.Tick();
        return h;
    }

    static (NativeTimer Clock, TriggerTimerDialogController C) Clock(bool firstStands)
    {
        var c = new TriggerTimerDialogController();
        var host = NativeTimer.NewHost(c, NativeTimer.TriggerFace);
        Drawn(c, host);
        return (new NativeTimer(c.Host, host, firstStands), c);
    }

    static void Run(NativeTimer t, int frames) { for (int i = 0; i < frames; i++) t.Advance(1 / 60.0); }

    static void SamePlace(UiHost movie, UiHost drawn, string what)
    {
        foreach (var (w, h) in new[] { (1922, 1082), (1282, 722), (2562, 1442), (3842, 1602) })
        {
            foreach (var host in new[] { movie, drawn }) { (host.Player.StageW, host.Player.StageH) = (w, h); host.Controller.Layout(w, h); }
            foreach (var (property, off) in new[] { ("x", 1), ("y", 1), ("scaleX", .001), ("scaleY", .001) })
                Assert.That(Rt.ToNumber(drawn.Get(drawn.Entity, property)), Is.EqualTo(Rt.ToNumber(movie.Get(movie.Entity, property))).Within(off), $"{what}: {property} at {w}x{h}");
        }
    }

    [Test]
    [GameData]
    public void EachStandsWhereItsMovieStands()
    {
        var clock = new TimerDialogController();
        SamePlace(Movie(new TimerDialogController()), Drawn(clock, NativeTimer.NewHost(clock, NativeTimer.RoomFace)), "clock");
        var gauge = new TimerGaugeDialogController();
        SamePlace(Movie(new TimerGaugeDialogController()), Drawn(gauge, NativeTimerGauge.NewHost(gauge)), "gauge");
        foreach (int align in new[] { TriggerTimerDialogController.AlignCenter, TriggerTimerDialogController.AlignTopRight })
            foreach (int down in new[] { 0, -40 })
            {
                TriggerTimerDialogController a = new(), b = new();
                UiHost movie = Movie(a), drawn = Drawn(b, NativeTimer.NewHost(b, NativeTimer.TriggerFace));
                foreach (var c in new[] { a, b }) { c.SetOffsetY(down); c.SetAlign(align); }
                SamePlace(movie, drawn, $"trigger, align {align}, {down} down");
            }
    }

    sealed class Files : ICharacterFolder
    {
        readonly Dictionary<string, string> all = new();
        public string Read(string file) => all.GetValueOrDefault(file);
        public void Write(string file, string text) => all[file] = text;
    }

    /// <summary>A clock goes with the mouse as its movie does. Ours stops with all its width on the stage, where the movie goes half over
    /// the edge.</summary>
    [Test]
    [GameData]
    public void AClockIsDraggedAsItsMovieIs([Values] bool trigger)
    {
        UiController a = NewClock(trigger), b = NewClock(trigger);
        UiHost movie = Movie(a), drawn = Drawn(b, NativeTimer.NewHost(b, trigger ? NativeTimer.TriggerFace : NativeTimer.RoomFace));
        foreach (var (x, y) in new[] { (40, 20), (900, 500), (1500, 300), (600, -90) })
            Assert.That(Drag(drawn, 500, 400, x, y), Is.EqualTo(Drag(movie, 500, 400, x, y)), $"to {x},{y}");
        Assert.That(Drag(drawn, 500, 400, -40, 300), Is.EqualTo("0,300"));
        foreach (var h in new[] { movie, drawn }) Assert.That(Drag(h, 500, 400, 700, 450, 230), Is.EqualTo("500,400"), "beside its bar");
    }

    /// <summary>A file of a version that could not drag the clock has its first place for the screen of then: the clock stands in the
    /// middle as before. One of the original's window places it.</summary>
    [Test]
    [GameData]
    public void TheRoomTimersOldFileDoesNotMoveIt()
    {
        string At(string place)
        {
            var files = new Files();
            files.Write("TimerDialog.xml", $"<TimerDialog><transform {place} /></TimerDialog>");
            var c = new TimerDialogController();
            var part = NativeTimer.NewHost(c, NativeTimer.RoomFace);
            var h = new UiHost(part.Player, c, Model) { Folder = files, ClientStageW = 1920, ClientStageH = 1080 };
            Assert.That(h.Load(), Is.True);
            c.LayoutAndClear(1920, 1080);
            var e = (AsDisplayObject)h.Entity;
            return $"{e.x:0},{e.y:0}";
        }
        Assert.That((At("x=\"504\" y=\"180\""), At("editAlign=\"1\" x=\"504\" y=\"180\" rateX=\"0.25\" rateY=\"0.5\"")), Is.EqualTo(("824,180", "480,540")));
    }

    /// <summary>The bar of the time stays where it is, as its movie.</summary>
    [Test]
    [GameData]
    public void TheMouseDoesNotMoveTheGauge()
    {
        var c = new TimerGaugeDialogController();
        foreach (var h in new[] { Movie(new TimerGaugeDialogController()), Drawn(c, NativeTimerGauge.NewHost(c)) })
            Assert.That(Drag(h, 500, 400, 900, 500, 200), Is.EqualTo("500,400"));
    }

    static UiController NewClock(bool trigger) => trigger ? new TriggerTimerDialogController() : new TimerDialogController();

    static string Drag(UiHost h, double fromX, double fromY, double x, double y, double holdX = 60)
    {
        var (e, p) = ((AsDisplayObject)h.Entity, h.Player);
        (e.x, e.y) = (fromX, fromY);
        for (int i = 0; i < 3; i++) p.Tick();
        p.MouseMove(fromX + holdX, fromY + 30); p.Tick();
        p.MouseButton(true); p.Tick();
        for (int i = 1; i <= 8; i++) { p.MouseMove(fromX + holdX + (x - fromX) * i / 8, fromY + 30 + (y - fromY) * i / 8); p.Tick(); }
        p.MouseButton(false);
        for (int i = 0; i < 3; i++) p.Tick();
        return $"{e.x:0},{e.y:0}";
    }

    /// <summary>The room timer's place outlives a smaller stage and a new start; a phone's layout has its own place for it, so there the
    /// mouse goes through it.</summary>
    [Test]
    [GameData]
    public void TheRoomTimerStaysWhereItWasPut()
    {
        var files = new Files();
        UiHost Open()
        {
            var c = new TimerDialogController();
            var part = NativeTimer.NewHost(c, NativeTimer.RoomFace);
            var h = new UiHost(part.Player, c, Model) { Folder = files, ClientStageW = 1920, ClientStageH = 1080 };
            Assert.That(h.Load(), Is.True);
            c.LayoutAndClear(1920, 1080);
            return h;
        }
        static string At(UiHost h) { var e = (AsDisplayObject)h.Entity; return $"{e.x:0},{e.y:0}"; }
        var h = Open();
        Assert.That(At(h), Is.EqualTo("824,180"), "its first place");
        Assert.That(Drag(h, 824, 180, 300, 240), Is.EqualTo("300,240"));
        h.Controller.Resize(1920, 1080, 1920, 1080);
        Assert.That(At(h), Is.EqualTo("300,240"), "another layout");
        h.Unload();
        h = Open();
        Assert.That(At(h), Is.EqualTo("300,240"), "a new start");
        ((TimerDialogController)h.Controller).Clock.Fixed = true;
        Assert.That(Drag(h, 300, 240, 600, 500), Is.EqualTo("300,240"), "a phone");
        Assert.That(((AsContainer)h.Entity).VisibleBounds().IsEmpty, Is.True, "a phone's has no bar, so its size is the clock's own");
        ((TimerDialogController)h.Controller).Clock.Fixed = false;
        Assert.That(Drag(h, 300, 240, 600, 500), Is.EqualTo("600,500"));
    }

    [Test]
    [GameData]
    public void OnlyTheDigitsThatChangeTurnAndThenNothingMoves()
    {
        var (t, _) = Clock(false);
        t.Reset("1234");
        Assert.That((t.Text, t.Moving), Is.EqualTo(("1234", false)), "the first time stands at once");
        t.Set("1229");
        Assert.That(new[] { t[0].Frame, t[1].Frame, t[2].Frame, t[3].Frame }, Is.EqualTo(new[] { 0, 0, 1, 1 }));
        Assert.That((t[3].Old, t[3].New), Is.EqualTo(('4', '9')));
        Run(t, NativeTimer.TurnFrames);
        Assert.That((t.Text, t.Moving), Is.EqualTo(("1229", false)));
    }

    /// <summary>The movie forgets a second that comes while its digit turns.</summary>
    [Test]
    [GameData]
    public void ASecondThatComesDuringATurnIsShownAfterIt()
    {
        var (t, _) = Clock(false);
        t.Reset("0109");
        t.Set("0108");
        Run(t, 5);
        t.Set("0107");
        Assert.That(t[3].New, Is.EqualTo('8'));
        Run(t, 2 * NativeTimer.TurnFrames);
        Assert.That((t[3].New, t.Moving), Is.EqualTo(('7', false)));
    }

    [Test]
    [GameData]
    public void TheLastTenSecondsBeatInRedAndMoreTimeEndsThem()
    {
        var (t, _) = Clock(false);
        t.Reset("0011");
        Assert.That((t.Low, t.Moving), Is.EqualTo((false, false)));
        t.Set("0008");                       // past the tenth second: the movie misses this
        Assert.That(t.Low, Is.True);
        var seen = new HashSet<int>();
        for (int i = 0; i < 60; i++) { Run(t, 1); seen.Add(t.Frame); }
        Assert.That((seen.Min(), seen.Max()), Is.EqualTo((NativeTimer.BeatFirst, NativeTimer.BeatLast)));
        t.Set("0130");
        Run(t, 40);
        Assert.That((t.Low, t.Moving, t.Frame), Is.EqualTo((false, false, NativeTimer.RestFrame)));
    }

    /// <summary>A clock that comes in with less than ten seconds left beats at once from the beat's first frame.</summary>
    [Test]
    [GameData]
    public void AClockThatComesInWithFewSecondsBeatsAtOnce()
    {
        var (t, _) = Clock(true);
        Run(t, 3);
        t.Set("0005");
        Assert.That((t.Low, t.Frame), Is.EqualTo((true, NativeTimer.BeatFirst)));
        t.Set("0130");
        Assert.That(t.Frame, Is.EqualTo(NativeTimer.RestFrame));
        Run(t, 40);
        Assert.That((t.Frame, t.Moving), Is.EqualTo((NativeTimer.RestFrame, false)), "it does not come in a second time");
    }

    /// <summary>A bar without a length is empty, whatever has passed.</summary>
    [Test]
    [GameData]
    public void AGaugeWithoutALengthIsEmpty()
    {
        var c = new TimerGaugeDialogController { ServerTick = static () => 0, NowMs = static () => 0 };
        Drawn(c, NativeTimerGauge.NewHost(c));
        c.Bar.SetValue(5, 10);
        Assert.That(c.Bar.Share, Is.EqualTo(0.5));
        c.Bar.SetValue(5, 0);
        Assert.That(c.Bar.Share, Is.Zero);
        c.Bar.SetValue(0, 0);
        Assert.That(c.Bar.Share, Is.Zero);
    }

    [Test]
    [GameData]
    public void TheTriggersFirstTimeStandsAtOnce()
    {
        var (t, _) = Clock(true);
        Assert.That(t.Moving, Is.True, "it comes in");
        t.Set("0230");
        Assert.That((t.Low, t[1].Frame), Is.EqualTo((false, 0)));
        Run(t, NativeTimer.RestFrame + 1);
        Assert.That((t.Moving, t.Frame), Is.EqualTo((false, NativeTimer.RestFrame)));
        t.Set("0229");
        Assert.That(t[3].Frame, Is.EqualTo(1));
    }

    [Test]
    [GameData]
    public void TheGroundIsRedWhenTheMoviesIs([Values] bool trigger)
    {
        var h = Movie(trigger ? new TriggerTimerDialogController() : new TimerDialogController());
        var (t, _) = Clock(trigger);
        foreach (string time in new[] { "0230", "0229", "0012", "0011", "0010", "0009", "0000" })
        {
            h.Invoke(h.Entity, "setTime", time);
            t.Set(time);
            for (int i = 0; i < 60; i++) h.Player.Tick();
            Run(t, 60);
            bool red = Rt.ToNumber(h.Get(h.Child("m_timer", h.Entity), "currentFrame")) > 10;
            Assert.That(t.Low, Is.EqualTo(red), time);
        }
    }

    [Test]
    [GameData]
    public void OneLightReplacesTheOtherAndGoesOut()
    {
        var (t, _) = Clock(false);
        t.Reset("0500");
        t.Increase();
        Run(t, 10);
        Assert.That((t.Added, t.Effect), Is.EqualTo((true, 10)));
        t.Decrease();
        Assert.That((t.Added, t.Effect), Is.EqualTo((false, 0)));
        Run(t, NativeTimer.EffectFrames);
        Assert.That((t.Effect, t.Moving), Is.EqualTo((-1, false)));
    }

    [Test]
    [GameData]
    public void NoFrameAtRestOrInMotionAllocates()
    {
        var (t, _) = Clock(false);
        t.Reset("0011");
        t.Set("0009");
        Run(t, 60);
        Assert.That(Alloc.Least(() => Run(t, 600)), Is.Zero);
    }

    /// <summary>The time call goes to the drawn clock, and a window loaded again (the option "Original windows") shows its time at once.</summary>
    [Test]
    [GameData]
    public void TheRoomTimersClockShowsItsTimeAlsoAfterItIsLoadedAgain()
    {
        uint now = 1_000_000;
        var c = new TimerDialogController { ServerTick = () => (int)now, NowMs = () => now };
        c.SetTime(now, 300_000, 0);
        var h = Drawn(c, NativeTimer.NewHost(c, NativeTimer.RoomFace));
        c.Update();
        Assert.That((c.ShownTime, c.Clock.Text), Is.EqualTo(("0500", "0500")));
        c.ShowIncreaseEffect();
        Assert.That((c.Clock.Added, c.Clock.Effect), Is.EqualTo((true, 0)));
        h.Unload();
        Drawn(c, NativeTimer.NewHost(c, NativeTimer.RoomFace));
        now += 1000;
        c.Update();
        Assert.That(c.Clock.Text, Is.EqualTo(c.ShownTime).And.EqualTo("0459"));
    }

    [Test]
    [GameData]
    public void TheGaugeFillsAndItsIconsShineBeforeTheirTimeAndOutliveAnotherLoad()
    {
        uint now = 1_000_000;
        var c = new TimerGaugeDialogController { ServerTick = () => (int)now, NowMs = () => now };
        c.SetTime(now, 900_000, 0);
        c.SetLap(1, 300_000);
        var h = Drawn(c, NativeTimerGauge.NewHost(c));
        c.SetLap(2, 600_000);
        now += 280_000;
        c.Update();
        c.Update();
        Assert.That(c.Bar.Share, Is.EqualTo(280 / 900.0).Within(1e-9));
        Assert.That(c.Bar.Laps.Select(l => (l.X, l.Near)), Is.EqualTo(new[] { (226.0, true), (452.0, false) }));
        h.Unload();
        Drawn(c, NativeTimerGauge.NewHost(c));
        Assert.That(c.Bar.Laps, Has.Count.EqualTo(2), "another load of the same window keeps the laps");
        c.Bar.Drawn();
        for (int i = 0; i < 30; i++) c.Bar.Advance(1 / 60.0);
        Assert.That(c.Bar.Moving, Is.False);
        c.Close();
        Assert.That(c.Laps, Is.Empty, "a close ends them");
    }

    /// <summary>A phone draws a clock whole: as large as the notices, smaller where the room is narrow, and right below what is there.</summary>
    [Test]
    public void APhoneDrawsAWideBarSmallerRatherThanCut()
    {
        var room = NoticeRoom.Of(new PhoneScreen { Width = 3120, Height = 1440, Dpi = 512 }, 1, 1, 100, 1440, 1200, 1900);
        foreach (var part in new[] { NativeTimer.RoomFace, NativeTimerGauge.Room })
        {
            var (at, bottom) = PhoneTopPart.Whole(room, part);
            float left = at.X + (float)part.X * at.Scale, right = left + (float)part.W * at.Scale, top = at.Y + (float)part.Y * at.Scale;
            Assert.That((left, right), Is.EqualTo((room.Middle * 2 - right, right)).Within(1.5f));
            Assert.That(right - left, Is.LessThanOrEqualTo(2 * room.Half + 1));
            Assert.That(top, Is.InRange(100, 140));
            Assert.That(bottom, Is.EqualTo(top + (float)part.H * at.Scale).Within(1));
        }
    }
}
