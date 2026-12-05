using System.Numerics;
using System.Xml.Linq;
using Ms2.Formats.World;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// An own cast's attacks: StateSkill::FireAttacksAtPoint @0x1417f0f10, FUN_1417ecce0 @0x1417ecce0 (the damage send),
/// GameObject::GenerateSerialId @0x14123cec0, and the npc body box data (CNpcData::LoadXml, npcdata.cpp:1604).
/// Client space: z up, a caster at rotation z 0 faces -y.
/// </summary>
public class SkillAttackFireTests
{
    static CastRecord Record(string attacks, float rotZ = 0, string motion = "")
    {
        var doc = XDocument.Parse("<ms2><skill id=\"100\"><basic mainType=\"1\"/><level value=\"1\"><motion sequenceName=\"A\""
            + motion + ">" + attacks + "</motion></level></skill></ms2>");
        var t = new SkillDataTable(() => new[] { doc }, (e, n, _) => e.Elements(n).ToList());
        var d = t.GetSkillData(100);
        return new CastRecord
        {
            Skill = d, Level = d.GetLevelData(1), CastId = 0x1122334455L, Motion = 0,
            Position = new Vector3(10, 20, 30), Rotation = new Vector3(0, 0, rotZ),
        };
    }

    const string Box = "<range rangeType=\"box\" distance=\"200\" height=\"100\" width=\"100\" applyTarget=\"1\"/>";

    /// <summary>A hostile npc (team 0, hp 100) with a player-sized body.</summary>
    static HitCandidate Mob(int id, float x, float y) => new()
    {
        Id = id, Position = new Vector3(x, y, 0), Body = SkillHit.PlayerBody(new Vector3(x, y, 0), 0),
        Kind = HitKind.Npc, Team = 0, Hp = 100,
    };

    /// <summary>The caster: a pc of team 1 at the origin.</summary>
    static readonly HitCandidate Owner = new()
    {
        Id = 42, Position = Vector3.Zero, Body = SkillHit.PlayerBody(Vector3.Zero, 0), IsOwner = true, Kind = HitKind.Pc, Team = 1, Hp = 1,
    };

    [Test]
    public void APointFiresTheAttacksInARowThatShareIt()
    {
        var r = Record("<attack point=\"Hit_01\"/><attack point=\"Hit_01\"/><attack point=\"Hit_02\"/><attack/>");
        Assert.That(SkillAttackFire.AttacksAtPoint(r, 0), Is.EqualTo(2));
        Assert.That(SkillAttackFire.AttacksAtPoint(r, 2), Is.EqualTo(1));
        Assert.That(SkillAttackFire.AttacksAtPoint(r, 3), Is.EqualTo(0), "an attack without a point never fires");
        Assert.That(SkillAttackFire.AttacksAtPoint(r, 4), Is.EqualTo(0), "past the motion's attacks");
    }

    [Test]
    public void TheSendCarriesTheRecordAndTheTargetsInTheArea()
    {
        var r = Record("<attack point=\"Hit_01\" targetCount=\"5\">" + Box + "</attack>", rotZ: 90);
        r.SendCount = 3;
        var ids = new SerialIds();
        var req = SkillAttackFire.Fire(r, 0, Vector3.Zero, 90, new[] { Owner, Mob(7, 150, 0), Mob(8, 0, -150), Mob(9, 100, 0) },
            () => 0, () => ids.Next(42), new List<HitCandidate>(), new List<int>());
        Assert.That((req.CastId, req.Attack, req.Position, req.SendCount), Is.EqualTo((0x1122334455L, (byte)0, new Vector3(10, 20, 30), 3)));
        Assert.That(Vector3.Distance(req.Direction, new Vector3(1, 0, 0)), Is.LessThan(1e-5f), "rotation z 90 faces +x");
        Assert.That(req.Targets.Select(t => (t.TargetId, t.Hit)), Is.EqualTo(new[] { (9, (byte)0), (7, (byte)1) }),
            "8 is beside the caster, the rest nearest first");
        Assert.That(req.Targets.Select(t => t.Serial), Is.EqualTo(new[] { (42L << 32) | 1, (42L << 32) | 2 }));
        var bytes = new ByteWriter();
        req.Write(bytes);
        Assert.That(bytes.Length, Is.EqualTo(2 + 8 + 1 + 24 + 1 + 4 + 2 * (8 + 4 + 1 + 1)));
    }

