using System.Numerics;
using Ms2.Net.Replay;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// NpcStepGround on made-up fields: a moving npc's straight line between two floor points ~0.3 s apart (CNpc::vfunc_53
/// @0x1410952f0 adds the block velocity per frame, unit_14108e1e0_npcactorandvibrate.cpp:2350) cuts under the step edges it
/// passes; the drawn point plus the lift is never under the ground + 3, and the lift never puts it higher than that.
/// </summary>
public class NpcStepGroundTests
{
    /// <summary>Level boxes along x (each spans every y): a ray straight down meets the highest top at or under its start.</summary>
    sealed class Boxes : INpcGroundProbe
    {
        public readonly List<(float X0, float X1, float Top)> Tops = new();
        public int Calls;
        public bool Down(float x, float y, float top, float bottom, out float z)
        {
            Calls++;
            z = float.NegativeInfinity;
            foreach (var b in Tops)
                if (x >= b.X0 && x < b.X1 && b.Top <= top && b.Top >= bottom && b.Top > z) z = b.Top;
            return z > float.NegativeInfinity;
        }
        /// <summary>The top at x (these fields have one surface over each x).</summary>
        public float Floor(float x)
        {
            Down(x, 0, float.PositiveInfinity, float.NegativeInfinity, out float z);
            return z;
        }
    }

    /// <summary>A ramp from (x0, z0) up to (x1, z1).</summary>
    sealed class Ramp : INpcGroundProbe
    {
        public float X0, X1, Z0, Z1;
        public int Calls;
        public bool Down(float x, float y, float top, float bottom, out float z)
        {
            Calls++;
            float t = Math.Clamp((x - X0) / (X1 - X0), 0f, 1f);
            z = Z0 + (Z1 - Z0) * t;
            return z <= top && z >= bottom;
        }
    }

    /// <summary>Flat floor at 0 to x = 0, then <paramref name="steps"/> steps of <paramref name="rise"/> each
    /// <paramref name="run"/> deep, then a landing.</summary>
    static Boxes Stairs(int steps, float run, float rise)
    {
        var g = new Boxes();
        g.Tops.Add((-1000f, 0f, 0f));
        for (int i = 0; i < steps; i++) g.Tops.Add((i * run, (i + 1) * run, (i + 1) * rise));
        g.Tops.Add((steps * run, steps * run + 1000f, steps * rise));
        return g;
    }

    /// <summary>The highest top from x over <paramref name="ahead"/> in the walk's direction (1-unit steps).</summary>
    static float Highest(Boxes g, float x, float ahead)
    {
        float z = g.Floor(x);
        for (float d = 1f; d <= MathF.Abs(ahead); d += 1f) z = MathF.Max(z, g.Floor(x + MathF.Sign(ahead) * d));
        return MathF.Max(z, g.Floor(x + ahead));
    }

    /// <summary>Drives one npc through server blocks <paramref name="every"/> s apart: each block is the floor point (ground - 1)
    /// at the npc's x, with the velocity to the next one; frames at 60/s. Returns the worst depth under the ground + 3 (climbing:
    /// the highest ground within NpcStepGround.Lead ahead, so the feet are on a step's top at its edge) and the worst height over
    /// max(that, the chord).</summary>
    static (float Under, float Over, int Frames) Walk(Boxes g, NpcStepGround step, float x0, float x1, float speed, float every)
    {
        float under = 0, over = 0;
        int frames = 0;
        float x = x0;
        float sign = MathF.Sign(x1 - x0);
        while (sign * (x1 - x) > 0)
        {
            float nx = x + sign * speed * every;
            if (sign * (nx - x1) > 0) nx = x1;
            float z = g.Floor(x), nz = g.Floor(nx);
            float dt = MathF.Abs(nx - x) / speed;
            var at = new Vector3(x, 0, z - 1 + 4);
            var vel = new Vector3((nx - x) / dt, 0, (nz - z) / dt);
            step.Begin(at, vel);
            for (float t = 0; t < dt; t += 1f / 60f)
            {
                var p = at + vel * t;
                float lift = step.Lift(p, g);
                float drawn = p.Z + lift;
                float floor = vel.Z > 0 ? Highest(g, p.X, sign * NpcStepGround.Lead) : g.Floor(p.X);
                Assert.That(float.IsFinite(floor) && float.IsFinite(z) && float.IsFinite(nz), $"no ground at {p.X}");
                under = MathF.Max(under, floor + NpcStepGround.Stand - drawn);
                over = MathF.Max(over, drawn - MathF.Max(floor + NpcStepGround.Stand, p.Z));
                frames++;
            }
            x = nx;
        }
        return (under, over, frames);
    }

