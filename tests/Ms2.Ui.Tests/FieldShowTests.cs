using Ms2.Avm2.Flash;
using Ms2.Quest;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The banners over the field drawn without their movies: when each part comes, how long it stands, and what a call does to the one before
/// it. The frames are those measured on the running movies.</summary>
[DataFixture]
public class FieldShowTests
{
    sealed class Rig<T> where T : UiController
    {
        public T C;
        public double Now = 5000;
        public Action Step;
        public void Go(int frames) { for (int i = 0; i < frames; i++) { Now += 1000.0 / 60; Step(); } }
        /// <summary>Frames until <paramref name="done"/>.</summary>
        public int Until(Func<bool> done, int most = 2000) { int n = 0; while (!done() && n < most) { Go(1); n++; } return n; }
    }

    static void Load(UiController c, NativePartHost host, double w = 1920, double h = 1080)
    {
        (host.Player.StageW, host.Player.StageH) = (w, h);
        var model = HudTests.Model();
        model.HasLocalPlayer = true;
        Assert.That(new UiHost(host.Player, c, model).Load(), Is.True);
        c.LayoutAndClear(w, h);
    }

    static Rig<EventIntroduceController> Introduction()
    {
        var g = new Rig<EventIntroduceController> { C = new() };
        g.C.TickMs = () => (uint)g.Now;
        Load(g.C, NativeEventIntroduce.NewHost(g.C));
        g.Step = () => g.C.Native.Step();
        return g;
    }

    [Test, GameData]
    public void ARoundComesInStandsForItsTimeAndGoes()
    {
        var g = Introduction();
        var n = g.C.Native;
        Assert.That((n.Frame, n.Root.visible), Is.EqualTo((-1, false)));
        g.C.OnRound(5, 1000);
        Assert.That((n.Clip, n.Number, n.Left, n.Frame, n.Root.visible), Is.EqualTo((NativeEventIntroduce.Round, 5, 0d, 0, true)));
        g.Go(29);
        Assert.That(n.Frame, Is.EqualTo(n.Goes - 1));
        g.Go(25);
        Assert.That((n.Frame, n.Age), Is.EqualTo((n.Goes - 1, 54)), "it stands, and its lights go on");
        Assert.That(g.Until(() => n.Frame != n.Goes - 1), Is.InRange(5, 7));
        Assert.That(n.Frame, Is.EqualTo(n.Goes + 1));
        Assert.That(g.Until(() => n.Frame < 0), Is.LessThan(5));
        Assert.That(n.Root.visible, Is.False);
    }

    [Test, GameData]
    public void TheNextIntroductionTakesThePlaceOfTheLast()
    {
        var g = Introduction();
        g.C.OnRound(12, 9000);
        g.Go(40);
        Assert.That(g.C.Native.Left, Is.LessThan(0), "two digits stand further left");
        g.C.OnPerfect(500);
        Assert.That((g.C.Native.Clip, g.C.Native.Look, g.C.Native.Frame, g.C.Native.Left), Is.EqualTo((NativeEventIntroduce.Result, "perfect", 0, 0d)));
        g.Go(20);
        g.C.OnFight(0);
        Assert.That(g.Until(() => g.C.Native.Frame < 0), Is.LessThan(8), "no time at all: it goes with its first frame");
    }

    [Test, GameData]
    public void AnIntroductionGoesOnInItsOtherForm()
    {
        var g = Introduction();
        g.C.OnRound(7, 3000);
        g.Go(60);
        Load(g.C, NativeEventIntroduce.NewHost(g.C));
        Assert.That((g.C.Native.Number, g.C.Native.Frame), Is.EqualTo((7, 0)));
        Assert.That(g.Until(() => g.C.Native.Frame < 0), Is.InRange(120, 127), "for what was left of its time");
        Load(g.C, NativeEventIntroduce.NewHost(g.C));
        Assert.That(g.C.Native.Frame, Is.EqualTo(-1));
    }

