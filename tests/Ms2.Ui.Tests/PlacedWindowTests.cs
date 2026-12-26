using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>What every window over <see cref="PlacedWindow"/> has from it, on a small window made for this: a list, a button, a way to
/// the side, and a box over them that has a list of its own.</summary>
public class PlacedWindowTests
{
    enum Part { None, Body, Bar, Close, Up, Down, Thumb, Track, Row, Button, Cover, BoxRow, Way }

    enum Box { None, Beside, Alone }

    sealed class Small : PlacedWindow
    {
        public const int List = 0, BoxList = 1, Way = 2;
        public Small() : base(3)
        {
            Lists[List].Place(10, 70, 180, 100);
            Lists[List].Bar.Place(190, 70, 10, 10, 80);
            Lists[List].SetRows(20, 25);
            Lists[BoxList].Place(120, 100, 100, 60);
            Lists[BoxList].Bar.Place(220, 100, 10, 10, 40);
            Lists[BoxList].Hide();
            Lists[Way].Sideways = true;
            Lists[Way].Place(10, 300, 300, 50);
            Lists[Way].SetRows(20, 100);
        }

        public Box Open;
        public bool ButtonOff, Lines = true;
        public long First = 100;
        public readonly List<PlaceHit> Clicks = [];
        public int Closed;

        public override double Width => 400;
        public override double Height => 400;
        public override PressSounds Sounds { get; } = PressSounds.Of<Part>();

        public void Show(Box box) { Open = box; if (box == Box.None) Lists[BoxList].Hide(); else Lists[BoxList].SetRows(10, 20); Relay(); }

        protected override void Lay(PlaceList into)
        {
            Rows(into, List, Part.Row, First);
            into.Begin();
            into.Add((int)Part.Button, 0, 300, 100, 50, 20, off: ButtonOff);
            into.Begin(Way);
            var way = Lists[Way];
            for (int i = way.First; i < way.End; i++) { into.In(i); into.Add((int)Part.Way, i, way.XOf(i), way.Y, 100, 50); }
            if (Open == Box.None) return;
            into.Above(Open == Box.Alone);
            into.Add((int)Part.Cover, 0, 110, 90, 130, 80, pad: false);
            // a list of plain lines has no places: only its area says that it is there
            if (Lines) Rows(into, BoxList, Part.BoxRow, 0); else into.Begin(BoxList);
        }

        void Rows(PlaceList into, int list, Part part, long first)
        {
            var l = Lists[list];
            into.Begin(list);
            for (int i = l.First; i < l.End; i++) { into.In(i); into.Add((int)part, i, l.X, l.YOf(i), l.Width, l.Top(i + 1) - l.Top(i), first + i); }
        }

        protected override void Click(PlaceHit hit, bool shift) => Clicks.Add(hit);
        protected override bool CloseOver()
        {
            if (Open == Box.None) return false;
            Closed++;
            Show(Box.None);
            return true;
        }

        public Part At(double x, double y) => (Part)HitTest(x, y).Part;
        public void Press(double x, double y) { MouseDown(x, y); MouseUp(x, y, false); }
    }

    sealed class Host(Small window) : PlacedWindowHost("small", window)
    {
        public List<PadPart> Pad()
        {
            var parts = new PadParts();
            PadPlaces(parts);
            return Enumerable.Range(0, parts.Count).Select(i => parts[i]).ToList();
        }
        public void Stand(PadPart on) => PadLight(on);
    }

    // ---- a press

    [Test]
    public void APressIsForWhatItBeganOn()
    {
        var w = new Small();
        w.MouseDown(50, 80);
        w.MouseUp(50, 80, false);
        Assert.That(w.Clicks, Is.EqualTo(new[] { new PlaceHit((int)Part.Row) }));
        // the same place, but the list was filled anew under the held button
        w.MouseDown(50, 80);
        w.First = 500;
        w.Relay();
        w.MouseUp(50, 80, false);
        Assert.That(w.Clicks, Has.Count.EqualTo(1), "another thing stands there");
        w.MouseDown(50, 80);
        w.MouseUp(50, 110, false);
        Assert.That(w.Clicks, Has.Count.EqualTo(1), "let go on another row");
    }

