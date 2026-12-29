using Ms2.Avm2;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The float game's rule against runs recorded on the movie: the keys with the frame (60 a second) of each press (+) and release (-),
/// how many frames were recorded, the frame it was lost in (-1: not), the frames the float came into or left the goal in, and its height in
/// every 45th frame from the 20th on and in the last.</summary>
[TestFixture]
public class FloatGameTests
{
    static List<(double At, bool Down)> KeysOf(string keys)
    {
        var found = new List<(double, bool)>();
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(keys, @"(\d+)([+-])"))
            found.Add((int.Parse(m.Groups[1].Value) / 60.0, m.Groups[2].Value == "+"));
        return found;
    }

    /// <summary>Plays the keys on a display of that many pictures a second, up to the end of <paramref name="frames"/> frames.</summary>
    static void Play(FloatGame g, string keys, int frames, double fps, Action<int> after = null)
    {
        var events = KeysOf(keys);
        int next = 0;
        g.Advance(0);
        double end = frames / 60.0;
        for (int i = 1; ; i++)
        {
            double now = Math.Min(i / fps, end);
            for (; next < events.Count && events[next].At < now - 1e-9; next++)
                if (events[next].Down) g.Press(events[next].At); else g.Release(events[next].At);
            g.Advance(now);
            after?.Invoke(i);
            if (now >= end) return;
        }
    }

    [TestCase(0, 0, "", 89, 88, "47 71", new[] { 18.428, 99.34, 153.34 })]
    [TestCase(1, 0, "", 62, 61, "37 52", new[] { 21.284, 153.02 })]
    [TestCase(2, 0, "", 53, 52, "33 45", new[] { 24.14, 152.736 })]
    [TestCase(3, 0, "", 47, 46, "29 41", new[] { 26.996, 144.506 })]
    [TestCase(0, 1, "", 89, 88, "50 69", new[] { 18.428, 99.34, 153.34 })]
    [TestCase(0, 2, "", 89, 88, "52 67", new[] { 18.428, 99.34, 153.34 })]
    [TestCase(0, 3, "", 89, 88, "55 65", new[] { 18.428, 99.34, 153.34 })]
    [TestCase(0, 4, "", 89, 88, "57 63", new[] { 18.428, 99.34, 153.34 })]
    [TestCase(1, 3, "", 62, 61, "41 49", new[] { 21.284, 153.02 })]
    [TestCase(2, 4, "", 53, 52, "38 41", new[] { 24.14, 152.736 })]
    [TestCase(0, 1, "30+", 330, -1, "", new[] { 18.428, 8.874, 8.874, 8.874, 8.874, 8.874, 8.874, 8.874 })]
    [TestCase(0, 1, "30+31-", 117, 116, "69 97", new[] { 18.428, 56.954, 139.998, 151.998 })]
    [TestCase(0, 1, "30+40-50+60-70+80-90+100-", 197, 196, "157 177", new[] { 18.428, 9.53, 8.797, 59.857, 153.137 })]
    [TestCase(2, 3, "30+40-50+60-70+80-90+100-", 164, 163, "146 152", new[] { 24.14, 21.251, 8.878, 116.178, 153.218 })]
    [TestCase(0, 1, "5+15-25+35-45+55-65+75-85+95-105+115-125+135-145+155-165+175-185+195-", 293, 292, "254 274", new[] { 4.024, 4.024, 4.024, 4.024, 4.024, 47.047, 148.364, 151.364 })]
    [TestCase(1, 1, "40+", 330, -1, "39 44", new[] { 21.284, 40.762, 9.826, 9.826, 9.826, 9.826, 9.826, 9.826 })]
    [TestCase(1, 2, "40+", 330, -1, "", new[] { 21.284, 40.762, 9.826, 9.826, 9.826, 9.826, 9.826, 9.826 })]
    [TestCase(2, 1, "40+", 330, -1, "34 67", new[] { 24.14, 60.808, 10.42, 10.42, 10.42, 10.42, 10.42, 10.42 })]
    [TestCase(3, 1, "40+", 330, -1, "31 76", new[] { 26.996, 80.854, 11.521, 11.521, 11.521, 11.521, 11.521, 11.521 })]
    [TestCase(0, 1, "30+40-60+", 330, -1, "", new[] { 18.428, 23.688, 9.492, 9.492, 9.492, 9.492, 9.492, 9.492 })]
    [TestCase(0, 1, "30+40-55+65-85+", 330, -1, "", new[] { 18.428, 14.788, 9.471, 9.471, 9.471, 9.471, 9.471, 9.471 })]
    [TestCase(2, 1, "30+50-53+63-", 126, 125, "106 117", new[] { 24.14, 8.693, 76.513, 153.033 })]
    [TestCase(0, 0, "10+13-26+28-41+43-56+58-71+73-86+88-101+103-", 200, 199, "157 182", new[] { 8.163, 8.686, 8.672, 55.6, 153.012 })]
    [TestCase(3, 2, "20+23-36+38-51+53-64+66-79+81-94+96-", 155, 154, "139 146", new[] { 23.775, 11.002, 10.731, 153.209 })]
    [TestCase(1, 4, "24+28-44+48-64+68-84+88-104+108-124+128-", 198, 197, "179 184", new[] { 21.284, 20.306, 13.805, 25.296, 148.117 })]
    [TestCase(0, 1, "35+36-37+38-39+40-41+42-43+", 330, -1, "", new[] { 18.428, 9.684, 9.684, 9.684, 9.684, 9.684, 9.684, 9.684 })]
    [TestCase(3, 1, "30+120-150+152-", 207, 206, "187 199", new[] { 26.996, 15.248, 9.284, 28.37, 116.254, 145.421 })]
    public void TheFloatMovesAsRecorded(int size, int rank, string keys, int frames, int lost, string crossed, double[] heights)
    {
        var g = new FloatGame(size, rank);
        var ys = new List<double>();
        var crossings = new List<int>();
        int ended = -1;
        g.Crossed += _ => crossings.Add(g.Frames - 1);
        g.Ended += () => ended = g.Frames - 1;
        Play(g, keys, frames, 60, _ => ys.Add(g.Y));
        Assert.That(string.Join(' ', crossings), Is.EqualTo(crossed), "in and out of the goal");
        int n = 0;
        for (int i = 20; i < frames; i += 45, n++) Assert.That(ys[i], Is.EqualTo(heights[n]).Within(.02), $"height in frame {i}");
        Assert.That(ys[^1], Is.EqualTo(heights[^1]).Within(.02), "the last height");
        Assert.That(ended >= 0, Is.EqualTo(lost >= 0), $"lost in {ended}");
        if (lost >= 0) Assert.That(ended, Is.EqualTo(lost).Within(1), "the frame it is lost in");
    }

    [TestCase(30)]
    [TestCase(41.7)]
    [TestCase(144)]
    [TestCase(300)]
    public void TheSamePressesEndTheSameAtAnyFrameRate(double fps)
    {
        const string keys = "7+18-29+41-52+63-77+88-101+113-126+137-149+161-175+186-199+211-223+";
        for (int size = 0; size <= FloatGame.MostSize; size++)
        {
            var (a, b) = (new FloatGame(size, 1), new FloatGame(size, 1));
            var (ofA, ofB) = (new List<(int, bool)>(), new List<(int, bool)>());
            a.Crossed += w => ofA.Add((a.Frames, w));
            b.Crossed += w => ofB.Add((b.Frames, w));
            Play(a, keys, 300, 60);
            Play(b, keys, 300, fps);
            Assert.That((b.Y, b.Lost, b.InGoal, b.Frames), Is.EqualTo((a.Y, a.Lost, a.InGoal, a.Frames)), $"size {size}");
            Assert.That(ofB, Is.EqualTo(ofA));
        }
    }

    [Test]
    public void ALongStopOfTheDisplayDoesNotLoseTheGame()
    {
        var g = new FloatGame(3, 0);
        g.Advance(100);
        g.Advance(100.05);
        g.Advance(160);
        Assert.That(g.Lost, Is.False);
        Assert.That(g.Frames, Is.EqualTo(3 + (int)(FloatGame.LongestStep * 60)));
    }

    [Test]
    public void TheSlowPictureThatOpensTheWindowTakesNoTimeFromTheGame()
    {
        var g = new FloatGame(FloatGame.MostSize, 0);
        g.Advance(100);
        g.Advance(100.4);
        Assert.That(g.Frames, Is.EqualTo(3));
        g.Advance(100.5);
        Assert.That(g.Frames, Is.EqualTo(9), "from then on it goes by the clock");
    }

    /// <summary>A player who answers what is seen a while later: sees where the float is and how fast it goes, and holds the key while it is on
    /// its way under the goal's middle. The part of the five seconds it is in the goal, 0 for a lost game.</summary>
    static double Fisher(int size, int rank, double fps, double answers)
    {
        var g = new FloatGame(size, rank);
        var seen = new List<(double At, double Y)>();
        var plans = new Queue<(double At, bool Hold)>();
        bool down = false;
        int inGoal = 0, pictures = (int)(5 * fps);
        g.Advance(0);
        for (int i = 1; i <= pictures; i++)
        {
            double now = i / fps;
            g.Advance(now);
            seen.Add((now, g.Y));
            var from = seen.FindLast(p => now - p.At >= .05 - 1e-9);
            double speed = from.At > 0 ? (g.Y - from.Y) / (now - from.At) : 0;
            plans.Enqueue((now + answers, g.Y + 14.35 + speed * answers > g.GoalY + g.GoalHeight / 2));
            while (plans.Count > 0 && plans.Peek().At <= now + 1e-9)
            {
                bool hold = plans.Dequeue().Hold;
                if (hold == down) continue;
                down = hold;
                if (down) g.Press(now); else g.Release(now);
            }
            if (g.InGoal) inGoal++;
        }
        return g.Lost ? 0 : (double)inGoal / pictures;
    }

    /// <summary>A slow display or a late hand (a fifth of a second) does not take the fish away.</summary>
    [Test]
    public void EveryFishCanBeCaughtAt30PicturesASecond([Values(0, 1, 2, 3)] int size, [Values(0, 1, 2, 3, 4)] int rank)
    {
        double slow = Fisher(size, rank, 30, .2), quick = Fisher(size, rank, 144, .2);
        Assert.That(slow, Is.GreaterThan(.35).And.GreaterThan(quick - .2), $"{slow:F2} of the time in the goal, {quick:F2} at 144");
    }

    [Test]
    public void AReleaseWithoutAPressAndNumbersOutsideTheTablesDoNothing()
    {
        var g = new FloatGame(9, 9);
        g.Release(0);
        g.Advance(.2);
        var same = new FloatGame(FloatGame.MostSize, FloatGame.MostRank);
        same.Advance(0);
        same.Advance(.2);
        Assert.That((g.Y, g.GoalY, g.GoalHeight), Is.EqualTo((same.Y, 90.0, 16.0)));
    }

    [Test]
    public void TheRuleAllocatesNothing()
    {
        var g = new FloatGame(1, 1);
        g.Advance(0);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 1; i < 600; i++)
        {
            if (i % 40 == 0) g.Press(i / 60.0);
            if (i % 40 == 14) g.Release(i / 60.0);
            g.Advance(i / 60.0);
        }
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
    }
}

