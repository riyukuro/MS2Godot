using System.Numerics;
using System.Xml.Linq;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The auto target: PCBase::vfunc_101 @0x141672de0 (pcbase.cpp:2609-2690) with its picks FUN_141679800 @0x141679800 and
/// FUN_141679ad0 @0x141679ad0 (:3747, :3808) and NormalizeDegrees (commonutil.cpp:1518), over hand-made skill rows.
/// Client space: z up, rotation z faces (sin z, -cos z).
/// </summary>
public class AutoTargetTests
{
    static CastRecord Record(string stateAttr, string autoTargeting, string range, float rotZ, string attack = "")
    {
        var doc = XDocument.Parse("<ms2><skill id=\"100\"><basic mainType=\"1\"><stateAttr " + stateAttr + "/><autoTargeting "
            + autoTargeting + "/></basic><level value=\"1\"><motion sequenceName=\"A\"><attack point=\"Hit_01\" " + attack + ">"
            + range + "</attack></motion></level></skill></ms2>");
        var t = new SkillDataTable(() => new[] { doc }, (e, n, _) => e.Elements(n).ToList());
        var d = t.GetSkillData(100);
        return new CastRecord { Skill = d, Level = d.GetLevelData(1), Rotation = new Vector3(0, 0, rotZ) };
    }

    const string Cylinder = "<range rangeType=\"cylinder\" distance=\"200\" height=\"100\" applyTarget=\"1\"/>";

    static HitCandidate Mob(int id, float x, float y, float z = 0) => new()
    {
        Id = id, Position = new Vector3(x, y, z), Body = SkillHit.PlayerBody(new Vector3(x, y, z), 0),
        Kind = HitKind.Npc, Team = 0, Hp = 100,
    };

    static readonly HitCandidate Owner = new()
    {
        Id = 42, Position = Vector3.Zero, Body = SkillHit.PlayerBody(Vector3.Zero, 0), IsOwner = true, Kind = HitKind.Pc, Team = 1, Hp = 1,
    };

    readonly List<HitCandidate> queried = new();
    readonly List<int> hits = new();

    (bool, float, float) Run(CastRecord r, float ownerRotZ, params HitCandidate[] mobs)
    {
        var all = mobs.Append(Owner).ToArray();
        bool picked = SkillCast.AutoTarget(r, Vector3.Zero, ownerRotZ, all, queried, hits, false, out float yaw);
        return (picked, yaw, r.Rotation.Z);
    }

    // A ahead and far (dot .995, 301.5 away, yaw 95.7), B off to the side and near (dot .83, 180 away, yaw 56.3); the owner faces 90
    static readonly HitCandidate A = Mob(1, 300, 30), B = Mob(2, 150, -100);

    [TestCase(0u, 95f)]
    [TestCase(3u, 56f)]
    [TestCase(1u, 56f)]
    [TestCase(2u, 95f)]
    public void TheTypePicksByFacingOrDistance(uint type, float yaw)
    {
        var r = Record($"autoTargeting=\"1\" autoTargetingType=\"{type}\"",
            "autoTargetingMaxDegree=\"180\" autoTargetingMaxDistance=\"400\"", Cylinder, 90);
        Assert.That(Run(r, 90, A, B), Is.EqualTo((true, yaw, yaw)));
    }

    [Test]
    public void WithoutAutoTargetingOrAnUnknownTypeNothingTurns()
    {
        var off = Record("autoTargeting=\"0\"", "autoTargetingMaxDegree=\"180\" autoTargetingMaxDistance=\"400\"", Cylinder, 90);
        Assert.That(Run(off, 90, A, B), Is.EqualTo((false, 0f, 90f)));
        var odd = Record("autoTargeting=\"1\" autoTargetingType=\"4\"", "autoTargetingMaxDegree=\"180\" autoTargetingMaxDistance=\"400\"", Cylinder, 90);
        Assert.That(Run(odd, 90, A, B), Is.EqualTo((false, 0f, 90f)));
    }

