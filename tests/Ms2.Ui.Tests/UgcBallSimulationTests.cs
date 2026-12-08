using System.Numerics;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// CUGCBallObject (ugcballobject.cpp:66-370): the radius clamp, the floor contact against the scene's bounce threshold
/// (NX_BOUNCE_THRESHOLD -10, ms2.cpp:1077) and PhysX's sleep, the owner's 100 ms sync, the sync's error worked off once,
/// the kick from the world pass's movers loop (worldservice_1.cpp:9378-9391, FUN_140ded420) and the 0-byte tick.
/// </summary>
public class UgcBallSimulationTests
{
    const float Dt = 1f / 60f, Gravity = -980f;
    const long Owner = 500, Other = 999;
    static readonly Func<UgcBallEntity, float?> Floor0 = _ => 0f;
    static readonly Func<UgcBallEntity, float?> NoFloor = _ => null;

    static (UgcBallManager Mgr, UgcBallEntity Ball) One(float z, float radius = 75f, long my = Owner)
    {
        var mgr = new UgcBallManager();
        mgr.Apply(new UgcBallMessage.Add(1, Owner, 0f, 0f, z, radius), my);
        return (mgr, mgr.Find(1)!);
    }

    // a 200 x 200 x 200 box area at the caster's place (HitBox.Pose reaches forward from the position)
    static SkillHitShape Area(Vector3 at) =>
        SkillHitShape.Pose(new SkillRangeShape { Shape = 1, Width = 200, Distance = 200, Height = 200 }, 0, at, Vector3.Zero);

    [Test]
    public void RadiusClampsTo60To300AndScaleIsRadiusOver75()
    {
        var mgr = new UgcBallManager();
        mgr.Apply(new UgcBallMessage.Add(1, 100, 0f, 0f, 300f, 20f), 100);
        mgr.Apply(new UgcBallMessage.Add(2, 100, 0f, 0f, 300f, 500f), 100);
        mgr.Apply(new UgcBallMessage.Add(3, 100, 0f, 0f, 300f, 150f), 100);
        mgr.Apply(new UgcBallMessage.Add(4, 100, 0f, 0f, 300f, float.NaN), 100);
        Assert.That((mgr.Find(1)!.Radius, mgr.Find(2)!.Radius, mgr.Find(3)!.Radius), Is.EqualTo((60f, 300f, 150f)));
        Assert.That(mgr.Find(2)!.Scale, Is.EqualTo(4f).Within(1e-4f));
        Assert.That(mgr.Find(4)!.Radius, Is.EqualTo(60f), "a NaN radius keeps the ball drawable");
        // CreateActor (:171-172): the sphere's centre is half a radius under the packet's z
        Assert.That(mgr.Find(3)!.PositionMs2.Z, Is.EqualTo(300f - 75f));
    }

    /// <summary>A drop from z 300 hits the floor at about 6 m/s, under the scene's 10 m/s bounce threshold: no bounce, and the
    /// ball sleeps once below PhysX's sleep velocities for the 0.4 s wake counter.</summary>
    [Test]
    public void ADropFromZ300ComesToRestAndSleeps()
    {
        var (mgr, b) = One(300f);
        int ups = 0;
        for (int i = 0; i < 180; i++)
        {
            mgr.StepAll(Dt, Gravity, Floor0, (uint)(i * 17), Owner, null);
            if (b.LinearVelocity.Z > 0f) ups++;
        }
        Assert.That(ups, Is.Zero, "under the bounce threshold the contact does not bounce");
        Assert.That(b.PositionMs2.Z, Is.EqualTo(75f).Within(1e-3f));
        Assert.That(b.Awake, Is.False);
        Assert.That(b.LinearVelocity, Is.EqualTo(Vector3.Zero));
    }

    /// <summary>A drop from z 2000 hits at about 19 m/s and bounces once at half that (restitution 1 against the ground's 0,
    /// averaged); the second contact is under 10 m/s and the ball settles.</summary>
    [Test]
    public void AHighDropBouncesOnceAtHalfSpeedThenSettles()
    {
        var (mgr, b) = One(2000f);
        int bounces = 0;
        bool wasDown = false;
        float firstUp = 0f;
        for (int i = 0; i < 600; i++)
        {
            float before = b.LinearVelocity.Z;
            mgr.StepAll(Dt, Gravity, Floor0, (uint)(i * 17), Owner, null);
            if (before < 0f) wasDown = true;
            if (wasDown && b.LinearVelocity.Z > 0f)
            {
                bounces++;
                wasDown = false;
                if (bounces == 1) firstUp = b.LinearVelocity.Z;
            }
        }
        Assert.That(bounces, Is.EqualTo(1));
        Assert.That(firstUp, Is.GreaterThan(UgcBallEntity.BounceThreshold * 0.5f).And.LessThan(UgcBallEntity.BounceThreshold));
        Assert.That(b.Awake, Is.False);
    }

