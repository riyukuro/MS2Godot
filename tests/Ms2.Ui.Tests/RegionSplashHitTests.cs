using System.Numerics;
using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The own PC's region (OnSkillDamage mode 5, OnRegionSkillDamage) and splash (mode 6, OnSplashDamage) records. The client
/// builds a CSplashDamageRecord for each and PC::vfunc_35 (pc.cpp:1010) reacts: the push of PC::vfunc_107, then StateHit
/// (0xd) or StateIdle, through the same gates as a skill hit (vfunc_33).
/// </summary>
public class RegionSplashHitTests
{
    const int Self = 500, Region = 9, SpringSkill = 70000022, SplashSkill = 70000023;

    sealed class Body : IHitBody
    {
        public int ClientStateId { get; set; } = HitReaction.StateIdle;
        public bool Takes = true;
        public bool StateTakesHits => Takes;
        public bool HitHasDuration { get; set; }
        public int HitPushPriority { get; set; }
        public PushControl Push { get; } = new();
        public Vector3 FieldPosition { get; set; }
        public bool Riding => false;
        public int HoldTargetId => 0;
    }

    sealed class Field : IOwnHitField
    {
        public string NearestGrabNode(int ownerId, Vector3 pos) => null;
        public bool HolderRidesWithEventBuff2(int holderId) => false;
        public SkillAttackDamage Damage;
        public readonly List<(int Skill, short Level, int Motion, int Attack)> Asked = new();
        public readonly Dictionary<int, (int Skill, short Level)> Regions = new() { [Region] = (SpringSkill, 3) };
        public (Vector3 Pos, Vector3 Forward)? OwnerPose;
        public readonly List<int> OwnersAsked = new();

        public SkillAttackDamage AttackDamage(int skillId, short level, int motion, int attack)
        {
            Asked.Add((skillId, level, motion, attack));
            return Damage;
        }

        public bool ArrowRecord(int skillId, short level, int motion, int attack) => false;

        public (Vector3 Pos, Vector3 Forward)? Owner(int objectId)
        {
            OwnersAsked.Add(objectId);
            return objectId != 0 ? OwnerPose : null;
        }

        public (int Skill, short Level)? RegionSkill(int regionId) => Regions.TryGetValue(regionId, out var r) ? r : null;
    }

    static SkillAttackDamage Attack(int push, float distance = 600f, float up = 0f, int hitImmuneBreak = 0) => new()
    {
        Push = push, PushDistance = distance, PushUpDistance = up, PushDuration = 4f, PushPriority = 2,
        HitImmuneBreak = hitImmuneBreak, PushDown = 1, HitSpeedRate = 1f, HitPauseTime = 0.1f, PushAnimation = "anim",
        PushEaseType = 1,
    };

    static HitTarget Target(Vector3S origin, Vector3 dir, long damage = -10, int id = Self) =>
        new(id, new[] { new Hit(0, damage) }, origin, dir);

    static SkillDamage Mode5(HitTarget t, int owner = 77, byte attackPoint = 2) => new()
    {
        Mode = 5, OwnerId = owner, RegionId = Region, AttackPoint = attackPoint, Targets = { t },
    };

    static SkillDamage Mode6(HitTarget t) => new() { Mode = 6, SkillId = SplashSkill, Level = 1, Targets = { t } };

    /// <summary>The session's loop over the own PC's records (LiveSession.ReactToHits).</summary>
    static HitReaction.Change React(SkillDamage d, Body body, Field field, StateHitData data, uint armor = 0, bool ground = false)
    {
        var change = HitReaction.Change.None;
        foreach (var t in d.Targets)
        {
            if (t.TargetId != Self) continue;
            if (!OwnHitRecords.TryRecord(d, t, field, out var record)) return HitReaction.Change.None;
            data.Clear();
            change = OwnHitRecords.React(record, OwnHitRecords.Total(t), body, field, armor, false, ground, 0, data, out _);
        }
        return change;
    }

