using System.Globalization;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The stance gauge drawn by the engine beside the movie's: the same controller is given the same stances, times, steps and stops, and in
/// every frame both show the same (<see cref="NativeStanceBar"/>). Only the Korean version has the gauge.
/// </summary>
[DataFixture]
public class NativeStanceBarTests
{
    /// <summary>What a gauge shows in a frame: the frames of the two timelines, the step and the filled part.</summary>
    readonly record struct Look(int Frame, int Inner, int Step, double Wide)
    {
        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"frame {Frame} inner {Inner} step {Step} fill {Wide:0.00}");
    }

    const double FullWide = 184;

    sealed class Rig
    {
        public readonly StanceBarController C;
        public UiHost H;
        public bool Native;
        public double Now = 1000;

        public Rig(bool native)
        {
            C = new StanceBarController { NowMs = () => (long)Now };
            Load(native);
        }

        void Load(bool native)
        {
            Native = native;
            if (native)
            {
                H = new UiHost(NativeStanceBar.NewHost(C).Player, C, HudTests.Model());
                H.Load();
            }
            else H = HudTests.Load(C, HudTests.Model(), ticks: 0);
            H.Player.Clock = () => Now;
            C.Layout(1920, 1080);
        }

        public void Switch()
        {
            H.Unload();
            C.PartHost?.Release();
            Load(!Native);
        }

        public void Frame(Action<StanceBarController> comes = null)
        {
            Now += 1000.0 / 60;
            comes?.Invoke(C);
            C.Process();
            H.Player.Advance(1000.0 / 60, 1);
        }

        public (double X, double Y) Place { get { var e = (AsDisplayObject)H.Entity; return (e.x, e.y); } }

        public Look? Look()
        {
            if (Native) return C.Bar is { Showing: true } b ? new Look(b.Frame, b.Inner, b.StepShown, b.Share * FullWide) : null;
            var root = (AsMovieClip)H.Entity;
            // the movie's clip stays after a stop, with nothing to be seen of it
            if (!root.visible || root.currentFrame - 1 >= NativeStanceBar.GoneFrame) return null;
            var main = (AsMovieClip)H.FindNamed("m_main");
            int step = Enumerable.Range(1, NativeStanceBar.Steps).Single(i => ((AsDisplayObject)H.FindNamed("m_step" + i)).visible);
            return new Look(root.currentFrame - 1, main.currentFrame - 1, step,
                // more time than the whole makes its mask wider than the gauge is
                Math.Min(FullWide, ((AsDisplayObject)H.FindNamed("m_mask")).width));
        }
    }

    static bool Here => DataSets.Name != "gms2";

    /// <param name="slack">Frames the two may be apart.</param>
    static void Same(Rig[] rigs, List<Look?>[] seen, string after, double perFrame, int slack = 1)
    {
        for (int i = 0; i < 2; i++)
        {
            seen[i].Insert(0, rigs[i].Look());
            if (seen[i].Count > slack + 1) seen[i].RemoveAt(slack + 1);
        }
        bool Alike(Look? a, Look? b) => a is { } m && b is { } n ? Math.Abs(m.Frame - n.Frame) <= slack && Math.Abs(m.Inner - n.Inner) <= slack && m.Step == n.Step && Math.Abs(m.Wide - n.Wide) <= perFrame * slack + 0.1 : a == null && b == null;
        if (!seen[0].Any(m => Alike(m, seen[1][0])) && !seen[1].Any(n => Alike(seen[0][0], n)))
            Assert.Fail($"after {after}\nmovie: {seen[0][0]?.ToString() ?? "nothing"}\nours:  {seen[1][0]?.ToString() ?? "nothing"}");
    }

    [Test, GameData]
    public void TheGaugeShowsWhatTheMoviesDoesInEveryFrame()
    {
        if (!Here) return;
        var rigs = new[] { new Rig(false), new Rig(true) };
        Assert.That(rigs[1].Place, Is.EqualTo(rigs[0].Place), "both stand at the same place");
        var seen = new[] { new List<Look?>(), new List<Look?>() };
        double shortest = 1e9;
        void Do(string what, int frames, Action<StanceBarController> comes, double lasts = 1e9)
        {
            shortest = Math.Min(shortest, lasts);
            for (int f = 0; f < frames; f++)
            {
                foreach (var r in rigs) r.Frame(f == 0 ? comes : null);
                Same(rigs, seen, $"{what}, frame {f}", FullWide * 2 * (1000.0 / 60) / shortest);
            }
        }
        Do("nothing", 3, null);
        Do("start 1000 of 2000", 100, c => c.StartStance(1000, 2000), 1000);
        Do("start 2000 of 2000", 30, c => c.StartStance(2000, 2000));
        Do("step 2", 90, c => c.UpdateStep(2));
        Do("time 2000", 20, c => c.UpdateTime(2000));
        Do("step 3", 100, c => c.UpdateStep(3));
        Do("step 1", 5, c => c.UpdateStep(1));
        Do("again", 20, c => c.RestartStance(2000, 2000));
        Do("time beyond the whole", 10, c => c.UpdateTime(3000));
        Do("stop", 70, c => c.StopStance());
        Do("start 500 of 2000", 10, c => c.StartStance(500, 2000), 500);
        Do("field left", 60, c => c.ResetForFieldUnload());
        Do("a stance without time", 20, c => c.StartStance(0, 2000));
        Do("start and stop", 60, c => { c.StartStance(2000, 2000); c.StopStance(); });
        // given in the frame a stance begins in, a time is lost in the movie; ours takes it
        Do("a stance", 2, c => c.StartStance(3000, 4000));
        Do("its time", 60, c => c.UpdateTime(1000), 1000);
        Do("two times at once", 60, c => { c.UpdateTime(1000); c.UpdateTime(3000); });
        Do("stop at the end", 60, c => c.StopStance());
        Assert.That(rigs[1].Look(), Is.Null);
    }

    [Test, GameData]
    public void ARunningGaugeGoesOnInTheOtherForm([Values] bool native)
    {
        if (!Here) return;
        var r = new Rig(native);
        r.Frame(c => c.StartStance(4000, 4000));
        r.Frame(c => c.UpdateStep(2));
        for (int f = 0; f < 118; f++) r.Frame();
        double before = r.Look().Value.Wide;
        r.Switch();
        for (int f = 0; f < 6; f++) r.Frame();
        var now = r.Look();
        Assert.That(now, Is.Not.Null);
        Assert.That(now.Value.Step, Is.EqualTo(2));
        Assert.That(now.Value.Wide, Is.EqualTo(before).Within(FullWide * 9 / 240));
        r.Frame(c => c.StopStance());
        for (int f = 0; f < 40; f++) r.Frame();
        Assert.That(r.Look(), Is.Null);
        r.Switch();
        for (int f = 0; f < 3; f++) r.Frame();
        Assert.That(r.Look(), Is.Null, "a stopped one does not come back");
    }

    [Test, GameData]
    public void AGaugeAtRestAsksForNothing()
    {
        if (!Here) return;
        var r = new Rig(true);
        r.Frame(c => c.StartStance(500, 2000));
        for (int f = 0; f < 120; f++) r.Frame();
        var bar = r.C.Bar;
        Assert.That((bar.Showing, bar.Share), Is.EqualTo((true, 0d)), "an empty gauge stays until the stance ends");
        bar.TakeMarks();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int f = 0; f < 200; f++) { r.Now += 1000.0 / 60; r.C.Process(); }
        long made = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That((bar.Marked, made), Is.EqualTo((NativeStanceBar.Marks.None, 0L)));
    }

    [GameData, TestCase(1280, 720), TestCase(1837, 1034), TestCase(1920, 1080), TestCase(3840, 1600), TestCase(1024, 768), TestCase(1920, 1000), TestCase(1920, 900), TestCase(1920, 1200)]
    public void ItStandsWhereTheMoviePutsItself(double w, double h)
    {
        if (!Here) return;
        var at = new List<(double, double)>();
        foreach (bool native in new[] { false, true })
        {
            var r = new Rig(native);
            (r.H.Player.StageW, r.H.Player.StageH) = (w, h);
            r.C.Layout(w, h);
            var e = (AsDisplayObject)r.H.Entity;
            at.Add((e.x, e.y));
        }
        TestContext.Out.WriteLine($"{w}x{h}: {at[0]} {at[1]}");
        Assert.That(at[1], Is.EqualTo(at[0]));
    }
}
