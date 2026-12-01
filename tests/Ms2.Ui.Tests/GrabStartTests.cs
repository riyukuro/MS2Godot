using System.Numerics;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The grab a hit starts on a PC: PC::vfunc_33 / vfunc_35 (pc.cpp:885-960, :1031-1044) through PC::FUN_1416538d0
/// (@0x1416538d0, pc.cpp:2786-2835) into StateGrabTarget (0x2b) with StateDataGrabTarget{the record's owner, the
/// grabber's nearest grab node}, and the gates that keep the plain reaction.
/// </summary>
[DataFixture]
public class GrabStartTests
{
    const int Self = 500, Grabber = 77;

    sealed class Body : IHitBody
    {
        public int ClientStateId { get; set; } = HitReaction.StateIdle;
        public bool StateTakesHits => ClientStateId != HitReaction.StateGrabTarget;   // StateGrabTarget's ctor sets m_n14 = 0
        public bool HitHasDuration { get; set; }
        public int HitPushPriority { get; set; }
        public PushControl Push { get; } = new();
        public Vector3 FieldPosition { get; set; } = new(10, 20, 30);
        public bool Riding { get; set; }
        public int HoldTargetId { get; set; }
    }

    sealed class Field(SkillDamageTable table = null) : IOwnHitField
    {
        public SkillAttackDamage Damage;
        public string Node = "Head01";                          // null: the grabber is gone, dead, stunned or has no grab nodes
        public int RidingHolder;                                // the holder that rides with event buff type 2
        public bool HolderRidesWithEventBuff2(int holderId) => holderId != 0 && holderId == RidingHolder;
        public readonly List<(int Owner, Vector3 Pos)> NodeAsked = new();
        public SkillAttackDamage AttackDamage(int skillId, short level, int motion, int attack) =>
            table != null ? table.Get(skillId, level, motion, attack) : Damage;
        public bool ArrowRecord(int skillId, short level, int motion, int attack) => false;
        public (Vector3 Pos, Vector3 Forward)? Owner(int objectId) => objectId != 0 ? (new Vector3(0, -100, 0), Vector3.UnitY) : null;
        public (int Skill, short Level)? RegionSkill(int regionId) => null;
        public string NearestGrabNode(int ownerId, Vector3 pos)
        {
            NodeAsked.Add((ownerId, pos));
            return ownerId == Grabber ? Node : null;
        }
    }

    static SkillAttackDamage Grab(int type = 1, string[] categories = null, int push = 1) => new()
    {
        Push = push, PushDistance = 100f, PushDuration = 0.5f, PushPriority = 2, HitImmuneBreak = 1, PushDown = 1,
        HitSpeedRate = 1f, HitPauseTime = 0.1f, PushAnimation = "anim", PushEaseType = 1,
        GrabTargetType = type, GrabNodeCategory = categories ?? ["Head"],
    };

    static SkillDamage Mode1(int skill = 1, short level = 1, byte motion = 0, byte attack = 0, long damage = -10) => new()
    {
        Mode = 1, OwnerId = Grabber, SkillId = skill, Level = level, Motion = motion, AttackPoint = attack,
        Targets = { new HitTarget(Self, new[] { new Hit(0, damage) }, default, default) },
    };

    static SkillDamage Mode6(long damage = -10) => new()
    {
        Mode = 6, SkillId = 1, Level = 1, Targets = { new HitTarget(Self, new[] { new Hit(0, damage) }, default, Vector3.UnitY) },
    };

    /// <summary>The session's loop over the PC's records (LiveSession / RemoteLayer ReactToHits).</summary>
    static HitReaction.Change React(SkillDamage d, Body body, IOwnHitField field, StateHitData data, out string node,
        uint armor = 0)
    {
        node = null;
        var t = d.Targets[0];
        if (!OwnHitRecords.TryRecord(d, t, field, out var record)) return HitReaction.Change.None;
        data.Clear();
        return OwnHitRecords.React(record, OwnHitRecords.Total(t), body, field, armor, false, false, 0, data, out node);
    }

