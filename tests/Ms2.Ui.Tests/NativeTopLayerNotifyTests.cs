using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The announcement over all windows drawn by the engine beside the movie's: the same messages at the same times show the same text
/// at the same frame of its timeline, and are gone at the same time (<see cref="NativeTopLayerNotify"/>).
/// </summary>
[DataFixture]
public class NativeTopLayerNotifyTests
{
    sealed class Rig
    {
        public readonly TopLayerNotifyController C;
        public UiHost H;
        public double Now = 100_000;
        bool native;

        public Rig(bool native)
        {
            this.native = native;
            C = new TopLayerNotifyController { TickMs = () => (uint)Now };
            C.LoadMovie = Load;
            C.UnloadMovie = Unload;
        }

        void Load()
        {
            if (native) H = new UiHost(NativeTopLayerNotify.NewHost(C).Player, C, HudTests.Model());
            else
            {
                var (_, p) = TestData.Movies(TestData.Packs(DataSets.Dir())).Open(C.Movie, r => r.Budget = 20_000_000, C.Libraries);
                p.StageW = 1920; p.StageH = 1080;
                H = new UiHost(p, C, HudTests.Model());
            }
            H.Player.Clock = () => Now;
            Assert.That(H.Load(), Is.True);
        }

        void Unload()
        {
            H.Unload();
            C.PartHost?.Release();
            H = null;
        }

        /// <summary>What the option does while a message shows.</summary>
        public void Switch()
        {
            native = !native;
            if (!C.KeepMessage()) { C.Hide(); return; }
            Unload();
            Load();
        }

        public void Frame()
        {
            Now += NoticeClock.FrameMs;
            if (H == null) return;
            if (C.Native is { } n) n.Turn(); else H.Player.Tick();
        }

        public string Shown()
        {
            if (H?.Entity == null) return "";
            if (C.Native is { } n) return $"{n.Text}@{n.Frame}";
            return $"{TooltipTests.TextFields(H.Player.Stage).Single().Text.TrimEnd('\r', '\n')}@{((AsMovieClip)H.Entity).Frame}";
        }
    }

    [Test, GameData]
    public void SameAsTheMovie([Values(1, 2, 3)] int seed)
    {
        Rig movie = new(false), native = new(true);
        var random = new Random(seed);
        var log = new List<string>();
        int seen = 0, number = 0;
        for (int frame = 0; frame < 6000; frame++)
        {
            if (random.Next(frame / 1000 % 2 == 0 ? 45 : 240) == 0)
            {
                int ms = random.Next(5) switch { 0 => random.Next(4), 1 => random.Next(500), 2 => 1000, 3 => 3000, _ => random.Next(4000) };
                // an end in the middle of a frame: the engine's clock is in whole ms, the movie's here is not
                if (ms > 3) ms = (int)((int)(ms / NoticeClock.FrameMs) * NoticeClock.FrameMs) + 8;
                string text = $"t{number++}";
                log.Add($"f{frame}: {text} for {ms}");
                movie.C.ShowMessage(text, ms);
                native.C.ShowMessage(text, ms);
            }
            movie.Frame();
            native.Frame();
            string expected = movie.Shown(), shown = native.Shown();
            if (expected.Length > 0) seen++;
            if (shown != expected) Assert.Fail($"frame {frame}\nmovie  {expected}\nnative {shown}\n{string.Join("\n", log.TakeLast(6))}");
        }
        Assert.That(seen, Is.InRange(1500, 5900));
        Assert.That(number, Is.GreaterThan(30));
    }

    /// <summary>Switched to the other form while it comes in or stands, the message goes on where it was and ends at its time; one that
    /// leaves already is gone.</summary>
    [Test, GameData]
    public void GoesOnInTheOtherForm([Values] bool fromNative, [Values(10, 60)] int at)
    {
        Rig one = new(fromNative), same = new(fromNative);
        foreach (var r in new[] { one, same }) r.C.ShowMessage("Maintenance", 2000);
        string before = "";
        for (int frame = 0; frame < 200; frame++)
        {
            if (frame == at) one.Switch();
            one.Frame();
            same.Frame();
            // the time that is left is handed on in whole ms: the end may be a frame off
            string expected = same.Shown();
            Assert.That(one.Shown(), Is.EqualTo(expected).Or.EqualTo(frame > 110 ? before : expected), $"frame {frame}");
            before = expected;
        }
        Assert.That(one.Shown(), Is.Empty);
        one.C.ShowMessage("Again", 0);
        for (int i = 0; i < 5; i++) one.Frame();
        Assert.That(one.Shown(), Does.StartWith("Again@"));
        one.Switch();
        Assert.That((one.Shown(), one.C.Pending), Is.EqualTo(("", ("", 0))));
    }