    [Test]
    public void TheConeIsHalfTheMaxDegreeEachSideOfTheRecordsRotation()
    {
        var r = Record("autoTargeting=\"1\" autoTargetingType=\"3\"", "autoTargetingMaxDegree=\"60\" autoTargetingMaxDistance=\"400\"", Cylinder, 90);
        Assert.That(Run(r, 90, A, B), Is.EqualTo((true, 95f, 95f)), "B (33.7 degrees off) is outside 30");
        var behind = Record("autoTargeting=\"1\" autoTargetingType=\"3\"", "autoTargetingMaxDegree=\"60\" autoTargetingMaxDistance=\"400\"", Cylinder, 270);
        Assert.That(Run(behind, 90, A, B), Is.EqualTo((false, 0f, 270f)), "the cone turns with the record, not the owner");
    }

    [Test]
    public void WithoutAMaxDistanceTheAttackRangeIsTheRadius()
    {
        var r = Record("autoTargeting=\"1\" autoTargetingType=\"0\"", "autoTargetingMaxDegree=\"180\"", Cylinder, 90);
        Assert.That(Run(r, 90, A, B), Is.EqualTo((true, 56f, 56f)), "distance 200: A is out");
        var hole = Record("autoTargeting=\"1\" autoTargetingType=\"0\"", "autoTargetingMaxDegree=\"180\"",
            "<range rangeType=\"hole_cylinder\" distance=\"100\" endWidth=\"400\" applyTarget=\"1\"/>", 90);
        Assert.That(Run(hole, 90, A, B), Is.EqualTo((true, 95f, 95f)), "a hole cylinder's radius is its endWidth");
    }

    [Test]
    public void AMaxHeightLowersTheCylinderByHalfOfIt()
    {
        var high = Mob(3, 0, 150, 120);   // body 120 .. 270, straight behind a rotation of 180
        var r = Record("autoTargeting=\"1\" autoTargetingType=\"0\"", "autoTargetingMaxDegree=\"180\" autoTargetingMaxDistance=\"400\"", Cylinder, 180);
        Assert.That(Run(r, 180, high), Is.EqualTo((true, 180f, 180f)), "150 high from the feet");
        var low = Record("autoTargeting=\"1\" autoTargetingType=\"0\"",
            "autoTargetingMaxDegree=\"180\" autoTargetingMaxDistance=\"400\" autoTargetingMaxHeight=\"100\"", Cylinder, 180);
        Assert.That(Run(low, 180, high), Is.EqualTo((false, 0f, 180f)), "-50 .. 50");
    }

    [Test]
    public void TheRangeOffsetMovesTheCylinderWithTheOwnersFacing()
    {
        const string Offset = "<range rangeType=\"cylinder\" distance=\"100\" rangeOffset=\"0,300,0\" applyTarget=\"1\"/>";
        var far = Mob(4, 300, 0);
        var r = Record("autoTargeting=\"1\"", "autoTargetingMaxDegree=\"180\"", Offset, 90);
        Assert.That(Run(r, 90, far), Is.EqualTo((true, 90f, 90f)), "300 ahead of the owner facing 90");
        var away = Record("autoTargeting=\"1\"", "autoTargetingMaxDegree=\"180\"", Offset, 90);
        Assert.That(Run(away, 0, far).Item1, Is.False, "the owner facing 0 puts the centre at (0, -300)");
        var method1 = Record("autoTargeting=\"1\"", "autoTargetingMaxDegree=\"180\"", Offset, 90, "attackMethodType=\"1\"");
        Assert.That(Run(method1, 90, far).Item1, Is.False, "attackMethodType 1 takes no offset");
    }

    [Test]
    public void ADeadPcIsPickedOnlyWithoutALivingTarget()
    {
        var dead = new HitCandidate
        {
            Id = 5, Position = new Vector3(300, 0, 0), Body = SkillHit.PlayerBody(new Vector3(300, 0, 0), 0),
            Kind = HitKind.Pc, Team = 0, Hp = 50, Dead = true,
        };
        var r = Record("autoTargeting=\"1\" autoTargetingType=\"0\"", "autoTargetingMaxDegree=\"180\" autoTargetingMaxDistance=\"400\"", Cylinder, 90);
        Assert.That(Run(r, 90, dead, B), Is.EqualTo((true, 56f, 56f)), "the dead PC is straight ahead, B still wins");
        r.Rotation = new Vector3(0, 0, 90);
        Assert.That(Run(r, 90, dead), Is.EqualTo((true, 90f, 90f)));
    }