    [Test, GameData]
    public void AnIntroductionDoesNotFollowThePlayerIntoTheNextField()
    {
        var g = Introduction();
        g.C.OnRound(3, 60000);
        g.Go(40);
        g.C.FieldReloaded();
        Assert.That((g.C.Native.Frame, g.C.Native.Root.visible), Is.EqualTo((-1, false)));
        g.Go(10);
        Load(g.C, NativeEventIntroduce.NewHost(g.C));
        Assert.That(g.C.Native.Frame, Is.EqualTo(-1), "nor does its other form begin it again");
        g.C.OnFight(500);
        Assert.That((g.C.Native.Clip, g.C.Native.Frame, g.C.Native.Root.visible), Is.EqualTo((NativeEventIntroduce.Fight, 0, true)), "the next field's own shows");
    }

    static Rig<MassiveEventController> Banner(double w = 1920, double h = 1080)
    {
        var g = new Rig<MassiveEventController> { C = new() };
        g.C.NowMs = () => (uint)g.Now;
        g.C.ClientSize = () => ((int)w, (int)h, 1);
        Load(g.C, NativeMassiveEvent.NewHost(g.C), w, h);
        g.Step = () => { g.C.Tick(); g.C.Native.Tick(true); };
        return g;
    }

    [Test, GameData]
    public void AResultComesOntoItsBandAndLeavesBeforeIt()
    {
        var g = Banner(2560, 1440);
        var n = g.C.Native;
        Assert.That((n.Root.visible, n.Root.x, n.Screen), Is.EqualTo((false, 1280d, (2560d, 1440d))));
        g.C.ShowMessage(2, "Won", 2000);
        g.Go(5);
        Assert.That((n.Frame, n.Result), Is.EqualTo((5, (string)null)));
        g.Go(1);
        Assert.That((n.Result, n.ResultFrame, n.Text), Is.EqualTo(("winner", 0, "Won")));
        g.Go(100);
        Assert.That((n.Frame, n.ResultFrame), Is.EqualTo((9, 87)));
        Assert.That(g.Until(() => n.ResultFrame > 88), Is.InRange(19, 22));
        Assert.That(g.Until(() => n.Result == null), Is.EqualTo(8));
        Assert.That(n.Frame, Is.EqualTo(10), "then the band");
        Assert.That(g.Until(() => n.Frame < 0), Is.EqualTo(12));
        Assert.That(n.Root.visible, Is.False);
    }

    [Test, GameData]
    public void ANoticeThatNobodySeesYetWaitsAndACountDoesNot()
    {
        var g = Banner();
        var n = g.C.Native;
        bool seen = false;
        g.Step = () => { g.C.Tick(); n.Tick(seen); };
        g.C.ShowMessage(6, "Soon", 1000);
        g.Go(600);
        Assert.That((n.Frame, n.LinesAge), Is.EqualTo((0, -1)));
        seen = true;
        g.Go(30);
        seen = false;
        g.Go(600);
        seen = true;
        Assert.That(n.LinesAge, Is.GreaterThan(0));
        Assert.That(g.Until(() => n.LinesAge < 0), Is.InRange(34, 39), "its whole time, less what was seen of it");
        g.Go(30);

        // the seconds run on behind a notice, and end nothing of it
        g.C.ShowStepMessage("Next", 2, 1, 0);
        g.Go(20);
        g.C.ShowMessage(6, "Stay", 3000);
        g.Until(() => g.C.Remaining == 0);
        g.Go(10);
        Assert.That((n.CountFrame, n.LinesAge > 0, n.Text), Is.EqualTo((-1, true, "Stay")));
        g.Until(() => n.LinesAge < 0);
        g.Go(30);

        g.C.ShowStepMessage("Next", 2, 3, 0);
        seen = false;
        g.Go(100);
        Assert.That((n.Digit, g.C.Remaining), Is.EqualTo((2, 2)));
        g.Go(120);
        Assert.That((n.Frame, n.CountFrame, n.Root.visible), Is.EqualTo((-1, -1, false)));
    }

