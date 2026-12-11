using System.Globalization;
using System.Numerics;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The auto target's data defaults on the real skill rows: SkillData::Load reads &lt;stateAttr autoTargeting autoTargetingType&gt;
/// (skilloverlapcompare.cpp:858-859) over the ctor's 1 and 0 (:673), and Unk_SkillBlock160::Load (skillleveldata.cpp:551-559)
/// reads &lt;basic&gt;&lt;autoTargeting autoTargetingMaxDegree ...&gt; over 210, 0, 0, 0 (:532-538); XmlGetAttr leaves an absent
/// attribute alone. The KMS rows leave most of them out (the default skills); the GMS2 per-skill files write them all.
/// </summary>
[DataFixture]
public class AutoTargetDataTests
{
    /// <summary>The heavy gunner's basic attack: no autoTargeting attribute and no &lt;autoTargeting&gt; in the KMS row; the GMS2 row
    /// writes the same values (1, 0, 210).</summary>
    const uint DefaultRow = 10600001;

    static HitCandidate Mob(int id, float x, float y) => new()
    {
        Id = id, Position = new Vector3(x, y, 0), Body = SkillHit.PlayerBody(new Vector3(x, y, 0), 0), Kind = HitKind.Npc, Team = 0, Hp = 100,
    };

    [Test, GameData]
    public void TheDefaultBasicAttackTurnsToTheMoreAheadOfTwoMobs()
    {
        using var packs = new PackSet(DataSets.Dir());
        var tables = GameTables.Shared(packs, "en");
        var d = tables.Skills.GetSkillData(DefaultRow);
        Assert.That(d, Is.Not.Null);
        var r = new CastRecord { Skill = d, Level = d.GetLevelData(1), Rotation = new Vector3(0, 0, 90) };
        var at = r.Level.AutoTarget;
        Assert.That((d.AutoTargeting, d.AutoTargetingType, at.MaxDegree, at.MaxDistance, at.MaxHeight), Is.EqualTo((1, 0u, 210f, 0f, 0f)));
        var a = SkillAttackFire.AttackAt(r, r.AttackIndex);
        Assert.That(a, Is.Not.Null, "the first attack");
        TestContext.Progress.WriteLine($"{DefaultRow} ({DataSets.Name}): range shape {a.Range.Shape}, distance {a.Range.Distance}, applyTarget {a.Range.ApplyTarget}");
        // straight ahead at 150 and 45 degrees off at 100 (W7's two mobs): type 0 takes the more ahead one
        float q = MathF.Sqrt(0.5f) * 100f;
        var owner = new HitCandidate { Id = 42, Position = Vector3.Zero, Body = SkillHit.PlayerBody(Vector3.Zero, 0), IsOwner = true, Kind = HitKind.Pc, Team = 1, Hp = 1 };
        var all = new[] { Mob(1, 150, 0), Mob(2, q, -q), owner };
        r.Rotation = new Vector3(0, 0, 80);   // the aim between the two (45 off is at 45)
        bool picked = SkillCast.AutoTarget(r, Vector3.Zero, 80, all, new List<HitCandidate>(), new List<int>(), false, out float yaw);
        Assert.That((picked, yaw, r.Rotation.Z), Is.EqualTo((true, 90f, 90f)));
    }

