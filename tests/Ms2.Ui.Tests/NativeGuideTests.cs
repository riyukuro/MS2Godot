using Ms2.Avm2.Flash;
using Ms2.Ui.Guide;
using Ms2.Ui.Hud;
using NUnit.Framework;
using Spot = Ms2.Ui.Hud.NativeGuide.Spot;

namespace Ms2.Ui.Tests;

/// <summary>The guide drawn by the engine: what stands where and takes a press, on a PC and on a phone.</summary>
[DataFixture]
public class NativeGuideTests
{
    /// <summary>Letters ten units wide.</summary>
    sealed class Letters : IGuideMeasure
    {
        public double Words(bool tutorial, string html) => html.Length * 10;
        public double KeyName(string key) => key.Length * 10;
        public double Sign(string name) => 40;
        public (double W, double H) Balloon(string words) => (words.Length * 10, 30);
        public double Tip(string html) => 60;
    }

    double tick;

    (GuideEventController C, NativeGuide N) Open(double w = 1920, double h = 1080, bool phone = false)
    {
        tick = 0;
        var c = new GuideEventController { NowMs = () => (uint)tick, ProjectWorld = static v => (v.X, v.Y), SystemSound = static _ => { }, Strings = GuideStrings.Shared(TestData.Packs(DataSets.Dir()), "en") };
        NativeGuide.NewHost(c);
        (c.PartHost.Player.StageW, c.PartHost.Player.StageH) = (w, h);
        Assert.That(new UiHost(c.PartHost.Player, c, HudTests.Model()).Load(), Is.True);
        var n = c.Native;
        n.Measure = new Letters();
        n.Phone = phone;
        n.SkipWord = "SKIP";
        if (phone) { n.LineBox(600, 60); n.SeatAt((100, 10, 1), (100, 300, 1), 1); }
        return (c, n);
    }

    void Run(GuideEventController c, int frames)
    {
        for (int i = 0; i < frames; i++) { tick += 1000.0 / 60; c.Process(); c.PartHost.Player.Tick(); }
    }

    static void Click(GuideEventController c, RectD at) => c.PartHost.Player.Click(at.X + at.W / 2, at.Y + at.H / 2);

    const int Line = 5051, Panel = 2030, Tip = 61030, Balloon = 10012053;

    [Test, GameData]
    public void ALineComesStandsAndGoesAndTakesNoPressOnAPc()
    {
        var (c, n) = Open();
        c.ShowTutorial(7, Line, true);
        Run(c, 60);
        Assert.That((n.Shown.Tutorial, n.Shown.Pieces.Count > 0, n.LineSeat.Y, c.LineUp), Is.EqualTo((true, true, 108.0, true)));
        for (int y = 0; y < 1080; y += 20) for (int x = 0; x < 1920; x += 40) Assert.That(n.At(x, y), Is.Null, "the game below takes the mouse");
        c.HideTutorial(3);
        Run(c, 60);
        Assert.That(n.Shown, Is.Not.Null, "another guide's line");
        c.HideTutorial(7);
        Run(c, 60);
        Assert.That((n.Shown, n.Any), Is.EqualTo(((NativeGuide.Line)null, false)));
        c.ShowSummary(7, Panel, 500);
        Run(c, 20);
        Assert.That(n.Shown.Tutorial, Is.False);
        Run(c, 120);
        Assert.That(n.Any, Is.False, "its time is up");
    }

    [Test, GameData]
    public void OnAPhoneAButtonSkipsOneLine()
    {
        var (c, n) = Open(phone: true);
        c.ShowTutorial(7, Line, true);
        Run(c, 5);
        Assert.That(n.Takes(Spot.Skip), Is.False, "it still opens");
        Run(c, 60);
        Assert.That(c.Skipping, Is.False);
        Click(c, n.PlaceOf(Spot.Skip));
        Assert.That(c.Skipping, Is.True);
        c.ShowTutorial(7, Line, false);
        Assert.That(c.Skipping, Is.False, "the next line is not skipped by the same press");
        Run(c, 60);
        Click(c, n.PlaceOf(Spot.Skip));
        Run(c, 60);
        Assert.That(c.Skipping, Is.False, "nobody took it");
        c.HideTutorial(7);
        c.ShowSummary(7, Panel);
        Run(c, 60);
        Assert.That(n.Takes(Spot.Skip), Is.False, "a panel is not skipped");
    }

    [Test, GameData]
    public void WhatStoodComesAgainInANewDrawing()
    {
        var (c, _) = Open();
        c.ShowTutorial(7, Line, true);
        c.QueueOrShowTextTip(1, Tip);
        Run(c, 60);
        NativeGuide.NewHost(c);
        Assert.That(new UiHost(c.PartHost.Player, c, HudTests.Model()).Load(), Is.True);
        c.Native.Measure = new Letters();
        Assert.That((c.Native.Shown, c.Native.ShownTip == null), Is.EqualTo(((NativeGuide.Line)null, true)));
        c.ShowAgain();
        Run(c, 1);
        Assert.That((c.Native.Shown?.Tutorial, c.Native.ShownTip != null), Is.EqualTo((true, true)));
    }

