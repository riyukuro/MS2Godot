using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The held state of the left and right Ctrl, Shift, Alt and Windows keys (<see cref="KeySides"/>). The engine's held query has
/// only the physical key, which both sides share, so a read by the physical key alone (the shape before KeySides: held = the
/// physical key's state) holds both sides whenever one is down. NiInputKeyboard::KeyIsDown reads each id on its own.
/// </summary>
public class KeySidesTests
{
    static readonly (int Left, int Right)[] Pairs = { (0x1d, 0x6b), (0x2a, 0x36), (0x38, 0x76), (0x82, 0x83) };

    [Test]
    public void ThePairsAreTheIdsThatShareAPhysicalKey()
    {
        foreach (var (left, right) in Pairs)
        {
            Assert.That(KeyboardKeys.OtherSideOf(left), Is.EqualTo(right), KeyboardKeys.NiName(left));
            Assert.That(KeyboardKeys.OtherSideOf(right), Is.EqualTo(left), KeyboardKeys.NiName(right));
        }
        int paired = 0;
        for (int id = 0; id < KeyboardKeys.Count; id++)
            if (KeyboardKeys.OtherSideOf(id) != 0) paired++;
        Assert.That(paired, Is.EqualTo(8), "only the Ctrl, Shift, Alt and Windows ids have another side");
        Assert.That(KeyboardKeys.OtherSideOf(0x1a), Is.Zero, "KEY_LBRACKET is no side of KEY_RBRACKET");
        Assert.That(KeyboardKeys.OtherSideOf(-1), Is.Zero);
        Assert.That(KeyboardKeys.OtherSideOf(KeyboardKeys.Count), Is.Zero);
    }

    [TestCaseSource(nameof(Pairs))]
    public void TheLeftKeyDownHoldsTheLeftIdOnly((int Left, int Right) pair)
    {
        var sides = new KeySides();
        sides.Set(pair.Left, true);
        // the physical key is down (the left side is), so a read by the physical key alone holds both
        Assert.That(sides.IsDown(pair.Left, physicalDown: true), Is.True);
        Assert.That(sides.IsDown(pair.Right, physicalDown: true), Is.False, "the right side is up");
        Assert.That(sides.Pressed(pair.Left), Is.True);
        Assert.That(sides.Pressed(pair.Right), Is.False);
    }

    [TestCaseSource(nameof(Pairs))]
    public void TheRightKeyDownHoldsTheRightIdOnly((int Left, int Right) pair)
    {
        var sides = new KeySides();
        sides.Set(pair.Right, true);
        Assert.That(sides.IsDown(pair.Right, physicalDown: true), Is.True);
        Assert.That(sides.IsDown(pair.Left, physicalDown: true), Is.False, "the left side is up");
    }

    [Test]
    public void ReleasingOneSideKeepsTheOtherHeld()
    {
        // the engine drops the physical key on either side's release, while the other side is still down
        var sides = new KeySides();
        sides.Set(0x1d, true);
        sides.Set(0x6b, true);
        sides.Set(0x1d, false);
        Assert.That(sides.IsDown(0x6b, physicalDown: false), Is.True);
        Assert.That(sides.IsDown(0x1d, physicalDown: false), Is.False);
        sides.Set(0x6b, false);
        Assert.That(sides.IsDown(0x6b, physicalDown: false), Is.False);
    }

    [Test]
    public void BothSidesAreUpAfterTheFocusIsLost()
    {
        var sides = new KeySides();
        sides.Set(0x2a, true);
        sides.Set(0x76, true);
        sides.Clear();   // the releases went to another window
        foreach (var (left, right) in Pairs)
        {
            Assert.That(sides.IsDown(left, physicalDown: false), Is.False, KeyboardKeys.NiName(left));
            Assert.That(sides.IsDown(right, physicalDown: false), Is.False, KeyboardKeys.NiName(right));
            Assert.That(sides.Pressed(left) || sides.Pressed(right), Is.False);
        }
    }

    [Test]
    public void AKeyWithNoSideReadsThePhysicalKey()
    {
        var sides = new KeySides();
        sides.Set(0x10, true);   // Q: no side, not kept
        Assert.That(sides.Pressed(0x10), Is.False);
        Assert.That(sides.IsDown(0x10, physicalDown: true), Is.True);
        Assert.That(sides.IsDown(0x10, physicalDown: false), Is.False);
        Assert.That(sides.IsDown(0x39, physicalDown: true), Is.True, "Space");
    }

    [Test]
    public void WithNoSideSeenBothSidesReadThePhysicalKey()
    {
        // a platform that names no side, or a key held from before the window had the focus: as before, both sides
        var sides = new KeySides();
        Assert.That(sides.IsDown(0x1d, physicalDown: true), Is.True);
        Assert.That(sides.IsDown(0x6b, physicalDown: true), Is.True);
        Assert.That(sides.IsDown(0x6b, physicalDown: false), Is.False);
    }
}
