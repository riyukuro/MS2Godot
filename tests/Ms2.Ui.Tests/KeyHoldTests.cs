using Ms2.Ui.Touch;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>An action that keys and fingers hold together, and the keys of one frame.</summary>
[TestFixture]
public class KeyHoldTests
{
    [Test]
    public void ItIsHeldUntilTheLastLetsGo()
    {
        var said = new List<bool>();
        var h = new KeyHold { Changed = said.Add };
        h.Set(KeyHold.Key(0), true);
        h.Set(KeyHold.Key(0), true);
        h.Set(KeyHold.Finger(2), true);
        h.Set(KeyHold.Key(0), false);
        Assert.That((h.Held, said.Count), Is.EqualTo((true, 1)), "the finger still holds it");
        h.Set(KeyHold.Finger(1), true);
        h.Set(KeyHold.Finger(2), false);
        Assert.That(h.Held, Is.True, "the second finger holds it");
        h.Set(KeyHold.Finger(1), false);
        Assert.That(said, Is.EqualTo(new[] { true, false }));
        h.LetGo();
        h.Set(KeyHold.Finger(99), true);
        Assert.That((h.Held, said.Count), Is.EqualTo((false, 2)));
    }

    [Test]
    public void LetGoEndsItOnceAndALateReleaseSaysNothing()
    {
        var said = new List<bool>();
        var h = new KeyHold { Changed = said.Add };
        h.Set(KeyHold.Key(1), true);
        h.Set(KeyHold.Finger(0), true);
        h.LetGo();
        h.Set(KeyHold.Key(1), false);
        h.Set(KeyHold.Finger(0), false);
        Assert.That(said, Is.EqualTo(new[] { true, false }));
    }

    [Test]
    public void AKeyLetGoAndStruckAgainInOneFrameIsDown()
    {
        var k = new KeyEdges(8);
        k.Up(3);
        k.Down(3);
        Assert.That((k.Pressed(3), k.Released(3)), Is.EqualTo((true, false)));
        k.Down(4);
        k.Up(4);
        Assert.That((k.Pressed(4), k.Released(4)), Is.EqualTo((true, true)), "a short tap is both");
        k.Clear();
        for (int i = -1; i < 9; i++) Assert.That(k.Pressed(i) || k.Released(i), Is.False);
        k.Down(-1); k.Down(8); k.Up(8);
    }
}
