using System.Numerics;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Replay;
using NUnit.Framework;
using Motion = Ms2.Net.Replay.SkillMotion;

namespace Ms2.Net.Tests;

/// <summary>
/// The record's target distance (+0x74: the auto target's distance on an own cast, the SkillUse / SkillSync speed on another
/// actor's) in the cast's motion controller: CSkillRecord::FUN_141759b60 (skillrecord.cpp:281-283) takes it over the motion's
/// keyMove / movedistance as the step's rate, and CMotionController::vfunc_5 (motioncontroller.cpp:129-131) leaves the record's
/// m_kStart for the rotation's forward when it is set, as with a movedistance; CArcMotionController::vfunc_2 (:227-228) takes it
/// over movedistance as the arc end's distance. So a linear, move or arc motion with a target distance moves as one whose
/// movedistance is that distance.
/// </summary>
[DataFixture]
public class CastMoveTargetDistanceTests
{
    sealed class Owner : ISkillMotionOwner
    {
        public Vector3 Position { get; set; }
        public bool InAirFor(int ms) => false;
        public bool Jumping => false;
        public float CastKeyTime(string key) => key switch { "move0" => 0f, "move1" => 0.5f, _ => -1f };
        public bool LedgeAhead(Vector3 dir, float dist, float height, float up) => false;
    }

    const float Rot = 30f;
    static readonly Vector3 Start = new(1, 0, 0), Input = new(0, 1, 0);

    /// <summary>The whole move of a cast: the record set, the state entered, the move0 key, then 1 s in 0.1 s steps.</summary>
    static Vector3 Run(CastMove m)
    {
        var o = new Owner();
        var s = new Motion();
        s.Record(m, 1f, Rot);
        s.Enter(o, false);
        s.TextKey(o, "move0");
        var sum = Vector3.Zero;
        for (int i = 0; i < 10; i++)
        {
            s.Step(o, 0.1f, Input);
            sum += s.Displacement;
        }
        return sum;
    }

    static CastMove Move(int type, float keyMove, float distance, float angle, float target) =>
        new(type, keyMove, distance, angle, 0, false, false, Start, 0, target);

    [Test]
    public void TheTargetDistanceIsTheLinearMovesLengthAlongTheFacing()
    {
        var moved = Run(Move(0, 300f, 0f, 0f, 450f));
        Assert.That(moved.Length(), Is.EqualTo(450f).Within(0.01f), "the target distance, not keyMove");
        float r = Rot * MathF.PI / 180f;
        Assert.That(Vector3.Distance(moved, new Vector3(MathF.Sin(r), -MathF.Cos(r), 0) * 450f), Is.LessThan(0.01f),
            "along the record's rotation, not m_kStart");
        Assert.That(Vector3.Distance(Run(Move(0, 300f, 0f, 0f, 0f)), Start * 300f), Is.LessThan(0.01f), "without one: keyMove along m_kStart");
    }

    [Test]
    public void TheTargetDistanceIsTheArcsLengthAlongTheTiltedFacing()
    {
        var moved = Run(Move(1, 0f, 200f, 0f, 450f));
        float r = Rot * MathF.PI / 180f;
        Assert.That(Vector3.Distance(moved, new Vector3(MathF.Sin(r), -MathF.Cos(r), 0) * 450f), Is.LessThan(0.01f),
            "the arc ends the target distance along the rotation, not movedistance");
        Assert.That(Vector3.Distance(Run(Move(1, 0f, 200f, 0f, 0f)), new Vector3(MathF.Sin(r), -MathF.Cos(r), 0) * 200f), Is.LessThan(0.01f),
            "without one: movedistance");
    }

    /// <summary>
    /// Whole list: every skill motion of the data whose movetype the controllers move (0 linear, 1 arc, 3 move input), cast with
    /// a target distance: each goes as the same motion with that movedistance, and that far. Counted per movetype, with those
    /// of no keyMove and no movedistance (which move only with a target distance), and the motions the proof skills have.
    /// Neither data set has an arc motion (<see cref="TheTargetDistanceIsTheArcsLengthAlongTheTiltedFacing"/> covers it).
    /// </summary>
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    [GameData]
    public void EveryMovingMotionTakesTheTargetDistance(string env)
    {
        using var packs = new PackSet(DataSets.DirOf(env));
        var rows = new SkillTable(packs);
        const float D = 437.5f;
        int linear = 0, arc = 0, input = 0, proof = 0, linearStill = 0, arcStill = 0, inputStill = 0;
        var bad = new List<string>();
        foreach (int id in rows.Ids)
        foreach (var level in rows.Levels(id))
            for (int i = 0; i < level.Motions.Count; i++)
            {
                var mo = level.Motions[i];
                if (mo.MoveType is not (0 or 1 or 3)) continue;
                var got = Run(Move(mo.MoveType, mo.KeyMove, mo.MoveDistance, mo.MoveAngle, D));
                var want = Run(Move(mo.MoveType, mo.KeyMove, D, mo.MoveAngle, 0f));
                bool still = mo.KeyMove == 0f && mo.MoveDistance == 0f;
                switch (mo.MoveType)
                {
                    case 0: linear++; if (still) linearStill++; break;
                    case 1: arc++; if (still) arcStill++; break;
                    default: input++; if (still) inputStill++; break;
                }
                if (MathF.Abs(got.Length() - D) > 0.05f) bad.Add($"{id} level {level.Level} motion {i} movetype {mo.MoveType}: moved {got.Length():F2}, not {D}");
                if (id is 10100101 or 10200171 or 10700200) proof++;
                if (Vector3.Distance(got, want) > 0.05f)
                    bad.Add($"{id} level {level.Level} motion {i} movetype {mo.MoveType}: {got}, want {want}");
            }
        TestContext.Out.WriteLine($"{env}: moving motions linear {linear} ({linearStill} without keyMove or movedistance), arc {arc} ({arcStill}), "
            + $"move input {input} ({inputStill}); proof skills' {proof}; wrong {bad.Count}");
        Assert.That(linear + input, Is.GreaterThan(0));
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(20)));
    }
}