/// <summary>The float game's window drawn by the engine: where it stands, and what its controller makes of the game.</summary>
[DataFixture]
public class FloatWindowTests
{
    sealed class Rig
    {
        public readonly FishingFloatDialogController C = new();
        public readonly List<string> Sounds = new();
        public readonly List<(int, bool)> Loops = new();
        public readonly UiHost Host;
        public double Now = 50;
        public int Fails;

        public Rig(bool drawn)
        {
            C.ActionKeyName = (_, _) => "Space";
            C.Seconds = () => Now;
            C.FailMinigame = () => Fails++;
            C.PlaySystemSound += Sounds.Add;
            C.LoopSound += (i, on) => Loops.Add((i, on));
            if (drawn) Host = new UiHost(NativeFloatGame.NewHost(C).Player, C, new UiModel(GameTables.Shared(TestData.Packs(DataSets.Dir()), "en")));
            else
            {
                var (_, p) = TestData.Movies(TestData.Packs(DataSets.Dir())).Open(C.Movie, r => r.Budget = 20_000_000);
                (p.StageW, p.StageH) = (1920, 1080);
                Host = new UiHost(p, C, new UiModel(GameTables.Shared(TestData.Packs(DataSets.Dir()), "en")));
            }
            Assert.That(Host.Load(), Is.True);
            Run(40);
        }

