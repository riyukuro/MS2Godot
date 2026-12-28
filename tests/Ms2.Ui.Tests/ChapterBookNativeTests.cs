using Ms2.Ui.Hud;
using NUnit.Framework;
using Spot = Ms2.Ui.Hud.NativeChapterBook.Spot;

namespace Ms2.Ui.Tests;

/// <summary>The page of a story chapter drawn by the engine: its times beside the original movie's, what a press does, and its place.</summary>
[DataFixture]
public class ChapterBookNativeTests
{
    double tick;
    int hidden;

    static Ms2.Formats.World.ChapterBookTable.Book Story => HudTests.Model().Tables.ChapterBooks.Books.First(b => b.Prologue != 0 && b.Rewards.Count > 1);

    (ChapterBookController C, NativeChapterBook N) Open(bool epilogue, double w = 1920, double h = 1080)
    {
        (tick, hidden) = (0, 0);
        int id = Story.Id;
        var c = new ChapterBookController { Prologue = epilogue ? 0 : id, Epilogue = epilogue ? id : 0, Ticks = () => (long)tick };
        c.Hidden += () => hidden++;
        NativeChapterBook.NewHost(c);
        var player = c.PartHost.Player;
        (player.StageW, player.StageH) = (w, h);
        Assert.That(new UiHost(player, c, HudTests.Model()).Load(), Is.True);
        Assert.That(c.Native?.Shown, Is.Not.Null);
        return (c, c.Native);
    }

    static void Run(NativeChapterBook n, int frames) { for (int i = 0; i < frames && n.Shown != null; i++) n.Turn(); }

    static void Click(ChapterBookController c, NativeChapterBook n, Spot spot)
    {
        var b = n.PlaceOf(spot);
        c.PartHost.Player.Click(b.X + b.W / 2, b.Y + b.H / 2);
    }

    [Test]
    [GameData]
    public void AChaptersNameGoesByItself()
    {
        var (_, n) = Open(false);
        Assert.That(n.Shown.IsBook, Is.False);
        Assert.That(n.Shown.Chapter, Is.Not.Empty);
        Run(n, 60);
        Assert.That((n.Frame, n.GroundFrame), Is.EqualTo((0, 60)), "the ground comes a second ahead");
        Run(n, 239);
        Assert.That((n.Frame, n.GroundFrame), Is.EqualTo((118, 119)));
        Run(n, 1);
        Assert.That((n.Frame, n.GroundFrame), Is.EqualTo((120, 119)));
        Run(n, 60);
        Assert.That((n.Frame, n.GroundFrame), Is.EqualTo((180, 121)));
        Run(n, 55);
        Assert.That(hidden, Is.Zero);
        Run(n, 1);
        Assert.That(hidden, Is.EqualTo(1), "the movie's page is over at its 416th frame");
        Assert.That(n.Shown, Is.Null);
    }

    [Test, GameData, NonParallelizable]   // sets UiSound.Requested
    public void ABookStaysUntilItsButtonIsPressedOnce()
    {
        var sounds = new List<string>();
        var (c, n) = Open(true);
        UiSound.Requested = (name, _) => sounds.Add(name);
        try { Presses(c, n); }
        finally { UiSound.Requested = null; }   // parallel-ok: the test is [NonParallelizable]
        Assert.That(sounds, Is.EqualTo(new[] { "Chapterbook_ButtonClick" }));
    }

    void Presses(ChapterBookController c, NativeChapterBook n)
    {
        Run(n, 60);
        Click(c, n, Spot.Ok);
        Assert.That(n.Leaving, Is.False, "nobody can read it yet");
        Run(n, 2000);
        Assert.That((n.Frame, n.GroundFrame, hidden), Is.EqualTo((168, 119, 0)));
        Click(c, n, Spot.Ground);
        Assert.That(n.Leaving, Is.False);
        Click(c, n, Spot.Ok);
        Assert.That((n.Frame, n.GroundFrame), Is.EqualTo((169, 120)));
        Run(n, 5);
        Click(c, n, Spot.Ok);
        Run(n, 32);
        Assert.That(hidden, Is.Zero);
        Run(n, 1);
        Assert.That(hidden, Is.EqualTo(1));
        Run(n, 100);
        Assert.That(hidden, Is.EqualTo(1));
    }

    [Test]
    [GameData]
    public void EscPressesTheButtonOfABook()
    {
        var (c, n) = Open(true);
        Run(n, 60);
        Assert.That(c.EscapeKey(), Is.True, "nothing under the page takes the key");
        Assert.That(n.Leaving, Is.False, "nobody can read it yet");
        Run(n, 200);
        Assert.That(c.EscapeKey(), Is.True);
        Assert.That(n.Leaving, Is.True);
        Run(n, 60);
        Assert.That(hidden, Is.EqualTo(1));
        Assert.That(c.EscapeKey(), Is.False);
    }

    [Test]
    [GameData]
    public void AStoryFollowsStreamerModeInPlace()
    {
        var (c, n) = Open(true);
        Run(n, 200);
        n.Tell("other words");
        c.OnStreamerModeChanged();
        Assert.That(n.Shown.Story, Is.Not.Empty.And.Not.EqualTo("other words"));
        Assert.That((n.Frame, n.GroundFrame), Is.EqualTo((168, 119)), "the page stays where it was");
    }

