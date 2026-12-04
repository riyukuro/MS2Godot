using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui.Skills;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// FUN_141769b70's three constants (skillslot.cpp:3027-3041): m_kFlyCast, m_kCastReuse and m_kCastRepeat are the constants
/// EnableSkillJumpDown, SkillGlobalCooldown and SkillGlobalCooldown_CheckSameSkill (clientconstants.h:707-709), read from the
/// tables over the compiled defaults.
/// </summary>
[DataFixture]
public class SkillCastConstantsTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();

    [Test]
    public void WithoutTheKeysTheClientDefaultsHold()
    {
        var c = new CastWorld();
        c.ReadConstants(new ClientConstants(System.Array.Empty<KeyValuePair<string, string>>()));
        Assert.That((c.FlyCast, c.CastReuse, c.CastRepeat), Is.EqualTo((0, 0.5f, 0)), "unit_1402ab440_constantsblocks.cpp:1441-1443");

        c.ReadConstants(new ClientConstants(new Dictionary<string, string>
        {
            ["EnableSkillJumpDown"] = "1", ["SkillGlobalCooldown"] = "0.2f", ["SkillGlobalCooldown_CheckSameSkill"] = "1",
        }));
        Assert.That((c.FlyCast, c.CastReuse, c.CastRepeat), Is.EqualTo((1, 0.2f, 1)));
    }

    [Test]
    public void TheDefaultReuseWindowRefusesAnInstantCastHalfASecondLater()
    {
        var c = new CastWorld();
        c.ReadConstants(new ClientConstants(System.Array.Empty<KeyValuePair<string, string>>()));
        c.LastCastTime = 10f;
        c.GameTime = 10.5;
        Assert.That(c.LastCastTime + c.CastReuse >= c.GameTime, Is.True, "the limit is inclusive (skillslot.cpp:3038)");
        c.GameTime = 10.51;
        Assert.That(c.LastCastTime + c.CastReuse >= c.GameTime, Is.False);
    }

    [Test]
    [GameData]
    public void TheDataSetsValuesAreRead()
    {
        packs ??= TestData.Packs(DataSets.Dir());
        var k = FeatureElements.Constants(packs);
        var c = new CastWorld();
        c.ReadConstants(k);
        TestContext.Out.WriteLine($"{DataSets.Name}: EnableSkillJumpDown={k.String("EnableSkillJumpDown") ?? "(default)"} "
            + $"SkillGlobalCooldown={k.String("SkillGlobalCooldown") ?? "(default)"} "
            + $"SkillGlobalCooldown_CheckSameSkill={k.String("SkillGlobalCooldown_CheckSameSkill") ?? "(default)"} -> "
            + $"{c.FlyCast} {c.CastReuse} {c.CastRepeat}");
        Assert.That(c.CastReuse, Is.EqualTo(k.Float("SkillGlobalCooldown", 0.5f)));
        Assert.That(c.FlyCast, Is.EqualTo(k.Int("EnableSkillJumpDown", 0)));
        Assert.That(c.CastRepeat, Is.EqualTo(k.Int("SkillGlobalCooldown_CheckSameSkill", 0)));
    }
}