    [TestCase(0.3f), TestCase(0.5f), TestCase(1f / 3f)]
    public void ALongChordUpTheStairsIsNeverDrawnUnderAStep(float every)
    {
        var g = Stairs(8, 37.5f, 18.75f);
        var (under, over, frames) = Walk(g, new NpcStepGround(), -60f, 400f, 150f, every);
        Assert.That(frames, Is.GreaterThan(100));
        Assert.That(under, Is.LessThanOrEqualTo(0.01f), "drawn under the ground + 3");
        Assert.That(over, Is.LessThanOrEqualTo(0.01f), "drawn over the ground + 3 and the chord");
    }

    [TestCase(0.3f), TestCase(0.5f)]
    public void ALongChordDownTheStairsIsNeverDrawnUnderAStep(float every)
    {
        var g = Stairs(6, 30f, 30f);
        var (under, over, frames) = Walk(g, new NpcStepGround(), 313f, -80f, 170f, every);
        Assert.That(frames, Is.GreaterThan(100));
        Assert.That(under, Is.LessThanOrEqualTo(0.01f), "drawn under the ground + 3");
        Assert.That(over, Is.LessThanOrEqualTo(0.01f));
    }

    [Test]
    public void ClimbingTheFeetAreOnTheNextStepAtItsEdge()
    {
        // one long block up the stairs: just before each riser the npc already stands on the step past it
        var g = Stairs(8, 37.5f, 18.75f);
        var step = new NpcStepGround();
        var at = new Vector3(0, 0, 3);
        var vel = new Vector3(150, 0, 75);
        step.Begin(at, vel);
        for (int k = 1; k < 8; k++)
        {
            float riser = k * 37.5f;
            var p = new Vector3(riser - NpcStepGround.Lead + 1f, 0, 3 + (riser - NpcStepGround.Lead + 1f) * 0.5f);
            float drawn = p.Z + step.Lift(p, g);
            Assert.That(drawn, Is.EqualTo(g.Floor(riser) + NpcStepGround.Stand).Within(0.01f), $"at the riser {riser}");
        }
    }

    [Test]
    public void GoingDownTheFeetStayOnTheStepUntilItsEdge()
    {
        // down: no look ahead, the npc stands on the step it is over until its point passes the edge
        var g = Stairs(8, 37.5f, 18.75f);
        var step = new NpcStepGround();
        var at = new Vector3(300, 0, 150 + 3);
        var vel = new Vector3(-150, 0, -75);
        step.Begin(at, vel);
        for (float x = 299f; x > 10f; x -= 1f)
        {
            var p = new Vector3(x, 0, 3 + x * 0.5f);
            float drawn = p.Z + step.Lift(p, g);
            // over the edge stretch itself (NpcStepGround.Edge wide) the step behind still holds it
            float low = MathF.Max(g.Floor(x) + NpcStepGround.Stand, p.Z), high = MathF.Max(Highest(g, x, NpcStepGround.Edge) + NpcStepGround.Stand, p.Z);
            Assert.That(drawn, Is.InRange(low - 0.01f, high + 0.01f), $"at {x}");
        }
    }

    [Test]
    public void ALevelBlockReadsNothingAndLiftsNothing()
    {
        var g = Stairs(4, 37.5f, 18.75f);
        var step = new NpcStepGround();
        step.Begin(new Vector3(-200, 0, 3), new Vector3(150, 0, 0));
        Assert.That(step.Active, Is.False);
        for (int i = 0; i < 60; i++) Assert.That(step.Lift(new Vector3(-200 + i * 2.5f, 0, 3), g), Is.Zero);
        Assert.That(step.Probes, Is.Zero);
        Assert.That(g.Calls, Is.Zero);
    }

    [Test]
    public void AStandingBlockOrEndLiftsNothing()
    {
        var g = Stairs(4, 37.5f, 18.75f);
        var step = new NpcStepGround();
        step.Begin(new Vector3(10, 0, 3), new Vector3(150, 0, 60));
        Assert.That(step.Active, Is.True);
        step.Begin(new Vector3(10, 0, 3), Vector3.Zero);
        Assert.That(step.Active, Is.False);
        step.Begin(new Vector3(10, 0, 3), new Vector3(150, 0, 60));
        step.End();
        Assert.That(step.Lift(new Vector3(40, 0, 3), g), Is.Zero);
    }

