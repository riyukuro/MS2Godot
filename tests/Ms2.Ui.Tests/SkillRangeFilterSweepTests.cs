using System.Xml.Linq;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every attribute of every skill attack &lt;range&gt; in the skill data (the skilldata files, or the GMS2 per-skill files),
/// against what Unk_RangeProperty::LoadElement @0x140800b50 (unit_1408001f0_skillrangeandtarget.cpp:150-178) reads and
/// CBaseCollision::Detect @0x1409fc6c0 (basecollision.cpp:317-422) applies. An attribute the loader does not read fails the
/// sweep, so a new one in the data is seen; the listing gives each one's count and values.
/// </summary>
public class SkillRangeFilterSweepTests
{
    /// <summary>The loader's attributes (the shape's Unk_RangeShape::Load :67 first) and what reads each one.</summary>
    static readonly Dictionary<string, string> Read = new()
    {
        ["rangeType"] = "applied: the area shape",
        ["distance"] = "applied: the area shape",
        ["height"] = "applied: the area shape",
        ["width"] = "applied: the area shape",
        ["endWidth"] = "applied: the area shape",
        ["rangeAdd"] = "applied: the area shape",
        ["rangeOffset"] = "applied: the area pose",
        ["rangeZRotateDegree"] = "applied: the area pose",
        ["includeCaster"] = "applied: the caster first",
        ["applyTarget"] = "applied: the world query kind",
        ["castTarget"] = "applied: the world query kind of a cast-target state",
        ["applyTargetIgnoreNpcRanks"] = "applied: the world query's npc classes",
        ["targetSelectType"] = "applied: the target filter's mode",
        ["targetHasBuffID"] = "applied: the target filter's buff",
        ["targetHasBuffOwner"] = "applied: the target filter's buff from the caster",
        ["targetSelectParty"] = "applied: the target filter's party (PC caster and PC target)",
        ["targetSelectGuild"] = "applied: the target filter's guild (PC caster and PC target)",
        ["targetStatCompare"] = "applied: the stat sort's stat",
        ["targetStatCompareFunction"] = "applied: the stat sort",
        ["targetHasBuffOverlapCount"] = "parsed, not applied: Detect does not read it (+0xd8 is padding there)",
        ["targetHasNotBuffID"] = "parsed, not applied: Detect does not read it (+0xdc is padding there)",
    };

    /// <summary>Attributes only the GMS2 data has: the client we port has no reader for them (LoadElement :150-178), so they
    /// stay unread. Any other unread attribute fails the sweep.</summary>
    static readonly Dictionary<string, string> Gms2Only = new()
    {
        ["targetSelectHasBuffType"] = "not read: GMS2 data only, no reader in the client's loader",
        ["onlyTargetSelectHasBuff"] = "not read: GMS2 data only, no reader in the client's loader",
        ["sensorStartDelay"] = "not read: GMS2 data only, no reader in the client's loader",
        ["sensorSplashStartDelay"] = "not read: GMS2 data only, no reader in the client's loader",
    };

    sealed class Tally
    {
        public int Ranges, Files, StatOther;
        public readonly SortedDictionary<string, int> Attributes = new(StringComparer.Ordinal);
        public readonly SortedDictionary<string, SortedDictionary<string, int>> Values = new(StringComparer.Ordinal);
        public readonly SortedDictionary<string, SortedSet<string>> Skills = new(StringComparer.Ordinal);
    }

    static readonly HashSet<string> Listed = new(StringComparer.Ordinal)
    {
        "targetSelectType", "targetHasBuffID", "targetHasBuffOwner", "targetSelectParty", "targetSelectGuild", "targetStatCompare",
        "targetStatCompareFunction", "targetHasBuffOverlapCount", "targetHasNotBuffID", "applyTargetIgnoreNpcRanks",
    };

    static Tally Count(string dir)
    {
        var packs = TestData.Packs(dir);
        var t = new Tally();
        foreach (var entry in GameTables.SkillFiles(packs))
        {
            t.Files++;
            var doc = XDocument.Parse(PerSkillFile.Wrap(entry, Ms2.Formats.Text.PackXml.Text(packs.Read("Xml", entry))));
            foreach (var skill in doc.Root?.Elements("skill") ?? Enumerable.Empty<XElement>())
                foreach (var range in skill.Descendants("attack").Elements("range"))
                {
                    t.Ranges++;
                    if (((string)range.Attribute("targetStatCompareFunction") ?? "0") != "0" && (string)range.Attribute("targetStatCompare") != "4")
                        t.StatOther++;
                    foreach (var a in range.Attributes())
                    {
                        string n = a.Name.LocalName;
                        t.Attributes[n] = t.Attributes.GetValueOrDefault(n) + 1;
                        if (!Listed.Contains(n)) continue;
                        var v = t.Values.TryGetValue(n, out var d) ? d : t.Values[n] = new SortedDictionary<string, int>(StringComparer.Ordinal);
                        v[a.Value] = v.GetValueOrDefault(a.Value) + 1;
                        var s = t.Skills.TryGetValue(n, out var set) ? set : t.Skills[n] = new SortedSet<string>(StringComparer.Ordinal);
                        if (s.Count < 12) s.Add((string)skill.Attribute("id"));
                    }
                }
        }
        return t;
    }

    static Tally Sweep(string variable, bool gms2)
    {
        var t = Count(RcGap.Data(variable));
        TestContext.WriteLine($"{variable}: {t.Files} files, {t.Ranges} attack ranges");
        foreach (var (name, n) in t.Attributes)
            TestContext.WriteLine($"  {name}: {n} ({(Read.TryGetValue(name, out var why) ? why : gms2 && Gms2Only.TryGetValue(name, out why) ? why : "NOT READ by the loader")})");
        foreach (var (name, values) in t.Values)
        {
            TestContext.WriteLine($"  {name} values: " + string.Join(", ", values.Select(v => $"{v.Key} x{v.Value}")));
            TestContext.WriteLine($"  {name} skills (first 12): " + string.Join(" ", t.Skills[name]));
        }
        Assert.That(t.Ranges, Is.GreaterThan(1000), "the attack ranges were read");
        Assert.That(t.Attributes.Keys.Where(n => !Read.ContainsKey(n) && !(gms2 && Gms2Only.ContainsKey(n))), Is.Empty,
            "a range attribute the client's loader does not read");
        // The stat sort carries stat 4 (HP) only; a sort on any other stat would need that stat named first.
        TestContext.WriteLine($"  stat sorts on a stat other than hp: {t.StatOther}");
        Assert.That(t.StatOther, Is.Zero, "a stat sort on a stat other than hp");
        return t;
    }

    /// <summary>MS2_DATA may itself be the GMS2 data (the GMS2 test leg sets MS2_DATA and MS2_GMS2_DATA to the same place): the
    /// GMS2-only attributes are expected then.</summary>
    [Test]
    public void EveryRestoreRangeAttributeIsRead() => Sweep("MS2_DATA", gms2: IsGms2Data(Environment.GetEnvironmentVariable("MS2_DATA")));

    static bool IsGms2Data(string dir)
    {
        var gms2 = Environment.GetEnvironmentVariable("MS2_GMS2_DATA");
        return !string.IsNullOrEmpty(dir) && !string.IsNullOrEmpty(gms2) &&
               string.Equals(Path.GetFullPath(dir).TrimEnd('/'), Path.GetFullPath(gms2).TrimEnd('/'), StringComparison.Ordinal);
    }

    [Test]
    public void EveryGms2RangeAttributeIsRead() => Sweep("MS2_GMS2_DATA", gms2: true);
}
