using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The main type of every skill row both data sets share. The GMS2 per-skill files have no main type (the client's SkillData::Load
/// reads basic@mainType, skilloverlapcompare.cpp:821), so the port infers it from &lt;kinds type subType state&gt;
/// (<see cref="SkillData.GmsMainType"/>); the KMS value is the reference. The checks that read the main type
/// (book skill kind, item count kind, unride on use, cube state) must give the same answer on both sets.
/// The pairs (0,6) and (3,0) hold several main types and the state name tells them apart; the census fails when one of those
/// rows reads another main type than the KMS row. The classes left over are listed in <see cref="NotDerivable"/>.
/// </summary>
[DataFixture]
public class SkillMainTypeCensusTests
{
    /// <summary>
    /// The mismatch classes the pair and state cannot tell apart ("GMS2 read / KMS value"). KMS main type 30 is a (0,0) / (0,2) /
    /// (3,3) / (3,5) ... row whose GMS2 file carries no sign of it (the 1068 (0,0) rows, and 72 rows whose GMS2 pair is one
    /// of the real main types); the other classes are single skills whose own rows differ between the versions. A class that
    /// is not here, or a class whose row count moves, is a regression of the inference: a pair that stops mapping (say (0,2)
    /// read as 0) lands its rows in one of these classes, so the counts are pinned too. The same counts on KMS2_DEV and on
    /// the restored data.
    /// </summary>
    static readonly Dictionary<string, int> NotDerivable = new()
    {
        ["GMS2 0 / KMS 30"] = 1068, ["GMS2 2 / KMS 30"] = 57, ["GMS2 3 / KMS 30"] = 4, ["GMS2 4 / KMS 30"] = 2,
        ["GMS2 5 / KMS 30"] = 8, ["GMS2 6 / KMS 30"] = 1,
        ["GMS2 0 / KMS 2"] = 1, ["GMS2 0 / KMS 31"] = 1, ["GMS2 1 / KMS 2"] = 2, ["GMS2 2 / KMS 6"] = 1, ["GMS2 18 / KMS 19"] = 2,
    };

    static SkillDataTable Table(string dir) => GameTables.Shared(TestData.Packs(dir), "en").Skills.Skills;

    [Test, GameData("kms")]
    public void EveryGms2MainTypeMatchesTheKmsMainTypeOfTheSameSkill()
    {
        var gms = Table(DataSets.DirOf("MS2_GMS2_DATA"));
        var kms = Table(RcGap.KmsData());
        int shared = 0;
        var mismatches = new SortedDictionary<string, List<uint>>();
        foreach (var g in gms.Values.OrderBy(v => v.Id))
        {
            var k = kms.GetSkillData(g.Id);
            if (k == null) continue;
            shared++;
            if (k.MainType == g.MainType) continue;
            string key = $"GMS2 {g.MainType} / KMS {k.MainType}";
            if (!mismatches.TryGetValue(key, out var ids)) mismatches[key] = ids = new List<uint>();
            ids.Add(g.Id);
        }
        foreach (var m in mismatches)
            TestContext.WriteLine($"{m.Key}: {m.Value.Count} rows, e.g. {string.Join(",", m.Value.Take(6))}{(NotDerivable.ContainsKey(m.Key) ? " (not derivable)" : "")}");
        Assert.That(shared, Is.GreaterThan(5000), "the two sets share their skills");
        var wrong = mismatches.Where(m => !NotDerivable.TryGetValue(m.Key, out int n) || n != m.Value.Count).ToList();
        Assert.That(wrong, Is.Empty, string.Join("; ", wrong.Select(m => $"{m.Key}: {m.Value.Count} rows, e.g. {string.Join(",", m.Value.Take(6))}")));
    }
}