    [Test]
    public void ANonTargetArrowSendsOneTargetlessRecordWithoutAnAreaPick()
    {
        var r = Record("<attack point=\"Hit_01\" targetCount=\"5\">" + Box + "<arrow nonTarget=\"1\"/></attack>");
        long n = 0;
        var req = SkillAttackFire.Fire(r, 0, Vector3.Zero, 0, new[] { Owner, Mob(8, 0, -150) }, () => 0, () => ++n,
            new List<HitCandidate>(), new List<int>());
        Assert.That(req.Targets.Select(t => (t.Serial, t.TargetId)), Is.EqualTo(new[] { (1L, 0) }));
        Assert.That(SkillAttackFire.Fire(r, 1, Vector3.Zero, 0, default, () => 0, () => 0, new List<HitCandidate>(), new List<int>()), Is.Null);
    }

    /// <summary>
    /// The area pick goes through FilterTarget @0x1409ff8d0 (basecollision.cpp:784) with the range's applyTarget (1, hostile):
    /// another player (same team), a friendly npc (team 2), a dead npc without a hitAble corpse and a hostile npc whose class
    /// applyTargetIgnoreNpcRanks lists get no tag; the hostile npc and a dead npc with a hitAble corpse do.
    /// </summary>
    [Test]
    public void ATownAttackTagsOnlyTheHostileTargetsTheFilterPasses()
    {
        var r = Record("<attack point=\"Hit_01\" targetCount=\"8\"><range rangeType=\"box\" distance=\"400\" height=\"100\""
            + " width=\"400\" applyTarget=\"1\" applyTargetIgnoreNpcRanks=\"3,4\"/></attack>");
        Assert.That(r.Skill.GetLevelData(1).Motions[0].Attacks[0].Range.IgnoreNpcRanks, Is.EqualTo((1 << 3) | (1 << 4)));
        var player = Mob(1, 0, -100); player.Kind = HitKind.Pc; player.Team = 1;
        var friendly = Mob(2, 50, -100); friendly.Team = 2;
        var dead = Mob(3, -50, -100); dead.Hp = 0;
        var corpse = Mob(4, -100, -100); corpse.Hp = 0; corpse.CorpseHit = true;
        var boss = Mob(5, 100, -100); boss.NpcClass = 3;
        var mob = Mob(6, 0, -200);
        long n = 0;
        var req = SkillAttackFire.Fire(r, 0, Vector3.Zero, 0, new[] { Owner, player, friendly, dead, corpse, boss, mob },
            () => 0, () => ++n, new List<HitCandidate>(), new List<int>());
        Assert.That(req.Targets.Select(t => t.TargetId).OrderBy(x => x), Is.EqualTo(new[] { 4, 6 }));
    }

    /// <summary>
    /// The area's z offset (PickAttackTargets m_fZOffset, stateskill.cpp:2580) is the record's CSkillRecord::FUN_141759ad0
    /// (skillrecord.cpp:258-272): the motion's keyMove lengthens a box by that much ahead of the caster, unless the motion has
    /// a movedistance, the record an auto target distance (+0x74) or its aim (m_ptDir) is ZERO.
    /// </summary>
    [Test]
    public void AKeyMoveMotionReachesAheadOfItsBox()
    {
        var far = Mob(8, 0, -280);
        CastRecord Cast(string motion, float targetDistance, Vector3 dir)
        {
            var r = Record("<attack point=\"Hit_01\" targetCount=\"5\">" + Box + "</attack>", motion: motion);
            r.TargetDistance = targetDistance;
            r.Direction = dir;
            return r;
        }
        int Hits(CastRecord r) => SkillAttackFire.Fire(r, 0, Vector3.Zero, 0, new[] { Owner, far }, () => 0, () => 1,
            new List<HitCandidate>(), new List<int>()).Targets.Count;
        var ahead = new Vector3(0, -1, 0);
        var plain = Cast("", 0, ahead);
        Assert.That((plain.AreaZOffset(), Hits(plain)), Is.EqualTo((0f, 0)), "the box alone stops short of it");
        var keyMove = Cast(" keyMove=\"150\"", 0, ahead);
        Assert.That((keyMove.AreaZOffset(), Hits(keyMove)), Is.EqualTo((150f, 1)), "keyMove reaches it");
        Assert.That(Hits(Cast(" keyMove=\"150\" movedistance=\"300\"", 0, ahead)), Is.EqualTo(0), "a movedistance motion has none");
        Assert.That(Hits(Cast(" keyMove=\"150\"", 120, ahead)), Is.EqualTo(0), "an auto targeted record has none");
        Assert.That(Hits(Cast(" keyMove=\"150\"", 0, Vector3.Zero)), Is.EqualTo(0), "a ZERO aim has none");
    }

