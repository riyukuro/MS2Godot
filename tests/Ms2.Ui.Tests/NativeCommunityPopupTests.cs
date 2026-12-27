using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The one-line ticker drawn by the engine beside the movie's: the same lines at the same times stand at the same x with the same
/// copies, wait and go alike, and a press opens the address once (<see cref="NativeCommunityPopup"/>).
/// </summary>
[DataFixture]
public class NativeCommunityPopupTests
{
    sealed class Rig
    {
        public readonly CommunityPopupController C;
        public UiHost H;
        public double Now = 100_000;
        public long Seconds = 5000;
        public readonly List<string> Opened = [];
        bool native;

        public Rig(bool native)
        {
            this.native = native;
            C = new CommunityPopupController { TickMs = () => (uint)Now, ServerTime = () => Seconds, OpenUrl = Opened.Add };
            C.LoadMovie = Load;
            C.UnloadMovie = Unload;
            C.Tick(0);
        }

        void Load()
        {
            if (native) H = new UiHost(NativeCommunityPopup.NewHost(C).Player, C, HudTests.Model());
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

        /// <summary>What the option does while a line shows.</summary>
        public void Switch()
        {
            native = !native;
            C.KeepLine();
            Unload();
            Load();
        }

        public void Frame()
        {
            Now += NoticeClock.FrameMs;
            C.Tick(NoticeClock.FrameMs / 1000);
            if (H == null) return;
            if (C.Native is { } n) n.Turn(); else H.Player.Tick();
        }

        public string Shown()
        {
            if (H?.Entity == null) return "";
            if (C.Native is { } n) return n.Root.visible ? $"{n.Text}@{n.X}" : "hidden";
            var field = TooltipTests.TextFields(H.Player.Stage).Single(t => t.InstanceName == "textField");
            return field.parent.visible ? $"{field.Text.TrimEnd('\r', '\n')}@{(int)field.x}" : "hidden";
        }

        /// <summary>A press and a release at a place of the panel.</summary>
        public void Press(double x, double y)
        {
            H.Player.Tick();
            var at = (AsDisplayObject)H.Entity;
            H.Player.MouseMove(at.x + x, at.y + y);
            H.Player.MouseButton(true);
            H.Player.MouseButton(false);
        }
    }

    /// <summary>Lines of all lengths, some waiting for others, over many of their times.</summary>
    [Test, GameData]
    public void SameAsTheMovie([Values(1, 2, 3)] int seed)
    {
        Rig movie = new(false), native = new(true);
        var random = new Random(seed);
        int seen = 0, closed = 0, number = 0;
        for (int frame = 0; frame < 6000; frame++)
        {
            if (random.Next(frame / 1500 % 2 == 0 ? 300 : 1200) == 0)
            {
                string text = $"line {number++} " + string.Join(' ', Enumerable.Repeat("words", random.Next(12)));
                foreach (var r in new[] { movie, native }) r.C.Show(text, $"https://example.com/{number}");
            }
            // the time of a line goes by faster than its frames, else each would take two minutes of them
            if (frame % 6 == 0) { movie.Seconds++; native.Seconds++; }
            movie.Frame();
            native.Frame();
            string expected = movie.Shown(), shown = native.Shown();
            if (expected.Length > 0) seen++; else closed++;
            if (shown != expected) Assert.Fail($"frame {frame}\nmovie  {expected}\nnative {shown}");
            Assert.That((native.C.TextWidth, native.C.Queued, native.C.Current), Is.EqualTo((movie.C.TextWidth, movie.C.Queued, movie.C.Current)));
        }
        Assert.That((seen, closed, number), Is.GreaterThan((1500, 0, 5)));
    }

    /// <summary>Switched to the other form while it comes in or goes round, the line goes on where it was.</summary>
    [Test, GameData]
    public void GoesOnInTheOtherForm([Values] bool fromNative, [Values(60, 700)] int at)
    {
        Rig one = new(fromNative), same = new(fromNative);
        foreach (var r in new[] { one, same }) { r.C.Show("A line of the operators that is longer than its lane is", "https://example.com/a"); r.C.Show("Next", ""); }
        for (int frame = 0; frame < 1200; frame++)
        {
            if (frame == at) one.Switch();
            if (frame == 1000) one.Seconds = same.Seconds += CommunityPopupController.LineSeconds + 1;
            one.Frame();
            same.Frame();
            Assert.That(one.Shown(), Is.EqualTo(same.Shown()), $"frame {frame}");
        }
        Assert.That(one.Shown(), Does.StartWith("Next"));
    }

