using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The keys an own combination used up (<see cref="TakenKeys"/>).</summary>
public class TakenKeysTests
{
    const int Y = 0x15, Z = 0x2c;

    [Test]
    public void EachKeyIsTakenUntilItIsLetGo()
    {
        var keys = new TakenKeys();
        keys.Take(Z);
        keys.Take(Y);
        Assert.That(keys.IsTaken(Z) && keys.IsTaken(Y), Is.True);
        keys.Release(Z);
        Assert.That(keys.IsTaken(Z), Is.False);
        Assert.That(keys.IsTaken(Y), Is.True, "the other key is still down");
        keys.Clear();
        Assert.That(keys.IsTaken(Y), Is.False);
    }

    [TestCase(-1)]
    [TestCase(KeyboardKeys.Count)]
    [TestCase(0x493e3)]
    public void AnIdThatIsNoKeyboardKeyIsLeftAlone(int id)
    {
        var keys = new TakenKeys();
        keys.Take(id);
        keys.Release(id);
        Assert.That(keys.IsTaken(id), Is.False);
    }
}