    /// <summary>The wake counter runs down only while both velocities stay under the sleep values: a ball at the top of its
    /// flight is slow for less than 0.4 s and falls back.</summary>
    [Test]
    public void TheApexOfAKickDoesNotFreezeTheBall()
    {
        var (mgr, b) = One(75f);
        for (int i = 0; i < 60; i++) mgr.StepAll(Dt, Gravity, Floor0, (uint)(i * 17), Owner, null);
        Assert.That(b.Awake, Is.False);
        // 300 N for one step: 5 m/s up, the hit goes to the owner (FUN_140dee220)
        Assert.That(mgr.Apply(new UgcBallMessage.Hit(1, Owner, 0f, 0f, 300f, 0f, 0f, 0f), Owner), Is.True);
        Assert.That(b.Awake, Is.True);
        float top = 0f;
        for (int i = 0; i < 120; i++)
        {
            mgr.StepAll(Dt, Gravity, Floor0, (uint)(2000 + i * 17), Owner, null);
            top = MathF.Max(top, b.PositionMs2.Z);
            if (b.PositionMs2.Z > 76f) Assert.That(b.Awake, Is.True, $"asleep in the air at step {i}");
        }
        Assert.That(top, Is.GreaterThan(75f + 100f));
        Assert.That(b.PositionMs2.Z, Is.EqualTo(75f).Within(1e-3f), "back on the floor");
    }

    [Test]
    public void TheOwnerSyncsEvery100MsAndNobodyElseDoes()
    {
        var (mgr, b) = One(200f);
        int sent = 0;
        Action<UgcBallEntity> onSync = _ => sent++;
        for (int i = 0; i < 18; i++) mgr.StepAll(Dt, Gravity, Floor0, (uint)(i * 17 + 100), Owner, onSync);
        Assert.That(sent, Is.EqualTo(3), "117, 236 and 355 ms");
        sent = 0;
        for (int i = 0; i < 18; i++) mgr.StepAll(Dt, Gravity, Floor0, (uint)(1000 + i * 17), Other, onSync);
        Assert.That(sent, Is.Zero);
        Assert.That(mgr.Apply(new UgcBallMessage.Update(1, Owner, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f), Owner), Is.False,
            "the owner's own sync is skipped");
    }

    /// <summary>Two syncs before a step: the error of the last one is worked off once, so the ball ends on the packet's
    /// position without passing it.</summary>
    [Test]
    public void ABurstOfSyncsConvergesOnThePacketWithoutOvershoot()
    {
        var (mgr, b) = One(75f, my: Other);
        var start = b.PositionMs2;
        var target = start + new Vector3(100f, 0f, 0f);
        for (int k = 0; k < 2; k++)
            mgr.Apply(new UgcBallMessage.Update(1, Owner, target.X, target.Y, target.Z, 0f, 0f, 0f, 0f, 0f, 0f), Other);
        float maxX = float.MinValue;
        for (int i = 0; i < 300; i++)
        {
            mgr.StepAll(Dt, 0f, NoFloor, (uint)(i * 17), Other, null);
            maxX = MathF.Max(maxX, b.PositionMs2.X);
        }
        Assert.That(maxX, Is.LessThanOrEqualTo(target.X + 0.01f), "no overshoot");
        Assert.That(b.PositionMs2.X, Is.EqualTo(target.X).Within(0.05f), "the remote ball reaches the owner's position (the error stops under 0.035 units)");
    }

    [Test]
    public void ASyncAtRestDoesNotWakeASleepingBallAndAMovingOneDoes()
    {
        var (mgr, b) = One(75f, my: Other);
        b.Awake = false;
        var p = b.PositionMs2;
        mgr.Apply(new UgcBallMessage.Update(1, Owner, p.X, p.Y, p.Z, 0f, 0f, 0f, 0f, 0f, 0f), Other);
        Assert.That(b.Awake, Is.False);
        mgr.Apply(new UgcBallMessage.Update(1, Owner, p.X, p.Y, p.Z, 2f, 0f, 0f, 0f, 0f, 0f), Other);
        Assert.That(b.Awake, Is.True);
        b.Awake = false;
        mgr.WakeAll();
        Assert.That(b.Awake, Is.True, "a gravity change wakes every ball (FUN_141bca630)");
    }