    /// <summary>
    /// The dead bucket holds every PCBase::IsDead object (FUN_141679800 / FUN_141679ad0, pcbase.cpp:3762-3802, :3822-3862: the
    /// DynamicCast to PCBase matches PCs, npcs and pets): an npc corpse the range may hit (hp 0, corpse hitAble) is picked only
    /// when no living hit is left, for the facing and the distance picks alike.
    /// </summary>
    [Test]
    public void ACorpseIsPickedOnlyWithoutALivingTarget()
    {
        var corpse = Mob(9, 200, 0);    // straight ahead of a rotation of 90 (dot 1) and nearer than A
        corpse.Hp = 0; corpse.CorpseHit = true; corpse.Dead = true;
        var ahead = Record("autoTargeting=\"1\" autoTargetingType=\"0\"", "autoTargetingMaxDegree=\"180\" autoTargetingMaxDistance=\"400\"", Cylinder, 90);
        Assert.That(Run(ahead, 90, corpse, B), Is.EqualTo((true, 56f, 56f)), "type 0: B, 33.7 degrees off, beats the corpse ahead");
        ahead.Rotation = new Vector3(0, 0, 90);
        Assert.That(Run(ahead, 90, corpse), Is.EqualTo((true, 90f, 90f)), "the corpse alone");
        var near = Record("autoTargeting=\"1\" autoTargetingType=\"1\"", "autoTargetingMaxDegree=\"180\" autoTargetingMaxDistance=\"400\"", Cylinder, 90);
        Assert.That(Run(near, 90, corpse, A), Is.EqualTo((true, 95f, 95f)), "type 1: the far living A beats the nearer corpse");
        var downed = new HitCandidate
        {
            Id = 10, Position = new Vector3(200, 0, 0), Body = SkillHit.PlayerBody(new Vector3(200, 0, 0), 0),
            Kind = HitKind.Pc, Team = 0, Hp = 50, Dead = true, PvPPoint = true,
        };
        near.Rotation = new Vector3(0, 0, 90);
        Assert.That(Run(near, 90, downed, A), Is.EqualTo((true, 95f, 95f)), "a downed PC (dead, hp left) is in the same bucket");
    }