    [Test]
    public void RegionUpPushLaunchesTheOwnPc()
    {
        // The Spring Beach spring's push values: pushUpDistance 3050, pushdistance 600, pushduration 4
        var field = new Field { Damage = Attack(1, up: 3050f) };
        var body = new Body { FieldPosition = new Vector3(100, 0, 0) };
        var data = new StateHitData();
        var change = React(Mode5(Target(new Vector3S(0, 0, 0), Vector3.Zero)), body, field, data);
        Assert.That(change, Is.EqualTo(HitReaction.Change.Hit));
        Assert.That(field.Asked, Is.EqualTo(new[] { (SpringSkill, (short)3, 0, 2) }), "the region's skill and level, motion 0, the packet's attack");
        Assert.That((data.UpDistance, data.Duration, data.Distance, data.Priority, data.Animation), Is.EqualTo((3050f, 4f, 600f, 2, "anim")));
        Assert.That((body.Push.Running, body.Push.Lift, body.Push.Speed), Is.EqualTo((true, true, 6f)));
        Assert.That(body.Push.Dir, Is.EqualTo(Vector3.UnitX), "kind 1: away from the record's position");
    }

    [Test]
    public void SplashSidePushTakesThePositionAndTheDirectionOfTheRecord()
    {
        var data = new StateHitData();
        // kind 1 runs away from m_ptPos, the target's short vector
        var field = new Field { Damage = Attack(1) };
        var body = new Body();
        var change = React(Mode6(Target(new Vector3S(0, -200, 0), new Vector3(1, 0, 0))), body, field, data);
        Assert.That(change, Is.EqualTo(HitReaction.Change.Hit));
        Assert.That(field.Asked, Is.EqualTo(new[] { (SplashSkill, (short)1, 0, 0) }), "the packet's skill and level, motion 0, attack 0");
        Assert.That((body.Push.Running, body.Push.Lift, data.UpDistance), Is.EqualTo((true, false, 0f)));
        Assert.That(body.Push.Dir, Is.EqualTo(Vector3.UnitY));
        // kind 5 runs along m_ptDir, the target's float vector
        field = new Field { Damage = Attack(5) };
        body = new Body();
        React(Mode6(Target(new Vector3S(0, -200, 0), new Vector3(2, 0, 0))), body, field, data);
        Assert.That(body.Push.Dir, Is.EqualTo(Vector3.UnitX));
    }

    [Test]
    public void SplashWithoutAPushHitsOnlyAStateThatTakesHits()
    {
        var data = new StateHitData();
        var field = new Field { Damage = Attack(0, hitImmuneBreak: 1) };
        var body = new Body { Takes = true };
        Assert.That(React(Mode6(Target(default, Vector3.Zero)), body, field, data), Is.EqualTo(HitReaction.Change.Hit));
        Assert.That(body.Push.Running, Is.False);
        body = new Body { Takes = false };
        Assert.That(React(Mode6(Target(default, Vector3.Zero)), body, field, data), Is.EqualTo(HitReaction.Change.None));
        field = new Field { Damage = Attack(0) };
        body = new Body { Takes = true };
        Assert.That(React(Mode6(Target(default, Vector3.Zero)), body, field, data), Is.EqualTo(HitReaction.Change.None),
            "hitImmuneBreak 0 is not above PC::vfunc_64");
    }

    [Test]
    public void AlongTheOwnerForwardOnlyForARegionRecord()
    {
        var data = new StateHitData();
        // kind 5 with a zero m_ptDir takes the owner's forward: mode 5 names the owner
        var field = new Field { Damage = Attack(5), OwnerPose = (new Vector3(0, 500, 0), Vector3.UnitY) };
        var body = new Body();
        React(Mode5(Target(default, Vector3.Zero), owner: 77), body, field, data);
        Assert.That(field.OwnersAsked, Does.Contain(77));
        Assert.That(body.Push.Dir, Is.EqualTo(Vector3.UnitY));
        // mode 6's owner is 0: no forward, so no push runs, but the push hit still enters StateHit
        field = new Field { Damage = Attack(5), OwnerPose = (new Vector3(0, 500, 0), Vector3.UnitY) };
        body = new Body();
        Assert.That(React(Mode6(Target(default, Vector3.Zero)), body, field, data), Is.EqualTo(HitReaction.Change.Hit));
        Assert.That(body.Push.Running, Is.False);
        Assert.That(field.OwnersAsked, Is.EqualTo(new[] { 0 }), "a splash record has no owner");
    }

    [Test]
    public void SplashKind6PushesBackAlongAZeroHitRotation()
    {
        // CSplashDamageRecord::Init does not set m_ptHit: the CDamageRecord ctor's zero
        var field = new Field { Damage = Attack(6) };
        var body = new Body();
        var data = new StateHitData();
        var t = Target(new Vector3S(0, 0, 90), new Vector3(1, 0, 0));
        React(Mode6(t), body, field, data);
        Assert.That(body.Push.Dir, Is.EqualTo(Vector3.UnitY), "-forward of rotation 0, (0, -1, 0)");
    }