    /// <summary>
    /// An attack without a range has no collision (CSkillCollisionManager::GetCached, skillcollisionmanager.cpp:121): FUN_1417e95a0
    /// is 0, PickAttackTargets returns before any record, and the send goes with no target. The record keeps the fired attack
    /// as its m_nAttackIndex (FireCurrentAttack, stateskill.cpp:2264).
    /// </summary>
    [Test]
    public void AnAttackWithoutACollisionSendsNoTarget()
    {
        var r = Record("<attack point=\"Hit_01\" targetCount=\"5\"/><attack point=\"Hit_01\" targetCount=\"5\">" + Box + "</attack>");
        var req = SkillAttackFire.Fire(r, 0, Vector3.Zero, 0, new[] { Owner, Mob(8, 0, -100) }, () => 0, () => 1,
            new List<HitCandidate>(), new List<int>());
        Assert.That((req.Targets.Count, r.AttackIndex), Is.EqualTo((0, 0)));
        req = SkillAttackFire.Fire(r, 1, Vector3.Zero, 0, new[] { Owner, Mob(8, 0, -100) }, () => 0, () => 1,
            new List<HitCandidate>(), new List<int>());
        Assert.That((req.Targets.Count, r.AttackIndex), Is.EqualTo((1, 1)));
    }

    /// <summary>FilterTarget's pet, hidden and PvP cases (basecollision.cpp:784), and flag 2's friendly pick.</summary>
    [Test]
    public void TheFilterRejectsPetsHiddenAndPvPMismatchedTargets()
    {
        var me = Owner;
        var pet = Mob(1, 0, 0); pet.Kind = HitKind.Pet;
        Assert.That((SkillHit.FilterTarget(me, pet, 1, 0), SkillHit.FilterTarget(me, pet, 9, 0)), Is.EqualTo((false, true)));
        pet.PetOwned = true;
        Assert.That(SkillHit.FilterTarget(me, pet, 9, 0), Is.False, "an owned pet");
        var hidden = Mob(2, 0, 0); hidden.Hidden = true;
        Assert.That((SkillHit.FilterTarget(me, hidden, 1, 0), SkillHit.FilterTarget(me, hidden, 5, 0)), Is.EqualTo((false, true)));
        var pvp = Mob(3, 0, 0); pvp.Kind = HitKind.Pc; pvp.Team = 0; pvp.PvPPoint = true;
        Assert.That(SkillHit.FilterTarget(me, pvp, 1, 0), Is.False, "a pc with the other PvP point");
        pvp.PvPPoint = false;
        Assert.That(SkillHit.FilterTarget(me, pvp, 1, 0), Is.True);
        var ally = Mob(4, 0, 0); ally.Kind = HitKind.Pc; ally.Team = 1;
        Assert.That((SkillHit.FilterTarget(me, ally, 1, 0), SkillHit.FilterTarget(me, ally, 2, 0)), Is.EqualTo((false, true)));
        ally.Hp = 0;
        Assert.That(SkillHit.FilterTarget(me, ally, 2, 0), Is.False, "a dead ally");
    }