    /// <summary>The movers loop tests each ball against the first registered area only (FUN_140ded420 returns 1 either way);
    /// a hit sends the record's direction with z + 0.75, times 1500, and the unit direction from the ball to the player.</summary>
    [Test]
    public void TheMoversLoopKicksWithTheFirstAreaOnly()
    {
        var (mgr, b) = One(75f + 37.5f);
        var player = b.PositionMs2 + new Vector3(0f, 300f, 0f);
        var kicks = new List<HomeActionBallHitRequest>();

        var pass = new TombTagPass();
        var far = new TagRecord { BrokenOffence = 1, Dir = new Vector3(1f, 0f, 0f) };
        var near = new TagRecord { BrokenOffence = 1, Dir = new Vector3(0f, -1f, 0f) };
        pass.Register(far, Area(new Vector3(5000f, 0f, 0f)));
        pass.Register(near, Area(b.PositionMs2));
        Assert.That(pass.RunMovers(mgr, player, kicks), Is.Zero, "the second area is never tested");
        pass.End();
        Assert.That(pass.Count, Is.Zero);

        pass.Register(near, Area(b.PositionMs2));
        Assert.That(pass.RunMovers(mgr, player, kicks), Is.EqualTo(1));
        var k = kicks[0];
        Assert.That(k.ObjectId, Is.EqualTo(1));
        Assert.That((k.Fx, k.Fy, k.Fz), Is.EqualTo((0f, -1500f, 0.75f * 1500f)));
        Assert.That((k.Dx, k.Dy, k.Dz), Is.EqualTo((0f, 1f, 0f)));
        Assert.That(pass.RunMovers(mgr, player, kicks), Is.EqualTo(1), "the record keeps no entity: the area kicks again");
        Assert.That(new TombTagPass().RunMovers(mgr, player, kicks), Is.Zero, "no area, no kick");
    }

    [Test]
    public void TheTombLoopLeavesTheAreasForTheMovers()
    {
        var (mgr, b) = One(75f + 37.5f);
        var pass = new TombTagPass();
        pass.Register(new TagRecord { BrokenOffence = 1 }, Area(b.PositionMs2));
        pass.RunTombs(ReadOnlySpan<TombTarget>.Empty, new List<TombHit>());
        Assert.That(pass.Count, Is.EqualTo(1));
        var kicks = new List<HomeActionBallHitRequest>();
        Assert.That(pass.RunMovers(mgr, b.PositionMs2 + new Vector3(0f, 300f, 0f), kicks), Is.EqualTo(1));
    }

    [Test]
    public void AHitGoesToTheOwnerOnlyAndRemoveDrops()
    {
        var (mgr, b) = One(75f, my: Other);
        Assert.That(mgr.Apply(new UgcBallMessage.Hit(1, Owner, 100f, 0f, 0f, 1f, 0f, 0f), Other), Is.False);
        Assert.That(b.LinearVelocity, Is.EqualTo(Vector3.Zero));
        Assert.That(mgr.Apply(new UgcBallMessage.Hit(1, Other, 100f, 0f, 0f, 1f, 0f, 0f), Other), Is.True);
        Assert.That(b.LinearVelocity.X, Is.GreaterThan(0f));
        int removed = 0;
        mgr.Removed += _ => removed++;
        mgr.Apply(new UgcBallMessage.Remove(1), Other);
        Assert.That((mgr.Find(1), mgr.Count, removed), Is.EqualTo(((UgcBallEntity)null, 0, 1)));
    }

    /// <summary>The floor is asked only for an awake ball (the layer's ray then runs only while a ball moves).</summary>
    [Test]
    public void TheFloorIsReadOnlyForAnAwakeBall()
    {
        var (mgr, b) = One(75f);
        int asked = 0;
        Func<UgcBallEntity, float?> counting = _ => { asked++; return 0f; };
        for (int i = 0; i < 60; i++) mgr.StepAll(Dt, Gravity, counting, (uint)(i * 17), Owner, null);
        Assert.That(b.Awake, Is.False);
        asked = 0;
        for (int i = 0; i < 60; i++) mgr.StepAll(Dt, Gravity, counting, (uint)(2000 + i * 17), Owner, null);
        Assert.That(asked, Is.Zero);
    }

    [Test]
    public void StepAllAllocatesNothingPerFrame()
    {
        var mgr = new UgcBallManager();
        for (int i = 1; i <= 10; i++) mgr.Apply(new UgcBallMessage.Add(i, Owner, i * 300f, 0f, 2000f, 75f), Owner);
        Action<UgcBallEntity> noop = _ => { };
        uint now = 1000;
        mgr.StepAll(Dt, Gravity, Floor0, now, Owner, noop);
        long bytes = Alloc.Least(() =>
        {
            for (int i = 0; i < 1000; i++)
            {
                now += 16;
                if (i % 200 == 0) mgr.WakeAll();
                mgr.StepAll(Dt, Gravity, Floor0, now, Owner, noop);
            }
        });
        Assert.That(bytes, Is.EqualTo(0), "UgcBallManager.StepAll allocates 0 bytes per frame");
    }