    [Test]
    public void WhatIsOffTakesNoPress()
    {
        var w = new Small { ButtonOff = true };
        w.Press(310, 110);
        w.Press(new PlaceHit((int)Part.Button));
        Assert.That(w.Clicks, Is.Empty);
        Assert.That(w.PressSound(310, 110), Is.Null);
        // off when the button comes up, and off when it went down
        w.ButtonOff = false;
        w.Relay();
        w.MouseDown(310, 110);
        w.ButtonOff = true;
        w.Relay();
        w.MouseUp(310, 110, false);
        Assert.That(w.Clicks, Is.Empty);
        w.ButtonOff = false;
        w.Relay();
        w.Press(310, 110);
        Assert.That(w.Clicks, Has.Count.EqualTo(1));
    }

    [Test]
    public void AnotherThingUnderTheRestingMouseIsToldAgain()
    {
        var w = new Small();
        var told = new List<(PlaceHit, PlaceHit)>();
        w.MouseMove(50, 80);
        w.Hovered = (from, to) => told.Add((from, to));
        w.Relay();
        w.TakeMarks();
        Assert.That(told, Is.Empty, "the same thing");
        w.First = 500;
        w.Relay();
        w.TakeMarks();
        var row = new PlaceHit((int)Part.Row);
        Assert.That(told, Is.EqualTo(new[] { (row, row) }));
    }

    // ---- a box over the window

    [Test]
    public void UnderABoxThatStandsAloneNothingIsFound()
    {
        var w = new Small();
        w.Show(Box.Alone);
        Assert.That((w.At(50, 80), w.At(310, 110), w.At(195, 75), w.At(20, 20)), Is.EqualTo((Part.Body, Part.Body, Part.Body, Part.Body)));
        w.Show(Box.Beside);
        Assert.That((w.At(50, 80), w.At(310, 110), w.At(20, 20)), Is.EqualTo((Part.Row, Part.Button, Part.Bar)));
    }

    [Test]
    public void APressBesideABoxOnlyClosesIt([Values(false, true)] bool alone)
    {
        var w = new Small();
        w.Show(alone ? Box.Alone : Box.Beside);
        w.Press(310, 110);
        Assert.That((w.Closed, w.Clicks.Count, w.Open), Is.EqualTo((1, 0, Box.None)));
        w.Press(310, 110);
        Assert.That(w.Clicks, Has.Count.EqualTo(1));
    }

    [Test]
    public void TheTitleBarMovesTheWindowWithABoxBesideIt()
    {
        var w = new Small();
        int drags = 0;
        w.WindowDrag = () => drags++;
        w.Show(Box.Beside);
        w.MouseDown(20, 20);
        Assert.That((drags, w.Open), Is.EqualTo((1, Box.None)));
    }

    [Test]
    public void TheWheelOverTheWindowsListClosesTheBox()
    {
        var w = new Small();
        w.Show(Box.Beside);
        Assert.That(w.Wheel(50, 80, -1), Is.True);
        Assert.That((w.Closed, w.Lists[Small.List].Bar.First), Is.EqualTo((1, 25)));
    }

    [Test]
    public void UnderABoxThatStandsAloneNothingScrolls()
    {
        var w = new Small();
        w.Show(Box.Alone);
        Assert.That((w.ListAt(50, 80), w.Wheel(50, 80, -1)), Is.EqualTo((-1, false)));
        Assert.That((w.Closed, w.Open, w.Lists[Small.List].Bar.First), Is.EqualTo((0, Box.Alone, 0)));
    }

    [Test]
    public void AListInABoxScrollsAndTheBoxStays([Values(false, true)] bool alone, [Values(false, true)] bool lines)
    {
        var w = new Small { Lines = lines };
        w.Show(alone ? Box.Alone : Box.Beside);
        var bar = w.Lists[Small.BoxList].Bar;
        Assert.That(w.ListAt(150, 120), Is.EqualTo(Small.BoxList));
        Assert.That(w.Wheel(150, 120, -1), Is.True);
        Assert.That((bar.First, w.Closed), Is.EqualTo((20, 0)));
        Assert.That((w.At(225, 105), w.At(225, 155)), Is.EqualTo((Part.Up, Part.Down)));
        w.Press(225, 155);
        Assert.That((bar.First, w.Closed), Is.EqualTo((40, 0)));
        w.MouseDown(225, bar.ThumbY + 1);
        w.MouseMove(225, 400);
        w.MouseUp(225, 400, false);
        Assert.That((bar.First, w.Closed), Is.EqualTo((bar.Last, 0)));
        Assert.That(w.Lists[Small.List].Bar.First, Is.Zero, "the list under the box stays");
    }

