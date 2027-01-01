using Ms2.Ui.ServerWindows;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Nothing of a server takes a press while the game itself asks the player something, and for half a second after.</summary>
public class GameAsksTests
{
    double clock;
    bool open;
    GameAsks asks;

    [SetUp]
    public void Fresh()
    {
        (clock, open) = (5000, false);
        asks = new GameAsks { Open = () => open };
        asks.Frame(clock);
    }

    void Frames(int count, double each = 1 / 60.0, bool drawn = true)
    {
        for (int i = 0; i < count; i++) asks.Frame(clock += each, drawn);
    }

    [Test]
    public void NothingIsPressedWhileItAsksAndForHalfASecondAfter()
    {
        Frames(60);
        Assert.That(asks.Quiet, Is.True);
        open = true;
        Assert.That(asks.Quiet, Is.False, "a box that came within the frame counts at once");
        Frames(60);
        Assert.That(asks.Quiet, Is.False);
        double during = asks.Seen;
        open = false;
        Frames(29);
        Assert.That(asks.Quiet, Is.False, "it went just now");
        double early = asks.Seen;
        Frames(3);
        Assert.That(asks.Quiet, Is.True);
        Assert.That(asks.Lets(during), Is.False, "the finger went down while it was open");
        Assert.That(asks.Lets(early), Is.False, "or too soon after it");
    }

    [Test]
    public void OneThatOpensBetweenPressAndReleaseRefusesThePress()
    {
        Frames(60);
        double began = asks.Seen;
        Frames(5);
        Assert.That(asks.Lets(began), Is.True);
        open = true;
        Frames(2);
        open = false;
        Assert.That(asks.Lets(began), Is.False);
        Frames(60);
        Assert.That(asks.Lets(began), Is.False, "also when the release comes late");
    }

    // A standstill of the client is no time in which the player saw anything.
    [Test]
    public void ALongFrameCountsAsATenthOfASecond()
    {
        double before = asks.Seen;
        Frames(1, each: 3);
        Assert.That(asks.Seen - before, Is.EqualTo(GameAsks.MostAFrame).Within(1e-9));
        open = true;
        Frames(1);
        open = false;
        Frames(4, each: 2);
        Assert.That(asks.Quiet, Is.False, "eight seconds went by, but only four pictures");
        Frames(2, each: 2);
        Assert.That(asks.Quiet, Is.True);
    }

    [Test]
    public void AFrameThatWasNotDrawnCountsNothing()
    {
        double before = asks.Seen;
        Frames(100, drawn: false);
        Assert.That(asks.Seen, Is.EqualTo(before));
        Frames(1);
        Assert.That(asks.Seen - before, Is.EqualTo(1 / 60.0).Within(1e-9), "nor do they count in the next one");
    }

    [Test]
    public void AClockThatGoesBackOrIsNoNumberDoesNoHarm()
    {
        Frames(60);
        double before = asks.Seen;
        asks.Frame(clock - 100);
        asks.Frame(double.NaN);
        asks.Frame(clock);
        Assert.That(asks.Seen, Is.EqualTo(before));
        Assert.That(asks.Lets(double.NaN), Is.False);
        Assert.That(asks.Lets(asks.Seen + 1), Is.False, "a press that is still to come");
    }

    [Test]
    public void WithoutAScreenItCountsAsAsking()
    {
        var none = new GameAsks();
        for (int i = 0; i < 100; i++) none.Frame(i);
        Assert.That(none.Quiet, Is.False);
        Assert.That(GameAsks.Game.Quiet, Is.False, "the game's own before there is a HUD");
        asks.Open = null;
        Frames(100);
        Assert.That(asks.Quiet, Is.False);
    }

    [Test]
    public void AFrameTakesNoMemory()
    {
        Frames(100);
        Assert.That(Alloc.Least(() => Frames(1000)), Is.Zero);
    }
}
