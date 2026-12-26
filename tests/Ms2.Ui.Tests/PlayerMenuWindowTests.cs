using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The PC's player menu: where it opens, its motion, its lines under the mouse, and what a rest costs.</summary>
public class PlayerMenuWindowTests
{
    static PlayerMenuLine[] Some(int count) => Enumerable.Range(1, count).Select(i => new PlayerMenuLine(i, "Line " + i)).ToArray();

    static PlayerMenuWindow Opened(bool profile = false, int lines = 3, double stageH = 1080)
    {
        var w = new PlayerMenuWindow();
        w.Show(new PlayerMenuHead(profile, "Name", profile ? "50" : ""), Some(lines), 800, 500, 1, 1, 1920, stageH);
        return w;
    }

    static void Finish(PlayerMenuWindow w) { for (int i = 0; i < 200 && w.Counting; i++) w.Advance(1 / 60.0); }

    static (double X, double Y) Middle(PlayerMenuWindow w, int line) =>
        (w.X + PlayerMenuWindow.LineX + PlayerMenuWindow.LineWidth / 2, w.Y + w.LineY(line) + PlayerMenuWindow.LineHeight / 2);

    /// <summary>The boxes the running movie gave on a 1920x1080 stage. Two of its places lie beyond the left edge; ours stay in.</summary>
    [TestCase(false, 3, 800, 500, 1, 1, 800, 464, 133)]
    [TestCase(false, 3, 800, 500, 1, 2, 800, 415, 133)]
    [TestCase(false, 3, 800, 500, -1, 2, 601, 415, 133)]
    [TestCase(false, 3, 1900, 1070, 1, 1, 1701, 947, 133)]
    [TestCase(false, 3, 1, 1, -1, 1, 0, 0, 133)]
    [TestCase(false, 3, 100, 1070, -1, 1, 0, 947, 133)]
    [TestCase(false, 10, 800, 500, 1, 1, 800, 464, 336)]
    [TestCase(false, 10, 800, 500, 1, 2, 800, 314, 336)]
    [TestCase(false, 10, 300, 200, 1, 2, 300, 14, 336)]
    [TestCase(false, 25, 800, 500, 1, 1, 800, 309, 771)]
    [TestCase(false, 25, 800, 500, 1, 2, 800, 96, 771)]
    [TestCase(false, 25, 300, 200, 1, 2, 300, 0, 771)]
    [TestCase(false, 1, 300, 200, 1, 1, 300, 164, 75)]
    [TestCase(false, 1, 300, 200, 1, 2, 300, 144, 75)]
    [TestCase(true, 5, 800, 500, 1, 1, 800, 315, 340)]
    public void OpensWhereTheMovieDoes(bool profile, int lines, double x, double y, double dirX, double dirY, double left, double top, double height)
    {
        Assert.That(PlayerMenuWindow.PlaceFor(x, y, dirX, dirY, profile, lines, 1920, 1080), Is.EqualTo((left, top)));
        Assert.That(PlayerMenuWindow.HeightOf(profile, lines), Is.EqualTo(height));
    }

    [Test]
    public void AStageTooLowForThePictureGetsTheNameAlone()
    {
        Assert.That(Opened(true, 16, 1080).Head.Profile, Is.True);
        var low = Opened(true, 16, 540);
        Assert.That((low.Head.Profile, low.Head.Name, low.Lines.Count), Is.EqualTo((false, "Name", 16)));
        Assert.That(low.Y, Is.Not.Negative);
        Assert.That(low.Y + low.Height, Is.LessThanOrEqualTo(540));
    }

    [Test]
    public void EveryStepOfTheSlideIsDrawn()
    {
        var w = Opened();
        w.TakeDirty();
        int frame = w.Frame, steps = 0;
        while (w.Counting)
        {
            w.Advance(1 / 60.0);
            if (w.Frame == frame) continue;
            (frame, steps) = (w.Frame, steps + 1);
            Assert.That(w.Dirty, Is.True, $"frame {frame}");
            Assert.That(w.TakeDirty(), Is.False, "a step alone changes no contents");
        }
        Assert.That(steps, Is.GreaterThanOrEqualTo(PlayerMenuWindow.SlideIn));
        Assert.That(w.Dirty, Is.False);
        w.ClosePopup();
        Assert.That((w.Open, w.Shows, w.Leaves), Is.EqualTo((false, true, true)));
        Finish(w);
        Assert.That((w.Shows, w.Leaves, w.Dirty), Is.EqualTo((false, false, true)), "the last frame takes the menu away");
    }

    [Test]
    public void ALongFrameDoesNotSkipTheSlide()
    {
        var w = Opened();
        w.Advance(3);
        Assert.That(w.Counting, Is.True);
        Assert.That(w.Frame, Is.LessThan(PlayerMenuWindow.SlideIn));
    }

    [Test]
    public void ALineIsPickedOnlyWhereItWasPressed()
    {
        var w = Opened();
        var picked = new List<int>();
        w.Picked = id => { picked.Add(id); Assert.That(w.Open, Is.False, "closed before the line acts"); };
        var (x, first) = Middle(w, 0);
        double second = Middle(w, 1).Y;
        w.MouseMove(x, first);
        Assert.That((w.StateOf(0), w.StateOf(1)), Is.EqualTo(("over", "up")));
        w.MouseDown(x, first);
        Assert.That(w.StateOf(0), Is.EqualTo("down"));
        w.MouseMove(x, second); w.MouseUp(x, second, false);
        Assert.That((picked.Count, w.Open), Is.EqualTo((0, true)), "let go on another line");
        w.MouseDown(x, first); w.MouseGone(); w.MouseUp(x, first, false);
        Assert.That((picked.Count, w.Open), Is.EqualTo((0, true)), "left the menu in between");
        w.MouseDown(x, w.Y + 5); w.MouseUp(x, w.Y + 5, false);
        Assert.That((picked.Count, w.Open), Is.EqualTo((0, true)), "the head");
        for (int i = 0; i < 2; i++) { w.MouseDown(x, second); w.MouseUp(x, second, false); }
        Assert.That(picked, Is.EqualTo(new[] { 2 }), "a double click picks once");
    }

    [Test]
    public void ALatePictureComesIntoTheOpenMenuOnly()
    {
        var w = Opened(true);
        Finish(w); w.TakeDirty();
        w.SetPicture("a.png");
        Assert.That((w.Head.Picture, w.TakeDirty()), Is.EqualTo(("a.png", true)));
        w.SetPicture("a.png");
        Assert.That(w.Dirty, Is.False, "the same one again");
        w.ClosePopup();
        w.SetPicture("b.png");
        Assert.That(w.Head.Picture, Is.EqualTo("a.png"));
    }

    [Test]
    public void AnOpenMenuAtRestCostsNothing()
    {
        var w = Opened(true, 16);
        Finish(w); w.TakeDirty();
        for (int i = 0; i < 100; i++) w.Advance(1 / 60.0);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) w.Advance(1 / 60.0);
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
        Assert.That((w.Dirty, w.Counting), Is.EqualTo((false, false)));
    }
}
