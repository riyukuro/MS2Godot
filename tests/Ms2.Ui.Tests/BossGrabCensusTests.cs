using System.Numerics;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every skill attack that pulls a player, over the whole skill data, checked on the own PC as a mode 1 record: standing,
/// held on to an npc's node and held by a riding PC. The damage's push kind 2 (toward the attacker) or 4 (to the record's
/// position) pulls (PushControl::Start, PC::vfunc_107).
/// </summary>
[DataFixture]
public class BossGrabCensusTests
{
    const int Self = 500, Attacker = 77, NpcHolder = 900, RidingHolder = 901;

    sealed class Body : IHitBody
    {
        public int ClientStateId { get; set; } = HitReaction.StateIdle;
        public bool StateTakesHits => true;
        public bool HitHasDuration { get; set; }
        public int HitPushPriority { get; set; }
        public PushControl Push { get; } = new();
        public Vector3 FieldPosition { get; set; } = new(1000, 0, 0);
        public bool Riding => false;
        public int HoldTargetId { get; set; }
    }

    sealed class Field(SkillDamageTable table) : IOwnHitField
    {
        public SkillAttackDamage AttackDamage(int skillId, short level, int motion, int attack) => table.Get(skillId, level, motion, attack);
        public bool ArrowRecord(int skillId, short level, int motion, int attack) => false;
        public (Vector3 Pos, Vector3 Forward)? Owner(int objectId) => objectId != 0 ? (new Vector3(0, -100, 0), Vector3.UnitY) : null;
        public (int Skill, short Level)? RegionSkill(int regionId) => null;
        public string NearestGrabNode(int ownerId, Vector3 pos) => null;
        public bool HolderRidesWithEventBuff2(int holderId) => holderId == RidingHolder;
    }

    static HitReaction.Change React(SkillDamage d, Body body, IOwnHitField field, StateHitData data)
    {
        var t = d.Targets[0];
        if (!OwnHitRecords.TryRecord(d, t, field, out var record)) return HitReaction.Change.None;
        data.Clear();
        return OwnHitRecords.React(record, OwnHitRecords.Total(t), body, field, 0, false, false, 0, data, out _);
    }

    /// <summary>Every pulling attack (push kind 2 or 4 with a push distance and duration, not a grab) as a mode 1 hit:
    /// on a standing PC the push runs toward the record; on a PC held on to an npc's node (StateHold, the holder not a
    /// riding PC, PC::FUN_141660120 false) it is a StateHit, which leaves the hold; on a PC held by a riding PC with the
    /// event buff (FUN_141660120 true, pc.cpp:2967-2988) the state does not change. PC::vfunc_33 starts the push
    /// (vfunc_107, pc.cpp:889) before it reads FUN_141660120 (:918-919), so the push runs in all three.</summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void EveryPullDrawsTheStandingPcInAndKnocksAHeldPcOff(string variable)
    {
        var tables = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");
        var field = new Field(tables.SkillDamage);
        var data = new StateHitData();
        int pulls = 0, drawn = 0, knocked = 0, kept = 0, still = 0;
        var skills = new SortedSet<uint>();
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
                        int kind = dmg.GetPush(false);
                        if (kind is not (2 or 4) || dmg.GrabTargetType == 1) continue;
                        if (!(dmg.PushDistance > 0f && dmg.PushDuration > 0f)) { still++; continue; }
                        pulls++;
                        skills.Add(id);
                        string at = $"skill {id} level {level} motion {m} attack {a} kind {kind}";
                        var hit = new SkillDamage
                        {
                            Mode = 1, OwnerId = Attacker, SkillId = (int)id, Level = (short)level, Motion = (byte)m, AttackPoint = (byte)a,
                            Targets = { new HitTarget(Self, new[] { new Hit(0, -10) }, default, default) },
                        };
                        var standing = new Body();
                        var change = React(hit, standing, field, data);
                        var toward = -standing.FieldPosition;
                        if (change == HitReaction.Change.Hit && standing.Push.Running && Vector3.Dot(standing.Push.Dir, toward) > 0f) drawn++;
                        else bad.Add($"{at}: standing {change} running {standing.Push.Running} dir {standing.Push.Dir}");
                        var onNpc = new Body { ClientStateId = HitReaction.StateHold, HoldTargetId = NpcHolder };
                        var off = React(hit, onNpc, field, data);
                        if (off == HitReaction.Change.Hit && onNpc.Push.Running) knocked++;
                        else bad.Add($"{at}: held on an npc {off} running {onNpc.Push.Running}");
                        var onRider = new Body { ClientStateId = HitReaction.StateHold, HoldTargetId = RidingHolder };
                        var stay = React(hit, onRider, field, data);
                        if (stay == HitReaction.Change.None && onRider.Push.Running) kept++;
                        else bad.Add($"{at}: held by a riding PC {stay} running {onRider.Push.Running}");
                    }
            }
        }
        string got = $"pull {drawn} of {pulls} ({skills.Count} skills); knocked off {knocked}; kept by a rider {kept}; no distance {still}";
        TestContext.Out.WriteLine($"{variable} {got}");
        TestContext.Out.WriteLine("pull skills: " + string.Join(",", skills));
        foreach (var b in bad.Take(40)) TestContext.Out.WriteLine("  " + b);
        Assert.That(pulls, Is.GreaterThan(0), "the skill data has pulling attacks (push kind 2 or 4 with a distance)");
        Assert.That(bad, Is.Empty);
        Assert.That((drawn, knocked, kept), Is.EqualTo((pulls, pulls, pulls)));
    }
}
