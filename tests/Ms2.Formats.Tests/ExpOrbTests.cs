using System.Numerics;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The exp orb (CGetExp / CExpEffectInfo, getexp.cpp:227-470): a death's stored exp flies from the npc to the player's dummy along a
/// bezier curve at max(GetExpMinVelocity, distance * GetExpVelocityPer1Length), the arrival fires once, a finished orb goes on the
/// next update, exp 0 starts none, and the table's constants are read on both data sets.
/// </summary>
[DataFixture]
public class ExpOrbTests
{
    const float Frame = 1f / 60f;
    static readonly Vector3 Npc = new(0f, 0f, 0f);

    /// <summary>The compiled-in numbers with the per-frame time factor off, so the arrival time is distance / speed.</summary>
    static ExpOrbConstants Plain() => new() { TimeAcceleration = 1f };

    static float FlyTime(ExpOrbs orbs, Vector3 player, float limit = 10f)
    {
        float t = 0f;
        while (orbs.Live.Count > 0 && orbs.Live[0].State == 0 && t < limit) { orbs.Update(Frame, player, 1f); t += Frame; }
        return t;
    }

    [Test]
    public void OneKillOneOrbStartsAtTheNpcAndArrivesInDistanceOverSpeed()
    {
        var orbs = new ExpOrbs(Plain());
        int arrived = 0;
        orbs.Arrived = _ => arrived++;
        var player = new Vector3(1000f, 0f, 0f);
        var orb = orbs.AddEffect(7001, 25, Npc, player);
        Assert.That(orb, Is.Not.Null);
        Assert.That(orbs.Live.Count, Is.EqualTo(1));
        Assert.That(orb.Position, Is.EqualTo(Npc), "the orb starts at the npc");
        // 1000 units: speed max(250, 1000 * 2) = 2000 a second, so half a second
        Assert.That(orb.Progress, Is.EqualTo(0.5f).Within(1e-4f));
        float t = FlyTime(orbs, player);
        Assert.That(arrived, Is.EqualTo(1));
        Assert.That(orb.State, Is.EqualTo(1));
        Assert.That(t, Is.EqualTo(0.5f).Within(Frame * 1.5f));
    }

    [Test]
    public void ANearNpcFliesAtTheSpeedFloor()
    {
        var orbs = new ExpOrbs(Plain());
        var player = new Vector3(100f, 0f, 0f);
        var orb = orbs.AddEffect(7002, 25, Npc, player);
        // 100 units: max(250, 100 * 2) = 250 a second, so 0.4 s
        Assert.That(orb.Total, Is.EqualTo(250f));
        Assert.That(orb.Progress, Is.EqualTo(0.4f).Within(1e-4f));
        Assert.That(FlyTime(orbs, player), Is.EqualTo(0.4f).Within(Frame * 1.5f));
    }

    [Test]
    public void TheTimeFactorMakesItArriveNoLater()
    {
        var player = new Vector3(1000f, 300f, 0f);
        var plain = new ExpOrbs(Plain());
        plain.AddEffect(7003, 1, Npc, player);
        var fast = new ExpOrbs(new ExpOrbConstants());
        fast.AddEffect(7003, 1, Npc, player);
        float a = FlyTime(plain, player), b = FlyTime(fast, player);
        Assert.That(b, Is.LessThanOrEqualTo(a));
        Assert.That(b, Is.GreaterThan(0.1f));
    }

    [Test]
    public void ThePathLeavesTheNpcAndEndsAtThePlayer()
    {
        var k = new ExpOrbConstants { TimeAcceleration = 1f, Control0 = new Vector3(-0.5f, 0f, 0.25f), Control1 = new Vector3(0.5f, -0.25f, 0.5f) };
        var orbs = new ExpOrbs(k);
        var player = new Vector3(600f, 200f, 50f);
        var orb = orbs.AddEffect(7004, 1, Npc, player);
        var points = new List<Vector3> { orb.Position };
        for (int i = 0; i < 200 && orb.State == 0; i++) { orbs.Update(Frame, player, 1f); points.Add(orb.Position); }
        Assert.That(orb.State, Is.EqualTo(1));
        Assert.That((points[0] - Npc).Length(), Is.EqualTo(0f));
        Assert.That((points[^1] - player).Length(), Is.LessThan(k.CollisionRadius + 100f), "it ends near the player");
        Assert.That(points.Any(p => MathF.Abs(p.Z) > 1f || MathF.Abs(p.Y - p.X * 200f / 600f) > 1f), "the spread bends the path off the straight line");
    }

    [Test]
    public void AStraightSpreadFliesTheLine()
    {
        var orbs = new ExpOrbs(Plain());
        var player = new Vector3(0f, 800f, 0f);
        var orb = orbs.AddEffect(7005, 1, Npc, player);
        // the control point is the source (no spread): GetBezierPoint's line start + (end - start) * t
        for (int i = 0; i < 10; i++) orbs.Update(Frame, player, 1f);
        Assert.That(orb.Position.X, Is.EqualTo(0f).Within(1e-3f));
        Assert.That(orb.Position.Z, Is.EqualTo(0f).Within(1e-3f));
        Assert.That(orb.Position.Y, Is.EqualTo(800f * orb.Elapsed / orb.Progress).Within(0.1f));
    }