    /// <summary>PC::vfunc_122 @0x14165f5d0 (pc.cpp:3112) in a pk field: another PC of the same team is hostile unless it shares
    /// the caster's nonzero party id or either has pvp on/off; the caster itself never is; npcs keep the team test.</summary>
    [Test]
    public void APkFieldMakesOtherPcsHostileOutsideTheParty()
    {
        var me = Owner;
        var pc = Mob(5, 0, 0); pc.Kind = HitKind.Pc; pc.Team = me.Team;
        Assert.That((SkillHit.FilterTarget(me, pc, 1, 0), SkillHit.FilterTarget(me, pc, 1, 0, pkMode: true)), Is.EqualTo((false, true)));
        Assert.That(SkillHit.FilterTarget(me, pc, 2, 0, pkMode: true), Is.False, "hostile, so not friendly");
        Assert.That(SkillHit.FilterTarget(me, me, 1, 0, pkMode: true), Is.False, "the caster itself");
        me.PartyId = 9; pc.PartyId = 9;
        Assert.That(SkillHit.FilterTarget(me, pc, 1, 0, pkMode: true), Is.False, "the same party");
        me.PartyId = 0; pc.PartyId = 0;
        Assert.That(SkillHit.FilterTarget(me, pc, 1, 0, pkMode: true), Is.True, "no party is no shared party");
        pc.PvpOnOff = true;
        Assert.That(SkillHit.FilterTarget(me, pc, 1, 0, pkMode: true), Is.False, "the target's pvp on/off");
        pc.PvpOnOff = false; me.PvpOnOff = true;
        Assert.That(SkillHit.FilterTarget(me, pc, 1, 0, pkMode: true), Is.False, "the caster's pvp on/off");
        me.PvpOnOff = false;
        var npc = Mob(6, 0, 0); npc.Team = me.Team;
        Assert.That(SkillHit.FilterTarget(me, npc, 1, 0, pkMode: true), Is.False, "an npc of the caster's team");
        var objects = new[] { me, pc };
        var into = new List<HitCandidate>();
        SkillHit.Query(objects, 1, 0, into, pkMode: true);
        Assert.That(into.Select(o => o.Id), Is.EqualTo(new[] { pc.Id }));
    }

    [Test]
    public void APkFieldKeepsPartyMembersAndPvpOnOffOutOfTheTargets()
    {
        // PC::vfunc_122 (pc.cpp:3112): the same nonzero party id is not hostile, nor is a PC when either side has pvp on/off
        var me = Owner; me.PartyId = 7;
        var member = Mob(5, 0, 0); member.Kind = HitKind.Pc; member.Team = me.Team; member.PartyId = 7;
        var other = Mob(6, 0, 0); other.Kind = HitKind.Pc; other.Team = me.Team;
        var into = new List<HitCandidate>();
        SkillHit.Query(new[] { me, member, other }, 1, 0, into, pkMode: true);
        Assert.That(into.Select(o => o.Id), Is.EqualTo(new[] { other.Id }));
        other.PvpOnOff = true;
        Assert.That(SkillHit.FilterTarget(me, other, 1, 0, pkMode: true), Is.False, "the target's pvp on/off");
        other.PvpOnOff = false; me.PvpOnOff = true;
        Assert.That(SkillHit.FilterTarget(me, other, 1, 0, pkMode: true), Is.False, "the caster's pvp on/off");
        Assert.That(SkillHit.FilterTarget(me, Mob(8, 0, 0), 1, 0, pkMode: true), Is.True, "an npc of another team stays hostile");
    }

    [Test]
    public void TheCastersForceApplyTargetJoinsTheFlagsAndHiddenTargetsNeedFlag4()
    {
        // FilterTarget (basecollision.cpp:792-797): the caster's GetForceApplyTarget bits are OR'd into the flags, then a
        // target whose list IsHidden is skipped unless flag 4 is set
        var me = Owner;
        var hidden = Mob(5, 0, 0); hidden.Hidden = true;
        Assert.That(SkillHit.FilterTarget(me, hidden, 1, 0), Is.False);
        me.ForceApplyTarget = 4;
        Assert.That(SkillHit.FilterTarget(me, hidden, 1, 0), Is.True, "flag 4 from the caster's buffs");
        var friend = Mob(6, 0, 0); friend.Team = me.Team;
        Assert.That(SkillHit.FilterTarget(me, friend, 1, 0), Is.False);
        me.ForceApplyTarget = 2;
        Assert.That(SkillHit.FilterTarget(me, friend, 1, 0), Is.True, "flag 2 (friendly) from the caster's buffs");
        Assert.That(SkillHit.FilterTarget(friend, me, 1, 0), Is.False, "the target's bits are not read");
    }