    /// <summary>
    /// A row with no stateAttr autoTargeting / autoTargetingType and no &lt;autoTargeting&gt; keeps the ctors' values
    /// (SkillData::SkillData @0x1407e83a0, skilloverlapcompare.cpp:673: autoTargeting 1, type 0; Unk_SkillBlock160 @0x140803070,
    /// skillleveldata.cpp:532-538: max degree 210, distance and height 0): on, the most ahead, 105 degrees each side of the
    /// record's rotation, the attack range's distance as the radius, 150 high. autoTargeting="0" turns it off.
    /// </summary>
    [Test]
    public void ARowWithoutAutoTargetingAttributesTakesTheClientsDefaults()
    {
        const string Box = "<range rangeType=\"box\" distance=\"200\" width=\"100\" height=\"100\" applyTarget=\"1\"/>";
        CastRecord Bare(float rotZ, string stateAttr = "")
        {
            var doc = XDocument.Parse("<ms2><skill id=\"100\"><basic mainType=\"1\"><stateAttr " + stateAttr + "/></basic><level value=\"1\">"
                + "<motion sequenceName=\"A\"><attack point=\"Hit_01\">" + Box + "</attack></motion></level></skill></ms2>");
            var t = new SkillDataTable(() => new[] { doc }, (e, n, _) => e.Elements(n).ToList());
            var d = t.GetSkillData(100);
            return new CastRecord { Skill = d, Level = d.GetLevelData(1), Rotation = new Vector3(0, 0, rotZ) };
        }
        var r = Bare(90);
        var at = r.Level.AutoTarget;
        Assert.That((r.Skill.AutoTargeting, r.Skill.AutoTargetingType, at.MaxDegree, at.MaxDistance, at.MaxHeight, at.UseMove),
            Is.EqualTo((1, 0u, 210f, 0f, 0f, 0)));
        // a block without autoTargetingMaxDegree keeps the ctor's 210 too (XmlGetAttr)
        var block = Record("autoTargeting=\"1\"", "autoTargetingMaxDistance=\"400\"", Cylinder, 90).Level.AutoTarget;
        Assert.That((block.MaxDegree, block.MaxDistance), Is.EqualTo((210f, 400f)));
        // two mobs: straight ahead at 150 and 45 degrees off at 100; type 0 takes the more ahead one
        float q = MathF.Sqrt(0.5f) * 100f;
        var straight = Mob(11, 150, 0);
        var off45 = Mob(12, q, -q);
        Assert.That(Run(r, 90, straight, off45), Is.EqualTo((true, 90f, 90f)), "type 0: the more ahead one");
        // the cone: 105 degrees each side of the record's rotation 90
        foreach (var (deg, inCone) in new[] { (100f, true), (110f, false) })
        {
            float a = (90f + deg) * MathF.PI / 180f;
            var m = Mob(13, 150 * MathF.Sin(a), -150 * MathF.Cos(a));
            r.Rotation = new Vector3(0, 0, 90);
            Assert.That(Run(r, 90, m).Item1, Is.EqualTo(inCone), $"{deg} degrees off");
        }
        // the radius is the box's distance 200 (a body 70 to each side): one at 180 is in, at 300 out
        r.Rotation = new Vector3(0, 0, 90);
        Assert.That(Run(r, 90, Mob(14, 180, 0)).Item1, Is.True, "inside distance 200");
        Assert.That(Run(r, 90, Mob(15, 300, 0)).Item1, Is.False, "outside distance 200");
        // 150 high from the owner's feet
        Assert.That(Run(r, 90, Mob(16, 150, 0, 140)).Item1, Is.True, "a body from 140");
        Assert.That(Run(r, 90, Mob(17, 150, 0, 160)).Item1, Is.False, "a body from 160");
        var off = Bare(90, "autoTargeting=\"0\"");
        Assert.That(off.Skill.AutoTargeting, Is.EqualTo(0));
        Assert.That(Run(off, 90, straight), Is.EqualTo((false, 0f, 90f)), "autoTargeting=\"0\" is off");
    }

    [Test]
    public void TheYawIsCutToAWholeDegreeInZeroTo360()
    {
        // a target at yaw -45.7: atan2 gives -45.7, NormalizeDegrees casts to -45 and adds 360
        float a = -45.7f * MathF.PI / 180f;
        var m = Mob(6, 200 * MathF.Sin(a), -200 * MathF.Cos(a));
        var r = Record("autoTargeting=\"1\"", "autoTargetingMaxDegree=\"180\" autoTargetingMaxDistance=\"400\"", Cylinder, 315);
        Assert.That(Run(r, 315, m), Is.EqualTo((true, 315f, 315f)));
        Assert.That(r.TargetDistance, Is.EqualTo(0f), "no autoTargetUseMove");
    }

    [Test]
    public void UseMoveKeepsTheDistanceLess100Above100()
    {
        var r = Record("autoTargeting=\"1\"", "autoTargetingMaxDegree=\"180\" autoTargetingMaxDistance=\"400\" autoTargetUseMove=\"1\"", Cylinder, 90);
        Run(r, 90, Mob(7, 250, 0));
        Assert.That(r.TargetDistance, Is.EqualTo(150f).Within(1e-3f));
        Run(r, 90, Mob(8, 80, 0));
        Assert.That(r.TargetDistance, Is.EqualTo(80f).Within(1e-3f));
    }

    [Test]
    public void ARunAllocatesNothing()
    {
        var r = Record("autoTargeting=\"1\" autoTargetingType=\"1\"", "autoTargetingMaxDegree=\"180\" autoTargetingMaxDistance=\"400\"", Cylinder, 90);
        var all = new[] { A, B, Owner };
        SkillCast.AutoTarget(r, Vector3.Zero, 90, all, queried, hits, false, out _);
        long bytes = Alloc.Least(() =>
        {
            for (int i = 0; i < 100; i++)
            {
                r.Rotation = new Vector3(0, 0, 90);
                SkillCast.AutoTarget(r, Vector3.Zero, 90, all, queried, hits, false, out _);
            }
        });
        Assert.That(bytes, Is.EqualTo(0));
    }
}