    [Test]
    public void TheArrivalFiresOnceAndTheOrbGoesOnTheNextUpdate()
    {
        var orbs = new ExpOrbs(Plain());
        int arrived = 0, started = 0;
        orbs.Arrived = _ => arrived++;
        orbs.Started = _ => started++;
        var player = new Vector3(300f, 0f, 0f);
        orbs.AddEffect(7006, 1, Npc, player);
        FlyTime(orbs, player);
        Assert.That(arrived, Is.EqualTo(1));
        Assert.That(orbs.Live.Count, Is.EqualTo(1), "the finished orb stays for one more update");
        orbs.Update(Frame, player, 1f);
        Assert.That(orbs.Live.Count, Is.EqualTo(0));
        for (int i = 0; i < 30; i++) orbs.Update(Frame, player, 1f);
        Assert.That((arrived, started), Is.EqualTo((1, 1)), "no second arrival");
    }

    [Test]
    public void TwoDeathsTwoOrbs()
    {
        var orbs = new ExpOrbs(Plain());
        int arrived = 0;
        orbs.Arrived = _ => arrived++;
        var player = new Vector3(500f, 0f, 0f);
        var a = orbs.AddEffect(7007, 10, Npc, player);
        var b = orbs.AddEffect(7008, 10, new Vector3(0f, 400f, 0f), player);
        Assert.That(orbs.Live.Count, Is.EqualTo(2));
        Assert.That(a, Is.Not.SameAs(b));
        Assert.That(b.Position, Is.EqualTo(new Vector3(0f, 400f, 0f)));
        for (int i = 0; i < 120; i++) orbs.Update(Frame, player, 1f);
        Assert.That(arrived, Is.EqualTo(2));
        Assert.That(orbs.Live.Count, Is.EqualTo(0));
    }

    [Test]
    public void NoExpOrNoObjectStartsNoOrb()
    {
        var orbs = new ExpOrbs(Plain());
        int started = 0;
        orbs.Started = _ => started++;
        Assert.That(orbs.AddEffect(7009, 0, Npc, Vector3.UnitX * 100f), Is.Null);
        Assert.That(orbs.AddEffect(0, 50, Npc, Vector3.UnitX * 100f), Is.Null);
        Assert.That((orbs.Live.Count, started), Is.EqualTo((0, 0)));
    }

    [Test]
    public void ArrivalInsideTheSphereStopsOnItsSurface()
    {
        // the ray from the orb away from the target meets the sphere's far side at radius * scale
        Assert.That(ExpOrb.RaySphere(new Vector3(10f, 0f, 0f), new Vector3(10f, 0f, 0f), Vector3.Zero, 15f * 2f, out var hit), Is.True);
        Assert.That(hit.X, Is.EqualTo(30f).Within(1e-3f));
        Assert.That(ExpOrb.RaySphere(new Vector3(100f, 0f, 0f), new Vector3(100f, 0f, 0f), Vector3.Zero, 15f, out _), Is.False, "outside: it stays where it is");
    }

    [Test]
    public void AnUpdateAllocatesNothingAfterWarmUp()
    {
        var orbs = new ExpOrbs(new ExpOrbConstants());
        var player = new Vector3(700f, 100f, 0f);
        long arrived = 0;
        orbs.Arrived = _ => arrived++;
        void Round()
        {
            for (int n = 0; n < 5; n++) orbs.AddEffect(8000 + n, 5, new Vector3(n * 50f, 0f, 0f), player);
            for (int i = 0; i < 200; i++) orbs.Update(Frame, player, 1f);
        }
        for (int i = 0; i < 3; i++) Round();   // warm-up: the pool and the list reach their size
        long bytes = long.MaxValue;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20; i++) Round();
            bytes = Math.Min(bytes, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.That(arrived, Is.EqualTo(5 * 63));
        Assert.That(bytes, Is.EqualTo(0), "adding, moving and collecting pooled orbs allocates nothing");
    }

    // the table's constants (CExpEffectInfo::InitConstants): the data's rows, not the compiled-in defaults
    [DataCase("MS2_GMS2_DATA")]
    [DataCase("MS2_DATA")]
    [GameData]
    public void TheDataSetsConstantsAreRead(string data)
    {
        using var packs = new PackSet(DataSets.Dir());
        var k = ExpOrbConstants.From(Ms2.Ui.FeatureElements.Constants(packs));
        TestContext.Out.WriteLine($"{data}: min {k.MinVelocity}, per length {k.VelocityPer1Length}, accel {k.TimeAcceleration}, radius {k.CollisionRadius}, " +
                                  $"control {k.Control0} {k.Control1}, dummy {k.TargetDummy}");
        Assert.That((k.MinVelocity, k.VelocityPer1Length, k.TimeAcceleration, k.CollisionRadius), Is.EqualTo((250f, 2f, 1.02f, 15f)));
        Assert.That(k.Control0, Is.EqualTo(new Vector3(-0.5f, 0f, 0.25f)));
        Assert.That(k.Control1, Is.EqualTo(new Vector3(0.5f, -0.25f, 0.5f)));
        Assert.That(k.TargetDummy, Is.EqualTo("Eff_Body"), "the table's dummy, not the compiled-in Eff_Dummy");
    }

    [Test]
    public void APoint3RowReadsItsThreeNumbers()
    {
        var k = ExpOrbConstants.From(new ClientConstants(new Dictionary<string, string>
        {
            ["GetExpControlValue0"] = "-0.5, 0 ,0.25", ["GetExpTargetPCDummyName"] = "Eff_Chest",
        }));
        Assert.That(k.Control0, Is.EqualTo(new Vector3(-0.5f, 0f, 0.25f)));
        Assert.That(k.Control1, Is.EqualTo(Vector3.Zero), "no row: zero");
        Assert.That(k.TargetDummy, Is.EqualTo("Eff_Chest"));
        Assert.That(ExpOrbConstants.From(new ClientConstants(new Dictionary<string, string>())).TargetDummy, Is.EqualTo("Eff_Dummy"));
    }
}