    [Test]
    public void ARoofOverTheLineIsNotAFloor()
    {
        // a ramp under a slab 120 over it: the npc walks under the slab, the ramp is its ground
        var g = new Boxes();
        for (int i = 0; i < 40; i++) g.Tops.Add((i * 10f, i * 10f + 10f, i * 3f));
        g.Tops.Add((0f, 400f, 300f));
        var step = new NpcStepGround();
        var at = new Vector3(0, 0, 2);
        var vel = new Vector3(100, 0, 30);
        step.Begin(at, vel);
        for (float t = 0; t < 3.5f; t += 1f / 60f)
        {
            var p = at + vel * t;
            float lift = step.Lift(p, g);
            Assert.That(p.Z + lift, Is.LessThan(150f), $"lifted onto the roof at {p}");
        }
    }

    [Test]
    public void ARiseHigherThanAStepAheadIsAWallNotAStep()
    {
        // a steep line (a leap) toward a wall 78 high: the wall ahead is not a step to stand on before the npc is over it
        var g = new Boxes();
        g.Tops.Add((-1000f, 20f, 0f));
        g.Tops.Add((20f, 1000f, 78f));
        var step = new NpcStepGround();
        step.Begin(new Vector3(0, 0, 3), new Vector3(100, 0, 200));
        for (float x = 0; x < 20f - NpcStepGround.Edge; x += 0.5f)
        {
            var p = new Vector3(x, 0, 3 + x * 2f);
            Assert.That(p.Z + step.Lift(p, g), Is.LessThanOrEqualTo(MathF.Max(p.Z, NpcStepGround.Stand) + 0.01f), $"lifted onto the wall at {x}");
        }
        // over it, the npc is on its top
        var over = new Vector3(25f, 0, 53f);
        Assert.That(over.Z + step.Lift(over, g), Is.EqualTo(78f + NpcStepGround.Stand).Within(0.01f));
    }

    [Test]
    public void AFloorFarUnderTheLineLiftsNothingAndNoGroundLiftsNothing()
    {
        var g = new Boxes();
        g.Tops.Add((0f, 100f, -300f));
        var step = new NpcStepGround();
        step.Begin(new Vector3(0, 0, 3), new Vector3(100, 0, -20));
        for (float x = 0; x < 200f; x += 5f) Assert.That(step.Lift(new Vector3(x, 0, 3 - x * 0.2f), g), Is.Zero);
    }

    [Test]
    public void ASlopeIsReadAsALine()
    {
        // the chord runs 3 over a ramp: nothing to lift, and the ramp costs four reads per sample (the sample, its middle and
        // quarters), not a halving down to the edge
        var g = new Ramp { X0 = 0, X1 = 600, Z0 = 0, Z1 = 300 };
        var step = new NpcStepGround();
        var at = new Vector3(0, 0, 3);
        var vel = new Vector3(100, 0, 50);
        step.Begin(at, vel);
        for (float t = 0; t < 5.9f; t += 1f / 60f) Assert.That(step.Lift(at + vel * t, g), Is.LessThan(0.01f));
        Assert.That(step.Probes, Is.LessThanOrEqualTo(4 * (600 / (int)NpcStepGround.Spacing) + 4));
    }

    [Test]
    public void BlocksOnTheSameLineKeepTheProfile()
    {
        // a server that sends a block per tick: each later block on the line reads only the new stretch
        var g = Stairs(8, 37.5f, 18.75f);
        var step = new NpcStepGround();
        var vel = new Vector3(150, 0, 75);
        var at = new Vector3(0, 0, 3);
        step.Begin(at, vel);
        for (float t = 0; t < 0.5f; t += 1f / 60f) step.Lift(at + vel * t, g);
        int read = step.Probes;
        var mid = at + vel * 0.25f;
        step.Begin(mid, vel);
        for (float t = 0; t < 0.25f; t += 1f / 60f) step.Lift(mid + vel * t, g);
        Assert.That(step.Probes, Is.EqualTo(read), "re-read a stretch already read");
        step.Begin(new Vector3(0, 40, 3), vel);
        step.Lift(new Vector3(10, 40, 8), g);
        Assert.That(step.Probes, Is.GreaterThan(read), "a block off the line keeps the old profile");
    }

