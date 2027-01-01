using Ms2.Ui.ServerWindows;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The rules for a press on anything a server drew (docs/server-blocks.md).</summary>
public class PressGateTests
{
    double now, clock;
    bool busy;
    GameAsks asks;
    PressGate gate;

    [SetUp]
    public void Fresh()
    {
        (now, clock, busy) = (0, 0, false);
        asks = new GameAsks { Open = () => busy };
        gate = new PressGate(asks);
        asks.Frame(0);
        Pass(100);
    }

    /// <summary>The player sees so many seconds go by, frame by frame.</summary>
    void Pass(double seconds)
    {
        for (int left = (int) Math.Round(seconds * 40); left > 0; left--) asks.Frame(clock += 0.025);
        now = gate.Now;
    }

    [Test]
    public void AButtonTakesNoPressInItsFirstHalfSecond()
    {
        Assert.That(gate.Take(now, now), Is.False, "it came just now");
        Assert.That(gate.Take(now, now - 0.49), Is.False);
        Assert.That(gate.Take(now, now - 0.5), Is.True);
        Assert.That(gate.Take(now - 2, now - 1), Is.False, "the finger was down before the button came");
        Assert.That(gate.Take(now - 0.6, now - 1), Is.False, "it went down too early and waited");
        Assert.That(gate.Take(now, double.PositiveInfinity), Is.False, "a button that is not on the screen");
        Assert.That(gate.Take(now + 1, now - 5), Is.False, "a press that is still to come");
        Assert.That(gate.Take(double.NaN, now - 5), Is.False);
        Assert.That(gate.Take(now, double.NaN), Is.False);
    }

    [Test]
    public void FiveASecondLeaveAtMost()
    {
        int went = 0;
        for (int i = 0; i < 50; i++, Pass(0.05))
            if (gate.Take(now, 0)) went++;
        Assert.That(went, Is.EqualTo(15), "two and a half seconds of hammering");
    }

    // A refused press costs nothing: a player who presses too early is not locked out for it.
    [Test]
    public void ARefusedPressIsNotCounted()
    {
        for (int i = 0; i < 20; i++) Assert.That(gate.Take(now, now), Is.False);
        for (int i = 0; i < PressGate.PerSecond; i++) Assert.That(gate.Take(now, 0), Is.True);
        Assert.That(gate.Take(now, 0), Is.False);
    }

    [Test]
    public void NonePassesWhileTheGameAsks()
    {
        busy = true;
        Assert.That(gate.Take(now, 0), Is.False);
        // it closes: a press that began while it was open, or right after it, was meant for it
        double began = now;
        Pass(0.1);
        busy = false;
        Assert.That(gate.Take(began, 0), Is.False);
        Assert.That(gate.Take(now, 0), Is.False);
        Pass(0.45);
        Assert.That(gate.Take(now, 0), Is.False, "the half second runs from when it closed");
        Pass(0.1);
        Assert.That(gate.Take(now, 0), Is.True);
    }

    [Test]
    public void AQuestionThatOpenedOverAPressEndsIt()
    {
        double began = now;
        Pass(0.2);
        busy = true;
        Pass(0.025);
        busy = false;
        Pass(0.6);
        Assert.That(gate.Take(began, 0), Is.False);
    }

    // A live table sorts itself while the finger is down: the row under it at the end is another one than at the start.
    [Test]
    public void ARowCountsWhenPressAndReleaseAreOnTheSameOne()
    {
        Assert.That(gate.TakeRow(now, 0, "anna", "anna"), Is.True);
        Assert.That(gate.TakeRow(now, 0, "anna", "berta"), Is.False);
        Assert.That(gate.TakeRow(now, 0, null, null), Is.False);
        Assert.That(gate.TakeRow(now, 0, "", ""), Is.False);
        Assert.That(gate.TakeRow(now, now, "anna", "anna"), Is.False, "the table itself came just now");
        busy = true;
        Assert.That(gate.TakeRow(now, 0, "anna", "anna"), Is.False);
    }

    [Test]
    public void AButtonIsNewWhenItMovesOrSaysSomethingElse()
    {
        now = 100;
        var looks = new ButtonLooks();
        var key = new ButtonLooks.Key(1, "a", "", "b");
        var look = new ButtonLooks.Look(10, 20, 80, 24, "Go", true);
        void Draw(ButtonLooks.Look one) { looks.Begin(); looks.Drawn(key, one, now); looks.End(); }
        Assert.That(looks.Since(key), Is.EqualTo(double.PositiveInfinity));
        Draw(look);
        Assert.That(looks.Since(key), Is.EqualTo(100));
        now = 105;
        Draw(look);
        Assert.That(looks.Since(key), Is.EqualTo(100), "drawn again as it was");
        foreach (var other in new[] { look with { Y = 21 }, look with { Width = 90 }, look with { Text = "Buy" }, look with { On = false } })
        {
            now++;
            Draw(look);
            now++;
            Draw(other);
            Assert.That(looks.Since(key), Is.EqualTo(now), other.ToString());
        }
        looks.Begin();
        looks.End();
        Assert.That(looks.Since(key), Is.EqualTo(double.PositiveInfinity), "not drawn any more");
        now++;
        Draw(look);
        Assert.That(looks.Since(key), Is.EqualTo(now), "and back again");
    }
}