        public void Run(int frames) { for (int i = 0; i < frames; i++) Host.Player.Tick(); }
        public void Play(double seconds) { for (double t = 0; t < seconds; t += .01) { Now += .01; C.Update(); } }
    }

    [Test]
    [GameData]
    public void ItStandsWhereItsMovieStands()
    {
        var (movie, drawn) = (new Rig(false).Host, new Rig(true).Host);
        foreach (var (w, h) in new[] { (1922, 1082), (1282, 722), (2562, 1442), (3842, 1602) })
        {
            foreach (var host in new[] { movie, drawn }) { (host.Player.StageW, host.Player.StageH) = (w, h); host.Controller.Layout(w, h); }
            foreach (var property in new[] { "x", "y" })
                Assert.That(Rt.ToNumber(drawn.Get(drawn.Entity, property)), Is.EqualTo(Rt.ToNumber(movie.Get(movie.Entity, property))).Within(1), $"{property} at {w} x {h}");
        }
    }

    [Test]
    [GameData]
    public void TheHeldKeyKeepsTheFloatUpAndTheGoalCounts()
    {
        var r = new Rig(true);
        r.C.Update();
        Assert.That((r.C.Float.Key, r.C.GetResult()), Is.EqualTo(("Space", false)));
        r.Play(1);
        Assert.That(r.C.GetResult(), Is.True, "sunk into the goal");
        Assert.That(r.Loops, Is.EqualTo(new[] { (0, true), (2, true) }), "the blue loop in the goal");
        Assert.That(r.C.ActionKeyEvent(true), Is.True);
        r.Play(3);
        Assert.That((r.C.GetResult(), r.Fails, r.C.Float.Game.Lost), Is.EqualTo((false, 0, false)), "held over the goal");
        Assert.That(r.Loops[^1], Is.EqualTo((1, true)), "the red loop outside");
    }