    [Test, GameData]
    public void ATipIsClosedByItsButtonAndAFingerNeedsNotHitItExactly([Values] bool phone)
    {
        var (c, n) = Open(phone: phone);
        c.QueueOrShowTextTip(1, Tip);
        c.QueueOrShowTextTip(2, Tip);
        Run(c, 60);
        Assert.That(c.IsTextTipShowing, Is.True);
        Click(c, new RectD(n.PlaceOf(Spot.Tip).X, n.PlaceOf(Spot.Tip).Y, 40, 40));
        Assert.That(c.IsTextTipShowing, Is.True, "beside the button");
        var press = n.ClosePress;
        // all over it, also where it lies over the tip
        foreach (var (x, y) in new[] { (.05, .05), (.5, .5), (.95, .05), (.95, .7), (.1, .7) })
            if (phone) Assert.That(n.At(press.X + press.W * x, press.Y + press.H * y), Is.EqualTo(Spot.Close));
        Click(c, press);
        Run(c, 70);
        Assert.That(c.IsTextTipShowing, Is.True, "the one that waited");
        // on a phone at its corner outside the tip
        press = n.ClosePress;
        Click(c, phone ? new RectD(press.X + press.W - 6, press.Y + 2, 4, 4) : press);
        Run(c, 70);
        Assert.That((c.IsTextTipShowing, n.Any), Is.EqualTo((false, false)));
    }

    [Test, GameData]
    public void ABalloonStaysOnTheScreenWithItsTipOnTheTarget([Values(0, 1, 2, 3)] int side)
    {
        var (c, n) = Open();
        int id = 0;
        foreach (float x in new[] { 200f, 960, 1720 })
            foreach (float y in new[] { 150f, 540, 930 })
            {
                c.AddArrow(new GuideArrow(++id, new(x, y, 0), side, 1, Balloon));
                Run(c, 3);
                var a = n.Arrows[^1];
                Assert.That((a.Seen, a.Target), Is.EqualTo((true, ((double, double)?)(x, y))));
                Assert.That(a.X >= 0 && a.Y >= 0 && a.X + a.W <= 1920 && a.Y + a.H <= 1080, Is.True, $"({a.X}, {a.Y}) {a.W}x{a.H} for {x}, {y}");
                c.ReleaseArrow(id);
            }
        Assert.That(n.Any, Is.False);
    }

    [Test, GameData]
    public void ABalloonThatWentToTheOtherSideComesBackWhenItsTargetLeavesTheScreen()
    {
        var (c, n) = Open();
        double y = 1040;
        c.ProjectWorld = v => (v.X, y);
        c.AddArrow(new GuideArrow(1, new(900, 0, 0), 0, 1, Balloon));
        Run(c, 3);
        Assert.That(n.Arrows[0].Side, Is.EqualTo(2), "no room under the target");
        y = 1500;
        Run(c, 3);
        Assert.That(n.Arrows[0].Side, Is.EqualTo(0));
    }

    [Test, GameData]
    public void ATutorialsEndLeavesAPanel()
    {
        var (c, n) = Open();
        c.ShowSummary(7, Panel);
        Run(c, 60);
        c.HideTutorial(7);
        Run(c, 1);
        Assert.That(n.Shown?.Leaving, Is.False);
        c.HideSummary(0);
        Run(c, 1);
        Assert.That(n.Shown?.Leaving, Is.True);
    }

    [Test, GameData]
    public void UnderAPhonesWindowOnlyArrowsAreLeft()
    {
        var (c, n) = Open(phone: true);
        c.ShowTutorial(7, Line, true);
        c.QueueOrShowTextTip(1, Tip);
        c.AddArrow(new GuideArrow(1, new(900, 500, 0), 0, 1, Balloon));
        Run(c, 60);
        Assert.That((n.Takes(Spot.Skip), n.Takes(Spot.Close), n.Points), Is.EqualTo((true, true, true)));
        n.OnlyArrows = true;
        Assert.That((n.Takes(Spot.Skip), n.Takes(Spot.Close), n.Takes(Spot.Tip), n.Points), Is.EqualTo((false, false, false, true)));
        Click(c, n.ClosePress);
        n.OnlyArrows = false;
        Assert.That((n.Takes(Spot.Skip), c.IsTextTipShowing), Is.EqualTo((true, true)));
    }

    /// <summary>As in the movie, where all of them begin anew when one is added.</summary>
    [Test, GameData]
    public void BalloonsSwingTogether()
    {
        var (c, n) = Open();
        c.AddArrow(new GuideArrow(1, new(900, 500, 0), 0, 1, Balloon));
        Run(c, 12);
        Assert.That(n.Arrows[0].Frame, Is.GreaterThan(5));
        c.AddArrow(new GuideArrow(2, new(600, 500, 0), 2, 1, Balloon));
        Assert.That(n.Arrows.Select(static a => a.Frame), Is.EqualTo(new[] { 0, 0 }));
        Run(c, 3);
        Assert.That(n.Arrows[0].Frame, Is.EqualTo(n.Arrows[1].Frame).And.GreaterThan(0));
    }

    [Test, GameData]
    public void NothingIsDoneAtRestAndNothingAllocatedWhileItMoves()
    {
        var (c, n) = Open();
        Run(c, 10);
        n.Drawn();
        void Steps() { for (int i = 0; i < 100; i++) { tick += 16; n.Step(); } }
        Assert.That((Alloc.Least(Steps), n.Dirty), Is.EqualTo((0L, false)));
        c.AddArrow(new GuideArrow(1, new(900, 500, 0), 0, 1, Balloon));
        c.ShowTutorial(7, Line, true);
        Run(c, 60);
        Assert.That(Alloc.Least(Steps), Is.Zero);
    }

    [TestCase("Go on, now.", "Go |on, |now.")]
    [TestCase("a <font color='#fff'>red one</font> b", "a |<font color='#fff'>red </font>|<font color='#fff'>one</font> |b")]
    [TestCase("one<br>two\nthree", "one|\n|two|\n|three")]
    [TestCase("\u4f60\u597d\u3002\u8d70", "\u4f60|\u597d\u3002|\u8d70")]
    public void ALineIsCutWhereARowMayEnd(string html, string words) => Assert.That(string.Join('|', GuideWords.Split(html)), Is.EqualTo(words));
}