    [Test]
    public void AGrabHitHoldsThePcOnTheGrabbersNearestNode()
    {
        // FUN_1416538d0: vfunc_59(0x2b, StateDataGrabTarget{m_nTarget = the record's owner, m_strNode = the nearest node});
        // vfunc_33 then has bReact false and state 0x2b: no StateHit and no StateIdle
        var body = new Body();
        var field = new Field { Damage = Grab() };
        var data = new StateHitData();
        Assert.That(React(Mode1(), body, field, data, out string node), Is.EqualTo(HitReaction.Change.Grab));
        Assert.That(node, Is.EqualTo("Head01"));
        Assert.That(field.NodeAsked, Is.EqualTo(new[] { (Grabber, body.FieldPosition) }), "the owner's node nearest to the PC");
        Assert.That(data.Duration, Is.EqualTo(0f), "no StateHit data");
        // a grab of no damage grabs too: FUN_1416538d0 runs before the damage / push test
        Assert.That(React(Mode1(damage: 0), body, field, data, out node), Is.EqualTo(HitReaction.Change.Grab));
        // a splash record (vfunc_35) has the same gate; mode 6's owner is 0, which is no grabber
        Assert.That(React(Mode6(), body, field, data, out node), Is.Not.EqualTo(HitReaction.Change.Grab));
        Assert.That(node, Is.Null);
    }

    [Test]
    public void TheGrabGatesKeepThePlainReaction()
    {
        var data = new StateHitData();
        // no grab node category: the category loop finds no node
        var body = new Body();
        var field = new Field { Damage = Grab(categories: []) };
        Assert.That(React(Mode1(), body, field, data, out string node), Is.EqualTo(HitReaction.Change.Hit));
        Assert.That((node, field.NodeAsked.Count), Is.EqualTo(((string)null, 0)));
        // grabTargetType 0 or 2 never grabs
        field = new Field { Damage = Grab(type: 2) };
        Assert.That(React(Mode1(), body, field, data, out node), Is.EqualTo(HitReaction.Change.Hit));
        Assert.That(field.NodeAsked, Is.Empty);
        // riding (IsRiding)
        field = new Field { Damage = Grab() };
        Assert.That(React(Mode1(), new Body { Riding = true }, field, data, out node), Is.EqualTo(HitReaction.Change.Hit));
        // the grabber gone, dead, stunned or without grab nodes: no node
        field = new Field { Damage = Grab(), Node = null };
        Assert.That(React(Mode1(), body, field, data, out node), Is.EqualTo(HitReaction.Change.Hit));
        Assert.That(node, Is.Null);
        // already grabbed: StateGrabTarget's own branch, no second grab; a type 1 attack does not push, so without damage
        // nothing changes and with damage it is the plain StateHit of its push kind
        field = new Field { Damage = Grab() };
        var grabbed = new Body { ClientStateId = HitReaction.StateGrabTarget };
        Assert.That(React(Mode1(damage: 0), grabbed, field, data, out node), Is.EqualTo(HitReaction.Change.None));
        Assert.That(React(Mode1(), grabbed, field, data, out node), Is.EqualTo(HitReaction.Change.Hit));
        Assert.That(field.NodeAsked, Is.Empty);
        // the super armor holds the reaction (nPush 0): FUN_1416538d0 is not reached
        Assert.That(React(Mode1(), body, field, data, out node, armor: 3), Is.EqualTo(HitReaction.Change.None));
        Assert.That(node, Is.Null);
    }