    [Test]
    public void SerialIdsShareOneCounterAcrossObjects()
    {
        var ids = new SerialIds();
        Assert.That(new[] { ids.Next(5), ids.Next(6), ids.Next(-1) },
            Is.EqualTo(new[] { (5L << 32) | 1, (6L << 32) | 2, unchecked((long)0xFFFFFFFF00000003UL) }));
    }

    [Test]
    public void TheNpcRowReadsItsCollisionBox()
    {
        var row = NpcTable.ParseRow(XElement.Parse("<npc id=\"21000001\"><environment>"
            + "<collision shape=\"box\" width=\"120\" depth=\"80\" height=\"200\"/></environment></npc>"), Array.Empty<EffectDummy>());
        Assert.That((row.CollisionShape, row.CollisionWidth, row.CollisionDepth, row.CollisionHeight), Is.EqualTo(("box", 120f, 80f, 200f)));
        var none = NpcTable.ParseRow(XElement.Parse("<npc id=\"2\"><environment/></npc>"), Array.Empty<EffectDummy>());
        Assert.That((none.CollisionShape, none.CollisionWidth, none.CorpseHitAble), Is.EqualTo(("", 0f, false)));
        var corpse = NpcTable.ParseRow(XElement.Parse("<npc id=\"3\"><environment><corpse hitAble=\"1\"/></environment></npc>"),
            Array.Empty<EffectDummy>());
        Assert.That(corpse.CorpseHitAble, Is.True);
        var off = NpcTable.ParseRow(XElement.Parse("<npc id=\"4\"><environment><collision shape=\"box\" widthOffset=\"10\""
            + " depthOffset=\"-20\" heightOffset=\"30\"/></environment></npc>"), Array.Empty<EffectDummy>());
        Assert.That((off.CollisionWidthOffset, off.CollisionDepthOffset, off.CollisionHeightOffset), Is.EqualTo((10, -20, 30)));
        Assert.That((row.CollisionWidthOffset, row.CollisionDepthOffset, row.CollisionHeightOffset), Is.EqualTo((0, 0, 0)));
    }

    [Test]
    public void TheNpcRowReadsItsNodeCollisionsAndTheCollisionPositionTag()
    {
        // CNpcData::LoadXml (npcdata.cpp:1615); tag 0x1d (npcdata.cpp:1387)
        var row = NpcTable.ParseRow(XElement.Parse("<npc id=\"23401071\">"
            + "<environment propertyTags=\"big_hp_bar,Collision_Position\"><nodeCollisions><collision targetNode=\"Bip01 Neck\" volume=\"250,250,300\" offset=\"0,-75,-150\"/>"
            + "<collision targetNode=\"Arm01_03\" volume=\"80, 60.5,40\"/></nodeCollisions></environment></npc>"),
            Array.Empty<EffectDummy>());
        Assert.That(row.NodeCollisions, Is.EqualTo(new[]
        {
            new NpcNodeCollision("Bip01 Neck", new System.Numerics.Vector3(250, 250, 300), new System.Numerics.Vector3(0, -75, -150)),
            new NpcNodeCollision("Arm01_03", new System.Numerics.Vector3(80, 60.5f, 40), System.Numerics.Vector3.Zero),
        }), "rows in order; an absent offset is zero");
        var none = NpcTable.ParseRow(XElement.Parse("<npc id=\"2\"><environment/></npc>"), Array.Empty<EffectDummy>());
        Assert.That((row.CollisionPosition, none.CollisionPosition, none.NodeCollisions.Length), Is.EqualTo((true, false, 0)));
    }