    // a wall across x = 500 facing -x, as the layer's sweep would find it
    static bool WallAt500(Vector3 from, Vector3 to, out Vector3 hit, out Vector3 normal)
    {
        hit = normal = default;
        if (from.X > 500f || to.X < 500f) return false;
        float t = (500f - from.X) / (to.X - from.X);
        hit = from + (to - from) * t;
        normal = new Vector3(-1f, 0f, 0f);
        return true;
    }

    /// <summary>The kick's 25 m/s (1500 for one 1/60 s step on a 1 kg ball) took the ball through walls, since the port's only
    /// static shape was the floor ray: the sweep stops it a radius short of the wall and sends it back at the restitution.</summary>
    [Test]
    public void AKickedBallStopsAtAWallAndBouncesBack()
    {
        var (mgr, b) = One(75f + 37.5f);
        b.LinearVelocity = new Vector3(25f, 0f, 0f);
        b.WakeUp();
        float maxX = float.MinValue, minVx = float.MaxValue;
        for (int i = 0; i < 120; i++)
        {
            mgr.StepAll(Dt, Gravity, Floor0, (uint)(i * 17), Owner, null, WallAt500);
            maxX = MathF.Max(maxX, b.PositionMs2.X);
            minVx = MathF.Min(minVx, b.LinearVelocity.X);
        }
        Assert.That(maxX, Is.LessThanOrEqualTo(500f - b.Radius + 1e-3f), "the ball's surface never passes the wall");
        Assert.That(minVx, Is.LessThan(-5f), "the velocity into the wall bounces back at half its speed");
        Assert.That(b.PositionMs2.X, Is.LessThan(500f - b.Radius));
    }

    /// <summary>A floor-like hit (a normal steeper than the wall limit) is the floor ray's, not a wall: the move goes on.</summary>
    [Test]
    public void AFlatHitIsNotAWall()
    {
        var (mgr, b) = One(75f + 37.5f);
        b.LinearVelocity = new Vector3(5f, 0f, 0f);
        b.WakeUp();
        BallWallSweep ramp = (Vector3 from, Vector3 to, out Vector3 hit, out Vector3 normal) =>
        {
            hit = (from + to) * 0.5f;
            normal = Vector3.Normalize(new Vector3(-0.3f, 0f, 1f));
            return true;
        };
        mgr.StepAll(Dt, Gravity, Floor0, 0u, Owner, null, ramp);
        Assert.That(b.PositionMs2.X, Is.GreaterThan(5f), "5 m/s for 1/60 s is 8.3 units");
    }

    /// <summary>A live run: the kicked ball left the home plot, found no floor and fell for good (z -340267 after
    /// 5 s) while its owner synced it. It goes back to rest where it last touched the floor, and the owner syncs that.</summary>
    [Test]
    public void ABallOffTheFieldGoesBackToItsLastRestPoint()
    {
        var (mgr, b) = One(75f + 37.5f);
        Func<UgcBallEntity, float?> plot = e => e.PositionMs2.X < 1000f ? 0f : null;
        int syncs = 0;
        Action<UgcBallEntity> onSync = _ => syncs++;
        for (int i = 0; i < 30; i++) mgr.StepAll(Dt, Gravity, plot, (uint)(i * 17), Owner, onSync);
        b.LinearVelocity = new Vector3(25f, 0f, 0f);
        b.WakeUp();
        bool reset = false;
        uint now = 1000;
        for (int i = 0; i < 600 && !reset; i++)
        {
            now += 17;
            mgr.StepAll(Dt, Gravity, plot, now, Owner, onSync);
            reset = !b.Awake && b.PositionMs2.Z > -1f;
            Assert.That(b.PositionMs2.Z, Is.GreaterThan(-UgcBallEntity.FallResetDepth - 200f), "it never falls on for good");
        }
        Assert.That(reset, Is.True, "the ball came back");
        Assert.That(b.PositionMs2.X, Is.LessThan(1000f), "to the last point the floor was read on the plot");
        Assert.That(b.PositionMs2.Z, Is.EqualTo(b.Radius).Within(1e-3f), "resting on the floor");
        Assert.That(b.RestMs2, Is.EqualTo(b.PositionMs2));
        Assert.That(b.LinearVelocity, Is.EqualTo(Vector3.Zero));
        int before = syncs;
        mgr.StepAll(Dt, Gravity, plot, now + 200, Owner, onSync);
        Assert.That(syncs, Is.EqualTo(before + 1), "the owner keeps syncing the ball where it is back");
    }
}