    [Test]
    public void APcHeldByARidingPcIsNeitherGrabbedNorHit()
    {
        // PC::FUN_141660120 (pc.cpp:2967-2988): in StateHold (0x20) with a holder that rides and has an enabled event buff
        // of type 2, FUN_1416538d0 returns 0 (pc.cpp:2826-2827) and vfunc_33 then has bReact false (:914-915): no grab
        // and no StateHit
        const int Holder = 900;
        var data = new StateHitData();
        var held = new Body { ClientStateId = HitReaction.StateHold, HoldTargetId = Holder };
        var field = new Field { Damage = Grab(), RidingHolder = Holder };
        Assert.That(React(Mode1(), held, field, data, out string node), Is.EqualTo(HitReaction.Change.None));
        Assert.That((node, field.NodeAsked.Count), Is.EqualTo(((string)null, 0)));
        field.Damage = Grab(type: 0);
        Assert.That(React(Mode1(), held, field, data, out node), Is.EqualTo(HitReaction.Change.None), "a plain push hit");
        // a holder that does not ride with the buff: the grab goes on, and a plain hit is a StateHit
        field = new Field { Damage = Grab(), RidingHolder = Holder + 1 };
        Assert.That(React(Mode1(), held, field, data, out node), Is.EqualTo(HitReaction.Change.Grab));
        field.Damage = Grab(type: 0);
        Assert.That(React(Mode1(), held, field, data, out node), Is.EqualTo(HitReaction.Change.Hit));
    }

    /// <summary>The whole list of grabbing (grabTargetType 1) and releasing (2) attacks of the data, as a mode 1 hit on a
    /// standing PC whose grabber has the node: each grab enters StateGrabTarget on it, and in StateGrabTarget each release
    /// pushes the PC out (StateHit or StateIdle) and no grab enters it again.</summary>
    [GameData]
    [DataCase("MS2_DATA", "grab 47 of 47; release 44 of 44; regrab 0")]
    [DataCase("MS2_GMS2_DATA", "grab 47 of 47; release 44 of 44; regrab 0")]
    public void EveryGrabAttackGrabsAndEveryReleaseFrees(string variable, string expected)
    {
        var tables = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");
        var field = new Field(tables.SkillDamage);
        var data = new StateHitData();
        int grabs = 0, grabbed = 0, releases = 0, freed = 0, regrab = 0;
        var bad = new List<string>();
        foreach (var id in tables.SkillDamage.SkillIds)
        {
            var s = tables.Skills.GetSkillData(id);
            for (int level = 0; level <= s.MaxLevelRaw + 1; level++)
            {
                var lv = s.GetLevelData(level);
                if (lv == null) continue;
                for (int m = 0; m < lv.Motions.Count; m++)
                    for (int a = 0; a < lv.Motions[m].Attacks.Count; a++)
                    {
                        var dmg = tables.SkillDamage.Get((int)id, level, m, a);
                        if (dmg.GrabTargetType is not (1 or 2)) continue;
                        var hit = Mode1((int)id, (short)level, (byte)m, (byte)a);
                        string at = $"skill {id} level {level} motion {m} attack {a}";
                        var idle = new Body();
                        var held = new Body { ClientStateId = HitReaction.StateGrabTarget };
                        var change = React(hit, idle, field, data, out string node);
                        var inGrab = React(hit, held, field, data, out _);
                        if (dmg.GrabTargetType == 1)
                        {
                            grabs++;
                            if (change == HitReaction.Change.Grab && node == field.Node) grabbed++;
                            else bad.Add($"{at}: {change} {node}");
                        }
                        else
                        {
                            releases++;
                            if (inGrab is HitReaction.Change.Hit or HitReaction.Change.Idle) freed++;
                            else bad.Add($"{at}: in the grab {inGrab}");
                        }
                        if (inGrab == HitReaction.Change.Grab) regrab++;
                    }
            }
        }
        string got = $"grab {grabbed} of {grabs}; release {freed} of {releases}; regrab {regrab}";
        TestContext.Out.WriteLine($"{variable} {got}");
        Assert.That(bad, Is.Empty);
        Assert.That(got, Is.EqualTo(expected));
        // the proof skills: Alvanos 40600128 and Venom Spirit 40600306, motion 1
        Assert.That(React(Mode1(40600128, 1, 1, 0), new Body(), field, data, out string n1), Is.EqualTo(HitReaction.Change.Grab));
        Assert.That(React(Mode1(40600306, 1, 1, 0), new Body(), field, data, out string n2), Is.EqualTo(HitReaction.Change.Grab));
        Assert.That((n1, n2), Is.EqualTo((field.Node, field.Node)));
    }
}
