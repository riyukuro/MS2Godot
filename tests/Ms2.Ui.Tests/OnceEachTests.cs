using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public class OnceEachTests
{
    [Test]
    public void ARequestIsOutOnceUntilItsAnswerOrFiveSeconds()
    {
        long now = 1000;
        var gone = new List<int>();
        var once = new OnceEach { Now = () => now, Gone = gone.Add };
        Assert.That((once.Begin(1), once.Begin(1), once.Begin(2), once.Out(1), once.Any), Is.EqualTo((true, false, true, true, true)));
        Assert.That((once.End(1), once.End(1), once.Out(1), once.Begin(1)), Is.EqualTo((true, false, false, true)));
        now += 4999;
        Assert.That(once.Begin(2), Is.False);
        once.Expire();
        Assert.That((once.Out(1), once.Out(2), gone.Count), Is.EqualTo((true, true, 0)), "a second press does not lengthen the wait, and nothing is given up early");
        now += 1;
        once.Expire();
        Assert.That(once.Any, Is.False);
        Assert.That(gone, Is.EquivalentTo(new[] { 1, 2 }));
        Assert.That(once.Begin(1), Is.True, "asked again");
    }

    [Test]
    public void OnlyTheAnsweredOnesAreCleared()
    {
        var once = new OnceEach();
        for (int i = 0; i < 4; i++) once.Begin(i);
        once.Clear(static id => id > 1);
        Assert.That((once.Out(0), once.Out(1), once.Out(2), once.Out(3)), Is.EqualTo((true, true, false, false)));
        once.Clear();
        Assert.That(once.Any, Is.False);
    }
}