    [Test, GameData]
    public void StandsWhereTheMovieDoes()
    {
        Rig movie = new(false), native = new(true);
        foreach (var r in new[] { movie, native }) { r.C.Show("A line", ""); r.Frame(); }
        foreach (var (w, h) in new[] { (1920, 1080), (1280, 720), (2560, 1080) })
        {
            var places = new List<(double, double)>();
            foreach (var r in new[] { movie, native })
            {
                (r.H.Player.StageW, r.H.Player.StageH) = (w, h);
                r.C.Layout(w, h);
                var at = (AsDisplayObject)r.H.Entity;
                places.Add((at.x, at.y));
            }
            Assert.That(places[1].Item1, Is.EqualTo(places[0].Item1).Within(1.01), $"{w}x{h} {places[0]} {places[1]}");
            Assert.That(places[1].Item2, Is.EqualTo(places[0].Item2).Within(1.01), $"{w}x{h} {places[0]} {places[1]}");
        }
    }

    /// <summary>A press on the panel opens the address once and ends the line; beside the panel it does nothing.</summary>
    [Test, GameData]
    public void APressOpensTheAddressOnce([Values] bool native)
    {
        var r = new Rig(native);
        r.C.Layout(1920, 1080);
        r.C.Show("A line", "https://example.com/a");
        for (int i = 0; i < 60; i++) r.Frame();
        r.Press(137, 60);
        r.Press(300, 22);
        Assert.That(r.Opened, Is.Empty);
        r.Press(137, 22);
        Assert.That(r.Opened, Is.EqualTo(new[] { "https://example.com/a" }));
        r.Frame();
        Assert.That((r.C.IsOpen, r.H), Is.EqualTo((false, (UiHost)null)));
    }

    /// <summary>A finger's reach is higher than the panel; larger letters lay the line out again at the same words.</summary>
    [Test, GameData]
    public void ReachAndLargerLetters()
    {
        var r = new Rig(true);
        r.C.Show("A line of the operators that is longer than its lane", "https://example.com/a");
        for (int i = 0; i < 600; i++) r.Frame();
        var part = r.C.Native;
        (int width, float x) = (r.C.TextWidth, r.C.X);
        Assert.That(x, Is.Negative);
        part.Letters(24);
        Assert.That(r.C.TextWidth, Is.EqualTo(width * 1.5).Within(width * .06));
        Assert.That(r.C.X / r.C.TextWidth, Is.EqualTo(x / width).Within(.01));
        part.Reach = 65;
        Assert.That((part.At(100, -9), part.At(100, 54)), Is.Not.EqualTo(((object)null, (object)null)));
        Assert.That((part.At(100, -11), part.At(100, 56)), Is.EqualTo(((object)null, (object)null)));
    }

    /// <summary>The line scrolls and the light runs without allocating.</summary>
    [Test, GameData]
    public void ARunningLineAllocatesNothing()
    {
        var r = new Rig(true);
        r.C.Show("A line of the operators", "");
        for (int i = 0; i < 400; i++) r.Frame();
        Assert.That(Alloc.Least(() => { for (int i = 0; i < 600; i++) { r.Now += NoticeClock.FrameMs; r.C.Tick(1 / 60.0); r.C.Native.Step(); r.C.Native.Drawn(); } }), Is.Zero);
    }

    /// <summary>For the reading aloud of notices: each line once, when it comes, not again at its turn or in the other form.</summary>
    [Test, GameData]
    public void EachLineIsToldOnce([Values] bool native)
    {
        var r = new Rig(native);
        var told = new List<string>();
        r.C.MessageShown += told.Add;
        r.C.Show("one", "");
        r.C.Show("two", "");
        for (int k = 0; k < 30; k++) r.Frame();
        r.Switch();
        for (int k = 0; k < 30; k++) r.Frame();
        Assert.That(r.Shown(), Does.StartWith("one"));
        Assert.That(told, Is.EqualTo(new[] { "one", "two" }));
    }

    /// <summary>A finger finds the panel above and below it, through the player: what takes the mouse grows with the reach.</summary>
    [Test, GameData]
    public void AFingersReachWorksThroughTheWindow()
    {
        var r = new Rig(true);
        r.C.Show("A line", "http://a");
        r.Frame();
        r.Press(100, -9);
        Assert.That(r.Opened, Is.Empty);
        r.C.Native.Reach = 65;
        r.Press(100, -9);
        Assert.That(r.Opened, Has.Count.EqualTo(1));
    }

    [Test, GameData]
    public void WithoutALineThereIsNoPanel()
    {
        var r = new Rig(true);
        r.C.Show("first", "");
        r.Frame();
        var part = r.C.Native;
        part.Say("");
        Assert.That(part.Root.visible, Is.False);
        part.Say("a line");
        Assert.That(part.Root.visible, Is.True);
        part.Say("");
        Assert.That(part.Root.visible, Is.False);
    }

    [Test, GameData]
    public void TheSameAgainIsNotDrawnAgain()
    {
        var r = new Rig(true);
        r.C.Show("first", "");
        r.Frame();
        var part = r.C.Native;
        int resized = 0;
        part.Resized += () => resized++;
        part.Letters(20);   // has the line laid out again
        part.Reach = 65;
        part.Say("a line");
        part.Move(12);
        part.Drawn();
        resized = 0;
        part.Say("a line");
        part.Move(12);
        part.Letters(20);
        part.Reach = 65;
        Assert.That((part.Dirty, resized), Is.EqualTo((false, 0)));
    }
}