    [Test]
    [GameData]
    public void ALostGameIsToldOnceAndCloses()
    {
        var r = new Rig(true);
        r.C.Update();
        r.Play(5);
        Assert.That((r.Fails, r.C.GetResult()), Is.EqualTo((1, false)));
        Assert.That(r.Sounds, Is.EqualTo(new[] { FishingFloatDialogController.ActionPopupSound, FishingFloatDialogController.ActionFailSound }));
        double y = r.C.Float.Game.Y;
        r.C.ActionKeyEvent(true);
        r.Run(60);
        r.Play(1);
        Assert.That((r.C.IsClosed, r.Fails, r.C.Float.Game.Y), Is.EqualTo((true, 1, y)));
        for (int i = 0; i < 3; i++) Assert.That(r.C.LoopPlaying(i), Is.False);
    }

    [Test]
    [GameData]
    public void OnceClosedTheFloatStaysWhereItIs()
    {
        var r = new Rig(true);
        r.C.Update();
        r.Play(.5);
        r.C.Close();
        double y = r.C.Float.Game.Y;
        r.Play(3);
        Assert.That((r.C.Float.Game.Y, r.Fails), Is.EqualTo((y, 0)));
    }

    [TestCase(3120, 1440, 1.6f)]
    [TestCase(1280, 720, .8f)]
    public void APhoneHasItLargerInTheMiddleOfTheScreen(int w, int h, float pc)
    {
        var at = NativeFloatGame.OnPhone(w, h, pc, 960, 540);
        var water = at.Of(new Ms2.Ui.Touch.FitBox(960, 540, 42, 196));
        Assert.That(water.H, Is.InRange(h * .44, h * .46));
        Assert.That(water.Y + water.H / 2, Is.EqualTo(h / 2f).Within(1));
        Assert.That(water.X, Is.EqualTo(w / 2f).Within(1));
    }
}