    /// <summary>
    /// Every skill row: the read autoTargeting and autoTargetingType are the stateAttr's or the ctor's 1 and 0, and each level's
    /// max degree is that of the &lt;autoTargeting&gt; block it reads (the level's own on a GMS2 row, else &lt;basic&gt;'s) or 210
    /// without one or without the attribute.
    /// </summary>
    [Test, GameData]
    public void EverySkillRowReadsTheAutoTargetingAttributesOrTheDefaults()
    {
        using var packs = new PackSet(DataSets.Dir());
        var tables = GameTables.Shared(packs, "en");
        var raw = new Dictionary<uint, XElement>();
        foreach (var n in GameTables.SkillFiles(packs))
        {
            var doc = PerSkillFile.Id(n) == null ? GameStrings.Parse(packs.Read("Xml", n))
                : XDocument.Parse(PerSkillFile.Wrap(n, Ms2.Formats.Text.PackXml.Text(packs.Read("Xml", n))));
            foreach (var e in doc.Root?.Elements("skill") ?? Enumerable.Empty<XElement>())
                if (uint.TryParse((string)e.Attribute("id"), out var id)) raw[id] = e;
        }
        Assert.That(raw.Count, Is.GreaterThan(5000));
        int rows = 0, defaultOn = 0, off = 0, typeSet = 0, levels = 0, degreeDefault = 0, degreeSet = 0, perLevel = 0;
        var bad = new List<string>();
        foreach (var (id, e) in raw)
        {
            var d = tables.Skills.GetSkillData(id);
            if (d == null) continue;
            rows++;
            var state = e.Element("basic")?.Element("stateAttr");
            string on = (string)state?.Attribute("autoTargeting"), type = (string)state?.Attribute("autoTargetingType");
            int wantOn = on == null ? 1 : int.Parse(on, CultureInfo.InvariantCulture);
            uint wantType = type == null ? 0 : uint.Parse(type, CultureInfo.InvariantCulture);
            if (on == null) defaultOn++;
            if (wantOn == 0) off++;
            if (type != null) typeSet++;
            if (d.AutoTargeting != wantOn || d.AutoTargetingType != wantType)
                bad.Add($"{id}: autoTargeting {d.AutoTargeting}/{d.AutoTargetingType}, the row {on ?? "-"}/{type ?? "-"}");
            var basic = e.Element("basic");
            foreach (var l in Ms2.Ui.FeatureElements.Collect(packs, e, "level", "value"))
            {
                var lv = d.GetLevelData(Xml.Int(l, "value"));
                if (lv == null) continue;
                levels++;
                var from = Ms2.Formats.World.SkillTable.BlockParent(e, l, "autoTargeting");
                if (from != null && from != basic) perLevel++;
                string deg = (string)from?.Element("autoTargeting")?.Attribute("autoTargetingMaxDegree");
                float wantDeg = deg == null ? 210f : float.Parse(deg, CultureInfo.InvariantCulture);
                if (deg == null) degreeDefault++; else degreeSet++;
                if (lv.AutoTarget.MaxDegree != wantDeg) bad.Add($"{id} level {lv.Level}: max degree {lv.AutoTarget.MaxDegree}, the row {deg ?? "-"}");
            }
        }
        TestContext.Progress.WriteLine($"auto targeting ({DataSets.Name}): {rows} rows, {defaultOn} without autoTargeting (on by default), "
            + $"{off} off, {typeSet} with a type; {levels} levels, max degree: {degreeSet} set, {degreeDefault} default 210, {perLevel} from the level's own block");
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(30)));
        Assert.That(off, Is.GreaterThan(0), "rows with autoTargeting=\"0\"");
    }

    /// <summary>
    /// Whole list of the casts that send a target distance: the levels whose &lt;autoTargeting autoTargetUseMove&gt; is set
    /// (SkillCast's auto target, the SkillUse request's +0x74, which the server sends back to the other players), with their
    /// motions by movetype (0 linear, 1 arc, 2 blink, 3 move input) and the motions with no keyMove and no movedistance.
    /// </summary>
    [Test, GameData]
    public void TheUseMoveLevelsAndTheirMotionKinds()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var tables = GameTables.Shared(packs, "en");
        var motions = SkillTable.For(packs);
        var skills = new SortedSet<uint>();
        int levels = 0, still = 0;
        var kinds = new int[5];
        foreach (var d in tables.Skills.Skills.Values)
            foreach (var lv in d.Levels)
            {
                if (lv.AutoTarget.UseMove == 0) continue;
                skills.Add(d.Id);
                levels++;
                for (int i = 0, n = motions.MotionCount((int)d.Id, lv.Level); i < n; i++)
                {
                    var mo = motions.Motion((int)d.Id, lv.Level, i);
                    kinds[Math.Clamp(mo.MoveType, 0, 4)]++;
                    if (mo.KeyMove == 0f && mo.MoveDistance == 0f) still++;
                }
            }
        TestContext.Progress.WriteLine($"autoTargetUseMove ({DataSets.Name}): {skills.Count} skills, {levels} levels; motions linear {kinds[0]}, arc {kinds[1]}, "
            + $"blink {kinds[2]}, move input {kinds[3]}, other {kinds[4]}; {still} without keyMove or movedistance; skills {string.Join(" ", skills)}");
        Assert.That(skills, Is.Not.Empty);
    }
}