    [Test]
    public void State2fGoesIdleOnASkillHitButNotOnASplash()
    {
        var data = new StateHitData();
        var field = new Field { Damage = Attack(0) };
        var body = new Body { ClientStateId = HitReaction.State2f };
        var skillHit = new SkillDamage { Mode = 1, SkillId = 1, Level = 1, Targets = { Target(default, Vector3.Zero) } };
        Assert.That(React(skillHit, body, field, data), Is.EqualTo(HitReaction.Change.Idle));
        Assert.That(React(Mode6(Target(default, Vector3.Zero)), body, field, data), Is.EqualTo(HitReaction.Change.None));
        Assert.That(React(Mode5(Target(default, Vector3.Zero)), body, field, data), Is.EqualTo(HitReaction.Change.None));
    }

    [Test]
    public void GrabTargetStatePushesOrGoesIdle()
    {
        var data = new StateHitData();
        // a push hit in StateGrabTarget enters StateHit
        var field = new Field { Damage = Attack(1) };
        var body = new Body { ClientStateId = HitReaction.StateGrabTarget, FieldPosition = new Vector3(0, 100, 0) };
        Assert.That(React(Mode6(Target(default, Vector3.Zero)), body, field, data), Is.EqualTo(HitReaction.Change.Hit));
        // grabTargetType 2 with no push and no damage: bPush alone, no StateHit, so StateIdle
        var grab = Attack(0); grab.GrabTargetType = 2;
        field = new Field { Damage = grab };
        body = new Body { ClientStateId = HitReaction.StateGrabTarget };
        Assert.That(React(Mode6(Target(default, Vector3.Zero, damage: 0)), body, field, data), Is.EqualTo(HitReaction.Change.Idle));
    }

    [Test]
    public void SuperArmorAndTheFieldStopTheSplashPush()
    {
        var data = new StateHitData();
        var field = new Field { Damage = Attack(1, up: 3050f) };
        var body = new Body { FieldPosition = new Vector3(100, 0, 0) };
        Assert.That(React(Mode5(Target(default, Vector3.Zero)), body, field, data, armor: 3), Is.EqualTo(HitReaction.Change.None));
        Assert.That(body.Push.Running, Is.False, "super armor 3 holds against the push and the reaction");
        // pushApplyField 1: no push on a ground field (map type 9 or 3)
        var offGround = Attack(1, up: 3050f); offGround.PushApplyField = 1;
        field = new Field { Damage = offGround };
        body = new Body { FieldPosition = new Vector3(100, 0, 0) };
        Assert.That(React(Mode5(Target(default, Vector3.Zero)), body, field, data, ground: true), Is.EqualTo(HitReaction.Change.None));
        Assert.That(body.Push.Running, Is.False);
        Assert.That(React(Mode5(Target(default, Vector3.Zero)), body, field, data, ground: false), Is.EqualTo(HitReaction.Change.Hit));
        Assert.That(body.Push.Running, Is.True);
    }

    [Test]
    public void PositiveRegionDamagePushesWithoutStateHit()
    {
        // vfunc_107 only stops a push for a total of 0 (pc.cpp:4280); vfunc_35 enters StateHit only for a total below 0 or
        // the StateGrabTarget push: a region record of positive damage pushes and leaves the state as it is
        var field = new Field { Damage = Attack(1, up: 3050f, hitImmuneBreak: 1) };
        var body = new Body { FieldPosition = new Vector3(100, 0, 0) };
        var data = new StateHitData();
        Assert.That(React(Mode5(Target(default, Vector3.Zero, damage: 25)), body, field, data), Is.EqualTo(HitReaction.Change.None));
        Assert.That((body.Push.Running, body.Push.Lift), Is.EqualTo((true, true)));
        // a total of 0 starts no push at all
        body = new Body { FieldPosition = new Vector3(100, 0, 0) };
        Assert.That(React(Mode5(Target(default, Vector3.Zero, damage: 0)), body, field, data), Is.EqualTo(HitReaction.Change.None));
        Assert.That(body.Push.Running, Is.False);
    }

