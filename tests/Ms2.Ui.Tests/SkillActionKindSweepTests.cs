using Ms2.Formats.Pack;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The state-skill kind (SkillData.ActionKind, FUN_1407e9bd0 on the KMS main type) of every skill row. The GMS2 per-skill files
/// have no main type, so their kind comes from &lt;kinds state&gt;. The sweep reads both data sets and compares every id they
/// share (the KMS value is the reference); a GMS2 row's kind that differs is a failure, and the rows with a kind are listed.
/// </summary>
[DataFixture]
public class SkillActionKindSweepTests
{
    static SkillDataTable Table(string dir)
    {
        var packs = TestData.Packs(dir);
        return GameTables.Shared(packs, "en").Skills.Skills;
    }

    [Test, GameData("kms")]
    public void EveryGms2KindMatchesTheKmsKindOfTheSameSkill()
    {
        var gms = Table(DataSets.DirOf("MS2_GMS2_DATA"));
        var kms = Table(RcGap.KmsData());
        int rows = 0, withKind = 0, shared = 0;
        var mismatches = new List<string>();
        var listing = new List<string>();
        foreach (var g in gms.Values.OrderBy(v => v.Id))
        {
            rows++;
            var k = kms.GetSkillData(g.Id);
            if (k != null) shared++;
            if (g.ActionKind != 0)
            {
                withKind++;
                listing.Add($"{g.Id}: GMS2 {g.ActionKind:x} (main type {g.MainType}), KMS {(k == null ? "-" : k.ActionKind.ToString("x"))}");
            }
            if (k != null && k.ActionKind != g.ActionKind)
                mismatches.Add($"{g.Id}: GMS2 {g.ActionKind:x}, KMS {k.ActionKind:x}");
        }
        TestContext.WriteLine($"GMS2 rows {rows}, shared with KMS {shared}, rows with a kind {withKind}, mismatches {mismatches.Count}");
        foreach (var l in listing) TestContext.WriteLine("  " + l);
        Assert.That(shared, Is.GreaterThan(5000), "the two sets share their skills");
        Assert.That(withKind, Is.GreaterThan(100));
        Assert.That(mismatches, Is.Empty, string.Join("\n", mismatches.Take(40)));
    }

    /// <summary>The five rows of the review: the swim dash is the only (type 0, subType 6) row that dashes.</summary>
    [Test, GameData("gms2")]
    public void OnlyTheSwimDashRowIsTheSwimDash()
    {
        var gms = Table(RcGap.Data("MS2_GMS2_DATA"));
        Assert.That(new uint[] { 20000001, 20000011, 20000031, 19900061, 99910243 }.Select(id => gms.GetSkillData(id).ActionKind),
            Is.EqualTo(new[] { 0x1c, 0x1d, 0x20, 0, 0 }));
        Assert.That(gms.Values.Count(v => v.ActionKind == SkillCast.SwimDashState), Is.EqualTo(1));
    }
}
