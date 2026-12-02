using System.Numerics;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The skill attacks that grab, hold on to, pull or carry a player, over the whole skill data, counted by the attack fields
/// that mark them. SkillAttackData::Load (skillattackdata.cpp:586-596) reads grabTargetType (1 grabs, 2 releases),
/// unrideOnHit (the mounts a hit knocks its target off, as bits of the ride type: 1 a mount item, 2 a battle mount, 4 an
/// object mount) and compulsionType (1 a forced hit, 2 a forced critical) on the &lt;attack&gt; element; the client keeps the
/// last two and never reads them again, the server acts on them. The damage's push kind 2 (toward the attacker) or 4 (to
/// the record's position) pulls (PushControl::Start, PC::vfunc_107). Each pull is checked on the own PC as a mode 1
/// record, standing and held on to an npc or a riding PC.
/// </summary>
[DataFixture]
public class BossGrabCensusTests
{
    const int Self = 500, Attacker = 77, NpcHolder = 900, RidingHolder = 901;
    const int GriffonPharaohGrab = 50000375;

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

    static string Attr(XElement e, string name) => ((string)e.Attribute(name))?.Trim() ?? "";
    static bool Set(string v) => v.Length > 0 && v != "0" && !v.Equals("false", StringComparison.OrdinalIgnoreCase);

