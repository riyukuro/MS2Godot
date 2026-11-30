using NUnit.Framework;

namespace Ms2.Ui.Tests;

public class KeptEffectHandleTests
{
    [Test]
    public void TheStateExitStopsTheKeptIdOnce()
    {
        var layer = new object();
        var h = new KeptEffectHandle();
        var stopped = new System.Collections.Generic.List<int>();
        h.Start(7, layer);
        Assert.That(h.Id, Is.EqualTo(7));
        Assert.That(h.Stop(layer, stopped.Add), Is.True);
        Assert.That(stopped, Is.EqualTo(new[] { 7 }));
        Assert.That(h.Id, Is.EqualTo(0));
        Assert.That(h.Stop(layer, stopped.Add), Is.False, "a second exit has nothing to stop");
        Assert.That(stopped, Has.Count.EqualTo(1));
    }

    [Test]
    public void AnIdOfAnotherFieldIsNotStopped()
    {
        var h = new KeptEffectHandle();
        int stops = 0;
        h.Start(7, new object());
        Assert.That(h.Stop(new object(), _ => stops++), Is.False);
        Assert.That(h.Stop(null, _ => stops++), Is.False);
        Assert.That(stops, Is.EqualTo(0));
        Assert.That(h.Id, Is.EqualTo(0));
    }

    [Test]
    public void AnEffectThatDidNotSpawnKeepsNothing()
    {
        var layer = new object();
        var h = new KeptEffectHandle();
        int stops = 0;
        h.Start(0, layer);
        Assert.That(h.Stop(layer, _ => stops++), Is.False);
        Assert.That(stops, Is.EqualTo(0));
    }
}