    [Test, GameData]
    public void ACountShowsOneFigureAndGoesWithItsBand()
    {
        var g = Banner();
        var n = g.C.Native;
        g.C.ShowStepMessage("Next", 0, 11, 0);
        g.Go(30);
        Assert.That((n.Digit, n.Label, n.CountFrame, n.LinesAge > 0), Is.EqualTo((-1, "", 7, true)), "eleven has two figures");
        g.Until(() => g.C.Remaining == 9);
        Assert.That((n.Digit, n.DigitAge), Is.EqualTo((9, 1)), "it comes with its second");
        g.C.ShowStepMessage("Next", 3, 2, 0);
        Assert.That(n.Digit, Is.EqualTo(-1), "no figure of the count before");
        g.Go(2);
        Assert.That((n.Digit, n.Label.Contains('3'), n.CountFrame), Is.EqualTo((2, true, 2)), "the band stands: it begins at once");
        g.Until(() => g.C.Remaining == 0);
        Assert.That((n.LinesAge, n.Frame), Is.EqualTo((-1, 9)));
        Assert.That(g.Until(() => n.Frame == 10), Is.InRange(10, 13));
        Assert.That(g.Until(() => !n.Root.visible), Is.InRange(10, 13));
    }

    [Test, GameData]
    public void ACountOfNoSecondsDoesNotStayOnTheScreen([Values(0, -3)] int seconds)
    {
        var g = Banner();
        g.C.ShowStepMessage("Next", 2, seconds, 1);
        g.Go(120);
        Assert.That((g.C.Native.Frame, g.C.Native.CountFrame, g.C.Native.LinesAge, g.C.Native.Root.visible), Is.EqualTo((-1, -1, -1, false)));
    }

    [Test, GameData]
    public void WhatComesNextTakesThePlaceOfWhatStands()
    {
        var g = Banner();
        var n = g.C.Native;
        g.C.ShowMessage(6, "One", 1000);
        g.Go(3);
        g.C.ShowMessage(6, "Two", 1000);
        Assert.That(n.Frame, Is.EqualTo(0));
        g.Go(20);
        g.C.ShowMessage(0, "Three", 1000);
        Assert.That((n.Result, n.LinesAge, n.Frame), Is.EqualTo(("lose", -1, 9)));
        g.C.HidePanel();
        Assert.That((n.Result, n.Frame), Is.EqualTo(((string)null, 10)));
        g.C.ShowMessage(6, "Four", 1000);
        Assert.That((n.Text, n.Frame), Is.EqualTo(("Four", 0)));
        g.C.ShowMessage(12, "a type the movie has no picture for", 1000);
        Assert.That(g.Until(() => n.Frame < 0), Is.LessThan(14), "no empty band stays");
    }

    [Test, GameData]
    public void ARowOfRoundsIsNoLongerThanAnyScreen()
    {
        var g = Banner();
        var n = g.C.Native;
        g.C.SetStage(3, int.MaxValue, 1, 0);
        Assert.That((n.RoundCount, n.Rounds.First), Is.EqualTo((99, 1)));
        g.C.SetStage(3, int.MaxValue, int.MaxValue - 1, 0);
        Assert.That(n.RoundCount, Is.Zero);
        g.C.SetStage(3, int.MaxValue, 998, 0);
        Assert.That(n.RoundCount, Is.EqualTo(2));
        g.C.SetStage(3, 10, int.MinValue, 0);
        Assert.That((n.RoundCount, n.Rounds.First), Is.EqualTo((11, 0)));
        g.C.SetStage(3, -10, int.MaxValue, 0);
        Assert.That(n.RoundCount, Is.Zero);
    }