    [Test]
    [GameData]
    public void ABookNamesItsRewards()
    {
        var (_, n) = Open(true);
        Assert.That(n.Shown.Story, Is.Not.Empty);
        Assert.That(n.Shown.Picture, Does.EndWith($"Chapter/{Story.Id}.png"));
        Assert.That(n.Shown.Rewards, Has.Count.EqualTo(Story.Rewards.Count));
        foreach (var r in n.Shown.Rewards) Assert.That((r.Icon, r.Name), Is.Not.EqualTo(("", "")).And.Not.EqualTo(((string)null, (string)null)));
    }

    [Test]
    [GameData]
    public void ThePageTakesTheMouseOnTheWholeScreenWhileItIsUp()
    {
        var (c, n) = Open(true);
        Assert.That(c.PartHost.Player.HitTestShapes(5, 5), Is.True);
        Run(n, 200);
        Assert.That(c.PartHost.Player.HitTestShapes(1900, 1070), Is.True);
        Click(c, n, Spot.Ok);
        Run(n, 60);
        Assert.That(c.PartHost.Player.HitTestShapes(5, 5), Is.False);
    }

    [TestCase(1920, 1080)]
    [TestCase(2400, 1080)]
    [TestCase(1282, 722)]
    [TestCase(1200, 900)]
    [GameData]
    public void ThePageFitsTheScreen(double w, double h)
    {
        var (_, n) = Open(true, w, h);
        Run(n, 200);
        var (x, y, scale) = n.Seat;
        if (w >= 1196 && h >= 1002) Assert.That((x, y, scale), Is.EqualTo(((w - 1196) / 2, (h - 1002) / 2, 1)));
        foreach (var spot in new[] { Spot.Ok, Spot.Story })
        {
            var b = n.PlaceOf(spot);
            Assert.That(b.X >= 0 && b.Y >= 0 && b.X + b.W <= w && b.Y + b.H <= h, Is.True, $"{spot} at {b.X},{b.Y}");
        }
    }

    [Test]
    [GameData]
    public void OnAPhoneTheBookFillsItsRoom()
    {
        var (_, n) = Open(true, 1560, 720);
        Run(n, 200);
        n.PhoneRoom = new Ms2.Avm2.Flash.RectD(60, 10, 1440, 700);
        var (_, _, scale) = n.Seat;
        Assert.That(scale, Is.EqualTo(700 / 752.0).Within(1e-9));
        var ok = n.PlaceOf(Spot.Ok);
        Assert.That(ok.Y + ok.H, Is.LessThan(710));
        Assert.That(ok.H, Is.GreaterThan(48));
    }

    [Test]
    [GameData]
    public void ALongStoryIsScrolled()
    {
        var (c, n) = Open(true);
        n.Measured(300, 40, 40);
        Run(n, 200);
        Assert.That((n.Takes(Spot.Thumb), n.LookOf(Spot.Up), n.LookOf(Spot.Down)), Is.EqualTo((false, "disabled", "disabled")));
        n.Measured(800, 40, 40);
        Assert.That((n.Scroll.Last, n.LookOf(Spot.Up), n.LookOf(Spot.Down)), Is.EqualTo((9, "disabled", "up")));
        // a gap between the lines leaves room for one more, as none lies under the last
        n.Measured(800, 42, 32);
        Assert.That(n.LinesHeight, Is.EqualTo(11 * 42 - 10));
        n.Measured(800, 40, 40);
        var p = c.PartHost.Player;
        var story = n.PlaceOf(Spot.Story);
        p.MouseMove(story.X + 20, story.Y + 20);
        p.Wheel(-1);
        Assert.That(n.Offset, Is.EqualTo(40));
        Click(c, n, Spot.Down);
        Assert.That(n.Offset, Is.EqualTo(80));
        Click(c, n, Spot.Up);
        Assert.That(n.Offset, Is.EqualTo(40));
        var thumb = n.PlaceOf(Spot.Thumb);
        p.MouseMove(thumb.X + 5, thumb.Y + 5);
        p.MouseButton(true);
        p.MouseMove(thumb.X + 5, thumb.Y + 900);
        p.MouseButton(false);
        Assert.That(n.Scroll.First, Is.EqualTo(n.Scroll.Last));
    }

    [Test]
    [GameData]
    public void AFingerPullsTheStoryOfAPhone([Values] bool phone)
    {
        var (c, n) = Open(true, 1560, 720);
        if (phone) n.PhoneRoom = new Ms2.Avm2.Flash.RectD(60, 10, 1440, 700);
        n.Measured(2000, 40, 40);
        Run(n, 200);
        var p = c.PartHost.Player;
        var story = n.PlaceOf(Spot.Story);
        double x = story.X + story.W / 2, y = story.Y + story.H - 10, step = 40 * n.Seat.Scale;
        p.MouseMove(x, y);
        p.MouseButton(true);
        p.MouseMove(x, y - 3 * step);
        p.MouseButton(false);
        p.MouseMove(x, y);
        Assert.That((n.Scroll.First, n.Leaving), Is.EqualTo((phone ? 3 : 0, false)));
    }

    [Test]
    [GameData]
    public void TheButtonIsLitUnderAMouseAtRestWhenItCanBePressed()
    {
        var (c, n) = Open(true);
        var ok = n.PlaceOf(Spot.Ok);
        c.PartHost.Player.MouseMove(ok.X + ok.W / 2, ok.Y + ok.H / 2);
        Assert.That(n.LookOf(Spot.Ok), Is.EqualTo("up"));
        Run(n, 200);
        Assert.That(n.LookOf(Spot.Ok), Is.EqualTo("over"));
    }
}