    /// <summary>The skill ids whose &lt;attack&gt; elements carry each marking field, from the raw skill files.</summary>
    static (SortedSet<int> Grab, SortedSet<int> Release, SortedDictionary<string, SortedSet<int>> Unride,
        SortedDictionary<string, SortedSet<int>> Compulsion) Marked(PackSet packs)
    {
        var grab = new SortedSet<int>();
        var release = new SortedSet<int>();
        var unride = new SortedDictionary<string, SortedSet<int>>(StringComparer.Ordinal);
        var compulsion = new SortedDictionary<string, SortedSet<int>>(StringComparer.Ordinal);
        static void Add(SortedDictionary<string, SortedSet<int>> by, string value, int id)
        {
            if (!by.TryGetValue(value, out var ids)) by[value] = ids = new SortedSet<int>();
            ids.Add(id);
        }
        var names = packs.List("Xml").Where(n => n.StartsWith("skilldata/", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).ToList();
        bool perSkill = names.Count == 0;
        if (perSkill) names = packs.List("Xml").Where(n => PerSkillFile.Id(n) != null).ToList();
        foreach (var n in names)
        {
            string text = Ms2.Formats.Text.PackXml.Text(packs.Read("Xml", n));
            if (perSkill) text = PerSkillFile.Wrap(n, text);
            XDocument doc;
            try { doc = XDocument.Parse(text.TrimStart('﻿')); } catch (System.Xml.XmlException) { continue; }
            foreach (var skill in doc.Root?.Elements("skill") ?? Enumerable.Empty<XElement>())
            {
                if (!int.TryParse(Attr(skill, "id"), out int id)) continue;
                foreach (var attack in skill.Descendants("attack"))
                {
                    string g = Attr(attack, "grabTargetType");
                    if (g == "1") grab.Add(id);
                    else if (g == "2") release.Add(id);
                    if (Attr(attack, "unrideOnHit") is var u && Set(u)) Add(unride, u, id);
                    foreach (var c in Attr(attack, "compulsionType").Split(',', StringSplitOptions.TrimEntries).Where(Set)) Add(compulsion, c, id);
                }
            }
        }
        return (grab, release, unride, compulsion);
    }

    static HitReaction.Change React(SkillDamage d, Body body, IOwnHitField field, StateHitData data)
    {
        var t = d.Targets[0];
        if (!OwnHitRecords.TryRecord(d, t, field, out var record)) return HitReaction.Change.None;
        data.Clear();
        return OwnHitRecords.React(record, OwnHitRecords.Total(t), body, field, 0, false, false, 0, data, out _);
    }

    /// <summary>The skills of each marking field and value on the data; the Griffon Pharaoh's carry (50000375) has an
    /// unrideOnHit and compulsionType 1. The server reads compulsionType 1 as a forced hit and 2 as a forced critical; 3 and 4 have no meaning there.</summary>
    [GameData]
    [DataCase("MS2_DATA", "grab 40; release 37; unrideOnHit 1: 7604, 2: 1, 5: 9; compulsionType 1: 729, 2: 17, 3: 364, 4: 15")]
    [DataCase("MS2_GMS2_DATA", "grab 40; release 37; unrideOnHit 1: 7634, 2: 1, 5: 9; compulsionType 1: 742, 2: 10, 3: 363")]
    public void TheGrabHoldAndCarrySkillsAreListedByTheirFields(string variable, string expected)
    {
        var (grab, release, unride, compulsion) = Marked(TestData.Packs(DataSets.Dir()));
        static string Counts(SortedDictionary<string, SortedSet<int>> by) => string.Join(", ", by.Select(v => $"{v.Key}: {v.Value.Count}"));
        string got = $"grab {grab.Count}; release {release.Count}; unrideOnHit {Counts(unride)}; compulsionType {Counts(compulsion)}";
        TestContext.Out.WriteLine($"{variable} {got}");
        TestContext.Out.WriteLine("grab: " + string.Join(",", grab));
        TestContext.Out.WriteLine("release: " + string.Join(",", release));
        foreach (var (v, ids) in unride.Where(v => v.Key != "1")) TestContext.Out.WriteLine($"unrideOnHit {v}: " + string.Join(",", ids));
        foreach (var (v, ids) in compulsion) TestContext.Out.WriteLine($"compulsionType {v} (skills from 20000000): " + string.Join(",", ids.Where(i => i >= 20000000)));
        TestContext.Out.WriteLine("griffon: unrideOnHit " + string.Join("/", unride.Where(v => v.Value.Contains(GriffonPharaohGrab)).Select(v => v.Key))
            + "; compulsionType " + string.Join("/", compulsion.Where(v => v.Value.Contains(GriffonPharaohGrab)).Select(v => v.Key)));
        Assert.That(unride.Values.Any(ids => ids.Contains(GriffonPharaohGrab)), "the carry knocks off a mount");
        Assert.That(compulsion.TryGetValue("1", out var forced) && forced.Contains(GriffonPharaohGrab), "the carry's forced hit");
        Assert.That(got, Is.EqualTo(expected));
    }

    /// <summary>Every pulling attack (push kind 2 or 4 with a push distance and duration, not a grab) as a mode 1 hit:
    /// on a standing PC the push runs toward the record; on a PC held on to an npc's node (StateHold, the holder not a
    /// riding PC, PC::FUN_141660120 false) it is a StateHit, which leaves the hold; on a PC held by a riding PC with the
    /// event buff (FUN_141660120 true, pc.cpp:2967-2988) the state does not change. PC::vfunc_33 starts the push
    /// (vfunc_107, pc.cpp:889) before it reads FUN_141660120 (:918-919), so the push runs in all three.</summary>
    [GameData]
    [DataCase("MS2_DATA", "pull 287 of 287 (41 skills); knocked off 287; kept by a rider 287; no distance 123")]
    [DataCase("MS2_GMS2_DATA", "pull 287 of 287 (41 skills); knocked off 287; kept by a rider 287; no distance 125")]
    public void EveryPullDrawsTheStandingPcInAndKnocksAHeldPcOff(string variable, string expected)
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
        Assert.That(bad, Is.Empty);
        Assert.That(got, Is.EqualTo(expected));
    }

    /// <summary>The Griffon Pharaoh's AI announces its grab for 6 s with the npc AI string GriffonPharaoh01Boss_Grab
    /// (NpcNotice announce, CServerString m_npcAi): the key is in the data.</summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void TheGrabAnnounceKeyHasItsText(string variable)
    {
        var tables = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");
        string text = tables.NpcAiStrings.GetString("$GriffonPharaoh01Boss_Grab$");
        TestContext.Out.WriteLine($"{variable}: {text}");
        Assert.That(text, Does.Not.StartWith("NO KEY"));
        Assert.That(text, Is.Not.Empty);
    }
}