    [Test, GameData]
    public void TheRowOfRoundsStandsUntilTheFieldIsLeft()
    {
        var g = Banner();
        var n = g.C.Native;
        g.C.SetStage(3, 10, 1, 0);
        Assert.That((n.RoundCount, n.Rounds.Now, n.Root.visible, g.C.StageShown), Is.EqualTo((10, 3, true, true)));
        g.C.SetStage(3, 1, 5, 0);
        Assert.That(n.RoundCount, Is.Zero);
        g.C.SetStage(3, 10, 1, 0);
        g.C.ShowMessage(6, "One", 60000);
        g.Go(20);
        Load(g.C, NativeMassiveEvent.NewHost(g.C));
        n = g.C.Native;
        Assert.That((n.RoundCount, n.Text), Is.EqualTo((10, "One")), "both go on in the other form");
        g.C.ClearStage();
        g.C.FieldReloaded();
        Assert.That((n.RoundCount, n.Frame, n.Root.visible), Is.EqualTo((0, -1, false)));
    }

    [Test, GameData]
    public void AStandingBannerAsksForNothing()
    {
        var g = Banner();
        g.C.SetStage(3, 10, 1, 0);
        g.C.ShowMessage(6, "One", 60000);
        g.Go(200);
        g.C.Native.Drawn();
        g.Go(60);
        Assert.That(g.C.Native.Dirty, Is.False);
        Assert.That(Alloc.Least(() => g.Go(60)), Is.Zero);
    }

    /// <summary>Four pictures a second, or one: each show still ends by the clock, one picture late for each of its steps at most, and nothing of it stays.</summary>
    [Test, GameData]
    public void OnAVerySlowMachineEveryShowEndsInItsTime([Values(4, 1)] int perSecond)
    {
        double End(Action<Rig<MassiveEventController>> show)
        {
            var g = Banner();
            show(g);
            double begun = g.Now;
            do { g.Now += 1000.0 / perSecond; g.Step(); } while (g.C.Native.Root.visible && g.Now < begun + 60_000);
            Assert.That((g.C.Native.Frame, g.C.Native.CountFrame, g.C.Native.LinesAge, g.C.Native.Result), Is.EqualTo((-1, -1, -1, (string)null)));
            return (g.Now - begun) / 1000;
        }
        double late = 7.0 / perSecond;
        Assert.That(End(static g => g.C.ShowMessage(2, "Won", 2000)), Is.InRange(2, 3 + late));
        Assert.That(End(static g => g.C.ShowMessage(6, "One\nTwo\nThree", 2000)), Is.InRange(2, 3 + late));
        Assert.That(End(static g => g.C.ShowStepMessage("Next", 2, 12, 0)), Is.InRange(11, 13 + late), "a count");

        var i = Introduction();
        i.C.OnRound(5, 1500);
        double from = i.Now;
        do { i.Now += 1000.0 / perSecond; i.Step(); } while (i.C.Native.Root.visible && i.Now < from + 60_000);
        Assert.That((i.Now - from) / 1000, Is.InRange(1.4, 2 + late));
        Assert.That(i.C.Native.Frame, Is.EqualTo(-1));
    }

    [Test, GameData]
    public void TheAlliancesBannersComeOneAfterTheOtherAndEachOnce()
    {
        var g = new Rig<FameContentsNotifyController> { C = new() { QuestAlliance = static id => (int)id } };
        var model = HudTests.Model();
        g.C.TickMs = () => (uint)g.Now;
        g.C.Fame = new FameTexts { Table = model.Tables.Fame, Book = new FameBook(), CommonByKey = model.Tables.Common };
        int first = model.Tables.Fame.AllianceIds.First();
        bool up = false;
        g.C.LoadMovie = () => { up = true; Load(g.C, NativeFameNotify.NewHost(g.C)); };
        g.C.UnloadMovie = () => { up = false; g.C.Host.Unload(); };
        g.C.QueueOpening(first);
        g.C.QueueEnding(first);
        g.C.QueueOpening(first);
        var n = g.C.Native;
        g.Step = () => { if (up) n.Step(); };
        Assert.That((up, n.Clip.StartsWith(NativeFameNotify.Opening), g.C.Pending.Count()), Is.EqualTo((true, true, 2)));
        for (int i = 0; i < 100; i++) { g.Now += 17; n.Step(false); }
        Assert.That(n.Frame, Is.Zero, "nobody saw it yet");
        Assert.That(g.Until(() => n.Clip.StartsWith(NativeFameNotify.Ending)), Is.EqualTo(347));
        Assert.That(n.Text, Is.Not.Empty);
        Assert.That(g.Until(() => !up), Is.EqualTo(407));
        Assert.That(g.C.Pending, Is.Empty);
    }