    /// <summary>The engine's stands where the movie's does.</summary>
    [Test, GameData]
    public void StandsWhereTheMovieDoes()
    {
        Rig movie = new(false), native = new(true);
        foreach (var (w, h) in new[] { (1920, 1080), (1280, 720), (2560, 1080) })
        {
            var places = new List<(double, double)>();
            foreach (var r in new[] { movie, native })
            {
                r.C.ShowMessage("Maintenance", 3000);
                r.Frame();
                (r.H.Player.StageW, r.H.Player.StageH) = (w, h);
                r.C.Layout(w, h);
                var at = (AsDisplayObject)r.H.Entity;
                places.Add((at.x, at.y));
            }
            Assert.That(places[1].Item1, Is.EqualTo(places[0].Item1).Within(1.01), $"{w}x{h} {places[0]} {places[1]}");
            Assert.That(places[1].Item2, Is.EqualTo(places[0].Item2).Within(1.01), $"{w}x{h} {places[0]} {places[1]}");
        }
    }

    /// <summary>While the text stands nothing is drawn again and nothing is allocated.</summary>
    [Test, GameData]
    public void AStandingTextCostsNothing()
    {
        double now = 5000;
        var c = new TopLayerNotifyController { TickMs = () => (uint)now };
        c.LoadMovie = () => Assert.That(new UiHost(NativeTopLayerNotify.NewHost(c).Player, c, HudTests.Model()).Load(), Is.True);
        c.ShowMessage("Maintenance", int.MaxValue);
        for (int i = 0; i < 60; i++) { now += NoticeClock.FrameMs; c.Native.Step(); }
        Assert.That(c.Native.Frame, Is.EqualTo(NativeTopLayerNotify.Stands));
        c.Native.Drawn();
        Assert.That(Alloc.Least(() => { for (int i = 0; i < 600; i++) { now += NoticeClock.FrameMs; c.Native.Step(); } }), Is.Zero);
        Assert.That(c.Native.Dirty, Is.False);
    }

    /// <summary>For the reading aloud of notices: each announcement once, not again in the other form.</summary>
    [Test, GameData]
    public void EachIsToldOnce([Values] bool native)
    {
        var r = new Rig(native);
        var told = new List<string>();
        r.C.MessageShown += told.Add;
        r.C.ShowMessage("one", 3000);
        r.Frame();
        r.C.ShowMessage("two", 3000);
        r.Frame();
        r.Switch();
        for (int k = 0; k < 5; k++) r.Frame();
        Assert.That(r.Shown(), Does.StartWith("two@"));
        Assert.That(told, Is.EqualTo(new[] { "one", "two" }));
    }

    /// <summary>What was drawn is drawn anew once when it is asked for, and not for a room it already has.</summary>
    [Test, GameData]
    public void IsDrawnAnewOnceAndOnlyWhenAsked()
    {
        var r = new Rig(true);
        r.C.ShowMessage("Maintenance", int.MaxValue);
        for (int i = 0; i < 60; i++) r.Frame();
        var part = r.C.Native;
        var room = new Phone.NoticeRoom(2, 1560, 300, 1400, 700, 1200);
        part.PhoneRoom = room;
        Assert.That((part.Dirty, part.TakeAnew(), part.TakeAnew()), Is.EqualTo((true, true, false)));
        part.Drawn();
        part.PhoneRoom = room;
        Assert.That((part.Dirty, part.TakeAnew()), Is.EqualTo((false, false)));
        part.MarkAll();
        Assert.That((part.Dirty, part.TakeAnew()), Is.EqualTo((true, true)));
    }
}
