using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// A placed cube's rotate answer turns its entity over 200 ms (FUN_1410c2840 cubemapinformationservice_3.cpp:1586-1600,
/// CCubeMotionManager::AddRotate and Update cubemotionmanager.cpp:241-327): the eased blend of the degrees, the turn
/// dropped when its time ran out or its cube is gone, and a second answer mid-turn starting where the first one is.
/// </summary>
public class CubeTurnsTests
{
    [Test]
    public void TurnEasesOutOver200Ms()
    {
        var turns = new CubeTurns();
        turns.Add(7, 0f, 90f, CubeCellMap.RotateMilliseconds);
        float seen = float.NaN;
        turns.Update(100f, (k, d) => { Assert.That(k, Is.EqualTo(7)); seen = d; return true; });
        // Unk_EaseOut(0.5) = sqrt(1 - 0.25)
        Assert.That(seen, Is.EqualTo(90f * System.MathF.Sqrt(0.75f)).Within(1e-3f));
        Assert.That(seen, Is.GreaterThan(45f).And.LessThan(90f));
        Assert.That(turns.Count, Is.EqualTo(1));
        turns.Update(100f, (k, d) => { seen = d; return true; });
        Assert.That(seen, Is.EqualTo(90f));
        Assert.That(turns.Count, Is.EqualTo(0));
    }

    [Test]
    public void DegreesBlendStraight()
    {
        // from 270 to 0 the blend runs back through 135, it does not wrap forward
        var turns = new CubeTurns();
        turns.Add(1, 270f, 0f, 200);
        float seen = float.NaN;
        turns.Update(40f, (_, d) => { seen = d; return true; });
        Assert.That(seen, Is.LessThan(270f).And.GreaterThan(0f));
        Assert.That(turns.TryAt(1, out float now), Is.True);
        Assert.That(now, Is.EqualTo(seen));
    }

    [Test]
    public void GoneCubeDropsItsTurn()
    {
        var turns = new CubeTurns();
        turns.Add(3, 0f, 90f, 200);
        turns.Update(16f, (_, _) => false);
        Assert.That(turns.Count, Is.EqualTo(0));
        Assert.That(turns.TryAt(3, out _), Is.False);
    }

    [Test]
    public void SecondTurnStartsWhereTheFirstIs()
    {
        var turns = new CubeTurns();
        turns.Add(5, 0f, 90f, 200);
        turns.Update(100f, (_, _) => true);
        Assert.That(turns.TryAt(5, out float mid), Is.True);
        turns.Add(5, mid, 180f, 200);
        float seen = float.NaN;
        turns.Update(0f, (_, d) => { seen = d; return true; });
        Assert.That(seen, Is.EqualTo(mid));
        turns.Update(200f, (_, d) => { seen = d; return true; });
        Assert.That(seen, Is.EqualTo(180f));
        Assert.That(turns.Count, Is.EqualTo(0));
    }
}