    /// <summary>A region (mode 5) or splash (mode 6) record as a server writes it: one target with one hit of
    /// <paramref name="amount"/>.</summary>
    static SkillDamage ReadRecord(byte mode, long amount, ProtocolProfile profile)
    {
        var w = new ByteWriter();
        w.WriteByte(mode);
        if (mode == 5) { w.WriteLong(1); w.WriteInt(77); w.WriteInt(Region); w.WriteByte(2); }
        else { w.WriteLong(1); w.WriteInt(SplashSkill); w.WriteShort(1); }
        w.WriteByte(1);
        w.WriteInt(Self); w.WriteByte(1);
        w.WriteShort(0); w.WriteShort(-200); w.WriteShort(0);
        w.WriteFloat(1); w.WriteFloat(0); w.WriteFloat(0);
        w.WriteByte(0); w.WriteLong(amount);
        var r = new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray());
        var d = SkillDamage.Read(r, profile);
        Assert.That(r.Available, Is.Zero);
        return d;
    }

    [Test]
    public void Gms2PositiveRegionAndSplashAmountsAreHits()
    {
        // vfunc_35 enters StateHit only for a total below 0 (pc.cpp:1010); the retail GMS2 server sends the hp taken below 0,
        // a server may send it positive: on the GMS2 profile both read as a hit, on KMS a positive total stays as sent
        foreach (byte mode in new byte[] { 5, 6 })
        {
            var field = new Field { Damage = Attack(1, up: 3050f, hitImmuneBreak: 1) };
            var d = ReadRecord(mode, 25, ProtocolProfile.Gms2);
            Assert.That(OwnHitRecords.Total(d.Targets[0]), Is.EqualTo(-25), $"mode {mode}: the GMS2 total");
            var body = new Body { FieldPosition = new Vector3(100, 0, 0) };
            Assert.That(React(d, body, field, new StateHitData()), Is.EqualTo(HitReaction.Change.Hit), $"mode {mode} on GMS2");
            Assert.That(body.Push.Running, Is.True);
            d = ReadRecord(mode, -25, ProtocolProfile.Gms2);
            Assert.That(OwnHitRecords.Total(d.Targets[0]), Is.EqualTo(-25), $"mode {mode}: a GMS2 amount below 0 is kept");
            d = ReadRecord(mode, 25, ProtocolProfile.Kms2525);
            Assert.That(OwnHitRecords.Total(d.Targets[0]), Is.EqualTo(25), $"mode {mode}: the KMS total as sent");
            body = new Body { FieldPosition = new Vector3(100, 0, 0) };
            Assert.That(React(d, body, field, new StateHitData()), Is.EqualTo(HitReaction.Change.None), $"mode {mode} on KMS");
            Assert.That((body.Push.Running, body.Push.Lift), Is.EqualTo((true, true)), "KMS: the push of a positive total, no StateHit");
        }
    }

    [Test]
    public void RepeatedRegionFiresDoNotRestartARunningPush()
    {
        // a push of the same or a higher priority runs (pc.cpp:4290): the next fire's push does not start again
        var field = new Field { Damage = Attack(1, up: 3050f) };
        var body = new Body { FieldPosition = new Vector3(100, 0, 0) };
        var data = new StateHitData();
        React(Mode5(Target(default, Vector3.Zero)), body, field, data);
        body.Push.Update(1.0);
        body.FieldPosition = new Vector3(0, 100, 0);
        React(Mode5(Target(default, Vector3.Zero)), body, field, data);
        Assert.That((body.Push.Time, body.Push.Dir), Is.EqualTo((1f, Vector3.UnitX)), "the first push runs on");
        // a higher priority push takes over
        var higher = Attack(1, up: 3050f); higher.PushPriority = 3;
        field.Damage = higher;
        React(Mode5(Target(default, Vector3.Zero)), body, field, data);
        Assert.That((body.Push.Time, body.Push.Dir, body.Push.Priority), Is.EqualTo((0f, Vector3.UnitY, 3)));
    }

    [Test]
    public void UnknownRegionOrOtherTargetGivesNoRecord()
    {
        var field = new Field { Damage = Attack(1) };
        var body = new Body();
        var data = new StateHitData();
        var d = Mode5(Target(default, Vector3.Zero));
        d.RegionId = 1234;
        Assert.That(React(d, body, field, data), Is.EqualTo(HitReaction.Change.None));
        Assert.That(field.Asked, Is.Empty, "GetRegionSkillObject null: OnRegionSkillDamage returns");
        Assert.That(React(Mode6(Target(default, Vector3.Zero, id: Self + 1)), body, field, data), Is.EqualTo(HitReaction.Change.None));
        Assert.That(body.Push.Running, Is.False);
    }
}