    [Test]
    public void BlocksAtWholeUnitPointsOnASteepLineKeepTheProfile()
    {
        // a block's point comes in whole units: on a steep line the rounding of x and y alone moves the line's height under
        // the point by up to 0.7 times the slope, more than a unit here
        var g = new Ramp { X0 = 0, X1 = 1000, Z0 = 0, Z1 = 10000f / 3f };
        var step = new NpcStepGround();
        var vel = new Vector3(90, 120, 300);
        var at = new Vector3(0, 0, 3);
        step.Begin(at, vel);
        for (float t = 0; t < 1.5f; t += 1f / 60f) step.Lift(at + vel * t, g);
        int read = step.Probes;
        float worst = 0;
        for (int i = 1; i < 30; i++)
        {
            var p = at + vel * (i * 0.0213f);
            var block = new Vector3(MathF.Round(p.X), MathF.Round(p.Y), MathF.Round(p.Z));
            float along = block.X * 0.6f + block.Y * 0.8f;
            worst = MathF.Max(worst, MathF.Abs(block.Z - (at.Z + 2f * along)));
            step.Begin(block, vel);
            step.Lift(block, g);
        }
        Assert.That(worst, Is.GreaterThan(1f), "no block point off the line by more than a unit");
        Assert.That(step.Probes, Is.EqualTo(read), "a rounded block point on the line restarted the profile");
    }

    [Test]
    public void AChordThatRunsOnWithoutBlocksKeepsReading()
    {
        // a long run with no new block: the samples behind are dropped and the profile still covers the npc
        var g = Stairs(400, 37.5f, 18.75f);
        var step = new NpcStepGround();
        var at = new Vector3(0, 0, 3);
        var vel = new Vector3(150, 0, 0.5f);
        step.Begin(at, vel);
        float worst = 0;
        for (float t = 0; t < 90f; t += 1f / 60f)
        {
            var p = at + vel * t;
            float floor = 18.75f * MathF.Ceiling(p.X / 37.5f);
            float lift = step.Lift(p, g);
            if (MathF.Abs(floor - p.Z) < NpcStepGround.ReachUp - 5) worst = MathF.Max(worst, floor + NpcStepGround.Stand - (p.Z + lift));
        }
        Assert.That(worst, Is.LessThanOrEqualTo(0.01f));
    }

    [Test]
    public void ALongFrameDoesNotReadTheStretchItJumpsOver()
    {
        // a frame 2000 along the line after the last one (a stall): only the ground at the new point is read
        var g = Stairs(10, 30f, 15f);
        g.Tops.Add((1300f, 5000f, 150f));                          // the landing runs on
        var step = new NpcStepGround();
        var at = new Vector3(0, 0, 4);
        var vel = new Vector3(100, 0, 5);
        step.Begin(at, vel);
        step.Lift(at + vel * 0.1f, g);
        int read = step.Probes;
        var p = at + vel * 20f;                                   // x 2000, z 104, over the landing at 150
        Assert.That(step.Lift(p, g), Is.EqualTo(150f + NpcStepGround.Stand - p.Z).Within(1e-3f));
        Assert.That(step.Probes - read, Is.LessThanOrEqualTo(8), "read the stretch jumped over");
        // the next frames go on from there
        var q = p + vel / 60f;
        Assert.That(step.Lift(q, g), Is.EqualTo(150f + NpcStepGround.Stand - q.Z).Within(1e-3f));
    }

    [Test]
    public void FramesAllocateNothing()
    {
        var g = Stairs(400, 37.5f, 18.75f);
        g.Tops.Capacity = g.Tops.Count;
        var step = new NpcStepGround();
        var at = new Vector3(0, 0, 3);
        var vel = new Vector3(150, 0, 75);
        float sum = 0;
        step.Begin(at, vel);
        for (int i = 0; i < 600; i++) sum += step.Lift(at + vel * (i / 60f), g);
        step.Begin(at, vel * 1.01f);
        // 6000 frames in 5 parts of 1200, the least part asserted (Alloc.LeastOfParts): the JIT compiles the loop's own method
        // again on the test thread mid-run (on-stack replacement) and that can allocate there, once; a per-frame allocation is in every part
        long bytes = Alloc.LeastOfParts(5, k =>
        {
            for (int i = k * 1200; i < (k + 1) * 1200; i++)
            {
                if (i % 18 == 0) step.Begin(at + vel * (i / 60f), vel);
                sum += step.Lift(at + vel * (i / 60f), g);
            }
        });
        Assert.That(bytes, Is.Zero, $"{bytes} bytes (sum {sum})");
    }
}