    // ---- the pad

    [Test]
    public void ThePadStaysInAnOpenBox([Values(false, true)] bool alone)
    {
        var w = new Small();
        var h = new Host(w);
        Assert.That(h.Pad().Select(p => (Part)p.Kind).Distinct(), Is.EqualTo(new[] { Part.Row, Part.Button, Part.Way }));
        w.Show(alone ? Box.Alone : Box.Beside);
        Assert.That(h.Pad().Select(p => (Part)p.Kind).Distinct(), Is.EqualTo(new[] { Part.BoxRow }));
    }

    [Test]
    public void ThePadStandsOnlyOnARowThatMostlyShows()
    {
        var w = new Small();
        var h = new Host(w);
        w.Lists[Small.List].Bar.MoveTo(15);     // 10 of the first row's 25 show, 15 of the last one's
        var rows = h.Pad().Where(p => p.Kind == (int)Part.Row).ToList();
        Assert.That(rows.Select(p => p.Index), Is.EqualTo(new[] { 1, 2, 3, 4 }));
        Assert.That((rows[^1].Y, rows[^1].Height), Is.EqualTo((155.0, 15.0)), "only as far as it shows");
    }

    [Test]
    public void TheWayGoesOnUnderThePad()
    {
        var w = new Small();
        var h = new Host(w);
        var way = w.Lists[Small.Way];
        h.Stand(h.Pad().Last(p => p.Kind == (int)Part.Way && p.Index == 2));
        Assert.That(way.Bar.First, Is.EqualTo(100));
        h.Stand(h.Pad().Last(p => p.Kind == (int)Part.Way && p.Index == 3));
        Assert.That(way.Bar.First, Is.EqualTo(200));
    }

    // ---- a list's rows

    [Test]
    public void OneChangedRowIsDrawnAloneAndTwoDrawTheList()
    {
        var l = new RowList();
        l.Place(0, 0, 100, 100);
        l.SetRows(10, 20);
        int version = l.Version;
        l.Mark(3);
        l.Mark(3);
        Assert.That((l.Version, l.TakeMarked(), l.TakeMarked()), Is.EqualTo((version, 3, -1)));
        l.Mark(3);
        l.Mark(5);
        Assert.That(l.Version, Is.Not.EqualTo(version));
    }
}

/// <summary>How far a player is on the way to the rewards.</summary>
public class RewardPathTests
{
    static RewardPath Way(int reached, params (int Goal, PathState State)[] rewards)
    {
        var p = new RewardPath();
        p.Set(rewards.Select((r, i) => new PathReward(i + 1, r.State, r.Goal, "", make: null)));
        p.Reach(reached);
        return p;
    }

    [Test]
    public void ThePartOfAWayIsCountedFromTheGoalBefore()
    {
        var p = Way(150, (100, PathState.Taken), (200, PathState.Locked), (300, PathState.Locked));
        Assert.That((p.PartOf(0), p.PartOf(1), p.PartOf(2), p.Here), Is.EqualTo((1.0, 0.5, 0.0, 0)));
        Assert.That((Way(25, (100, PathState.Locked)).PartOf(0), Way(0, (100, PathState.Locked)).Here), Is.EqualTo((0.25, -1)));
    }

    [Test]
    public void TheWayEndsAtTheFirstOpenGoal()
    {
        // the goals of a table need not rise
        var p = Way(150, (200, PathState.Locked), (100, PathState.Locked), (300, PathState.Locked));
        Assert.That((p.PartOf(1), p.PartOf(2)), Is.EqualTo((0.0, 0.0)));
    }

    [Test]
    public void TheNextRewardWaitsOrLiesAhead()
    {
        Assert.That(Way(250, (100, PathState.Taken), (200, PathState.Ready), (300, PathState.Locked)).Next, Is.EqualTo(1));
        Assert.That(Way(250, (100, PathState.Taken), (200, PathState.Taken), (300, PathState.Locked)).Next, Is.EqualTo(2));
        Assert.That(Way(400, (100, PathState.Taken), (200, PathState.Taken)).Next, Is.EqualTo(1));
        Assert.That(Way(0).Next, Is.Zero);
    }
}