    [Test]
    public void TheNpcRowReadsItsDefenceMaterialZeroWhenAbsent()
    {
        // CNpcData::LoadXml (npcdata.cpp:1455) on the environment; the ctor's 0 (:649)
        var row = NpcTable.ParseRow(XElement.Parse("<npc id=\"4\"><environment defenceMaterial=\"3\"/></npc>"), Array.Empty<EffectDummy>());
        var none = NpcTable.ParseRow(XElement.Parse("<npc id=\"5\"><environment/></npc>"), Array.Empty<EffectDummy>());
        Assert.That((row.DefenceMaterial, none.DefenceMaterial), Is.EqualTo((3, 0)));
    }

    static CastRecord Level(string motions)
    {
        var doc = XDocument.Parse("<ms2><skill id=\"100\"><basic mainType=\"1\"/><level value=\"1\">" + motions + "</level></skill></ms2>");
        var t = new SkillDataTable(() => new[] { doc }, (e, n, _) => e.Elements(n).ToList());
        var d = t.GetSkillData(100);
        return new CastRecord
        {
            Skill = d, Level = d.GetLevelData(1), CastId = 0x1122334455L, Tick = 5, SendTick = 6, Motion = 0, Key = 30, ItemUid = 9,
            Flag = true, Position = new Vector3(10, 20, 30), Direction = new Vector3(1, 0, 0), Rotation = new Vector3(4, 5, 90),
        };
    }

    [Test]
    public void ALevelWithoutASequenceFiresItsFirstAttack()
    {
        Assert.That(SkillAttackFire.FirstAttack(Level("<motion><attack/></motion>")), Is.EqualTo(0));
        Assert.That(SkillAttackFire.FirstAttack(Level("<motion sequenceName=\"A\"><attack/></motion>")), Is.EqualTo(-1),
            "a sequence enters the skill state, its attacks fire at their points");
        Assert.That(SkillAttackFire.FirstAttack(Level("<motion/>")), Is.EqualTo(-1), "no current attack");
        var past = Level("<motion><attack/></motion>");
        past.AttackIndex = 1;
        Assert.That(SkillAttackFire.FirstAttack(past), Is.EqualTo(-1), "GetCurrentAttackData reads m_nAttackIndex");
    }

    [Test]
    public void ANotLastMotionCastsTheNextMotion()
    {
        var r = Level("<motion sequenceName=\"A\"/><motion sequenceName=\"B\"/>");
        var n = SkillCast.NextMotion(r, new Vector3(7, 8, 9), 1234);
        Assert.That(n, Is.Not.Null);
        Assert.That((n.Skill, n.Level, n.CastId, n.Motion), Is.EqualTo((r.Skill, r.Level, r.CastId, (byte)1)));
        Assert.That((n.Tick, n.SendTick), Is.EqualTo((1234, 1234)), "the request ctor's tick");
        Assert.That(n.Position, Is.EqualTo(new Vector3(7, 8, 9)), "the owner's position now");
        Assert.That(n.Direction, Is.EqualTo(r.Direction));
        Assert.That(n.Rotation, Is.EqualTo(new Vector3(0, 0, 90)), "Init's (0, 0, rotZ)");
        Assert.That((n.Key, n.ItemUid, n.Flag, n.HasSequence), Is.EqualTo((0, 0L, false, true)), "no key, no item, b3a clear");
        Assert.That(SkillCast.NextMotion(n, Vector3.Zero, 0), Is.Null, "the last motion");

        var noSeq = Level("<motion/><motion/>");
        Assert.That(SkillCast.NextMotion(noSeq, Vector3.Zero, 0).HasSequence, Is.False, "m_bAD from the level");
        Assert.That(n.Attached, Is.False);

        // FUN_1417ee120 :2980-2982: the next motion's record copies the attach (m_nB0 / m_strB8)
        var held = Level("<motion sequenceName=\"A\"/><motion sequenceName=\"B\"/>");
        held.AttachId = 4321;
        held.AttachNode = "Hold_Point00";
        var hn = SkillCast.NextMotion(held, Vector3.Zero, 0);
        Assert.That((hn.AttachId, hn.AttachNode), Is.EqualTo((4321, "Hold_Point00")));
    }
}