    /// <summary>A banner of an alliance without a clip is passed over, and the banners after it still come: the scene holds the
    /// notice only once it is loaded, so its unload does nothing while the notice loads.</summary>
    [Test, GameData]
    public void ABannerWithoutAClipDoesNotKeepTheLaterOnesAway()
    {
        var g = new Rig<FameContentsNotifyController> { C = new() { QuestAlliance = static id => (int)id } };
        var model = HudTests.Model();
        g.C.Fame = new FameTexts { Table = model.Tables.Fame, Book = new FameBook(), CommonByKey = model.Tables.Common };
        var all = model.Tables.Fame.AllianceIds.ToList();
        int none = all.First(a => !NativeFameNotify.Has(FameTable.AllianceName(a))), some = all.First(a => NativeFameNotify.Has(FameTable.AllianceName(a)));
        bool held = false;
        g.C.LoadMovie = () => { if (held) return; Load(g.C, NativeFameNotify.NewHost(g.C)); held = true; };
        g.C.UnloadMovie = () => { if (!held) return; held = false; g.C.Host.Unload(); };
        g.C.QueueOpening(none);
        Assert.That((held, g.C.Pending.Count()), Is.EqualTo((false, 0)), "nothing to show, nothing left");
        g.C.QueueOpening(some);
        Assert.That((held, g.C.Pending.Count()), Is.EqualTo((true, 1)));
        Assert.That(g.C.Native.Clip, Does.StartWith(NativeFameNotify.Opening));
    }

    /// <summary>The job rank's effect plays once, says the job's name, and ends once; in its other form it goes on where it was.</summary>
    [Test, GameData]
    public void ANewJobRankPlaysOnceAndGoesOnInItsOtherForm()
    {
        var g = new Rig<ChangeJobEffectController> { C = new() { SubJob = static () => 301 } };
        g.C.TickMs = () => (uint)g.Now;
        int over = 0;
        g.C.Hidden += () => over++;
        Load(g.C, NativeChangeJobEffect.NewHost(g.C), 2560, 1080);
        var n = g.C.Native;
        g.Step = () => g.C.Native.Step();
        Assert.That((n.Job, n.Frame, n.Root.visible), Is.EqualTo((301, NativeChangeJobEffect.First, true)));
        Assert.That(n.Text, Does.Contain(HudTests.Model().Tables.JobNameOrEmpty(301)));
        Assert.That((g.C.PartHost.Entity.x, g.C.PartHost.Entity.y), Is.EqualTo((1280d, 540d)));
        for (int i = 0; i < 100; i++) { g.Now += 17; n.Step(false); }
        Assert.That(n.Frame, Is.EqualTo(NativeChangeJobEffect.First), "nobody saw it yet");
        g.Go(100);
        int at = n.Frame;
        Assert.That(at, Is.InRange(99, 103));
        g.C.KeepEffect();
        Load(g.C, NativeChangeJobEffect.NewHost(g.C));
        Assert.That((g.C.Native == n, g.C.Native.Frame), Is.EqualTo((false, at)));
        Assert.That(g.Until(() => over > 0), Is.InRange(NativeChangeJobEffect.Frames - at - 1, NativeChangeJobEffect.Frames - at + 1));
        Assert.That((g.C.Native.Frame, g.C.Native.Root.visible), Is.EqualTo((-1, false)));
        g.Go(400);
        Assert.That(over, Is.EqualTo(1));
    }
}
