using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The server's mode 6 refusal of a state skill (OnSkillUseFailed, scenestategame.cpp:3440-3447) calls State::vfunc_7(1) of
/// the state it names when that is the current one (<see cref="SkillCast.RefusalEndsState"/>): StateMoveSkill's and
/// StateGlide's go to StateIdle, StateSummon's does nothing.
/// </summary>
public class CastStateRefusalTests
{
    [Test]
    public void ARefusedMoveSkillStateEndsAndASummonDoesNot()
    {
        Assert.That(SkillCast.RefusalEndsState(SkillCast.SwimDashState), Is.True, "StateSwimDash 0x1c");
        Assert.That(SkillCast.RefusalEndsState(SkillCast.ClimbState), Is.True, "StateClimb 0x1d");
        Assert.That(SkillCast.RefusalEndsState(SkillCast.GlideState), Is.True, "StateGlide 0x1e");
        Assert.That(SkillCast.RefusalEndsState(SkillCast.HoldState), Is.True, "StateHold 0x20");
        Assert.That(SkillCast.RefusalEndsState(SkillCast.SummonState), Is.False, "StateSummon 0x26: State's empty vfunc_7");
        Assert.That(SkillCast.RefusalEndsState(0x10), Is.False, "the skill state is the caller's");
        Assert.That(SkillCast.RefusalEndsState(1), Is.False, "StateIdle");
    }
}

/// <summary>Every state skill's action kind (FUN_1407e9bd0, the state UseStateSkill enters and the server's refusal names)
/// is a state whose refusal is known: a move skill state that goes to StateIdle, or the summon state.</summary>
[DataFixture]
public class CastStateRefusalDataTests
{
    [Test, GameData]
    public void EveryStateSkillsRefusalIsKnown()
    {
        var table = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en").Skills.Skills;
        var kinds = new SortedDictionary<int, int>();
        int other = 0;
        foreach (var s in table.Values)
        {
            int k = s.ActionKind;
            if (k == 0) continue;
            kinds[k] = kinds.GetValueOrDefault(k) + 1;
            if (!SkillCast.RefusalEndsState(k) && k != SkillCast.SummonState) other++;
        }
        TestContext.WriteLine($"{DataSets.Name}: state skills by kind: {string.Join(", ", kinds.Select(p => $"{p.Key:x}={p.Value}"))}; unknown {other}");
        Assert.That(kinds.Count, Is.GreaterThan(0));
        Assert.That(other, Is.Zero);
    }
}
