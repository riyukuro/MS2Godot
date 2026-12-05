using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The hold attack's tests (feature 0xae): StateHold::FUN_1417cce10, StateSkill::FUN_1417f0230, FUN_1417efbe0 and
/// FUN_1417f0070 (<see cref="HoldAttack"/>).</summary>
public class HoldAttackTests
{
    const int Thief = SkillCast.HoldAttackJobGroup;

    [Test]
    public void TheAttackInAHoldNeedsTheFeatureThePressAThiefAndAHostileNpc()
    {
        Assert.That(SkillCast.HoldAttackJobGroup, Is.EqualTo(0x46));
        Assert.That(HoldAttack.Feature, Is.EqualTo(0xae));
        Assert.That(HoldAttack.StartAllowed(true, true, Thief, true, 1, 0, true), Is.True, "an npc of team 0 for the own team 1");
        Assert.That(HoldAttack.StartAllowed(false, true, Thief, true, 1, 0, true), Is.False, "feature off");
        Assert.That(HoldAttack.StartAllowed(true, false, Thief, true, 1, 0, true), Is.False, "no press this frame");
        Assert.That(HoldAttack.StartAllowed(true, true, 10, true, 1, 0, true), Is.False, "a knight");
        Assert.That(HoldAttack.StartAllowed(true, true, Thief, false, 1, 0, true), Is.False, "the held actor gone");
        Assert.That(HoldAttack.StartAllowed(true, true, Thief, true, 1, 1, true), Is.False, "the own team");   // PCBase::vfunc_122
        Assert.That(HoldAttack.StartAllowed(true, true, Thief, true, 3, 2, true), Is.False, "team 2 is never attacked");
        Assert.That(HoldAttack.StartAllowed(true, true, Thief, true, 1, 0, false), Is.False, "not a CNpc (0x6200028)");
    }

    [Test]
    public void TheChainNeedsTheKeyHeldARunningRecordAndTheNpcNoTeamTest()
    {
        Assert.That(HoldAttack.ChainAllowed(true, true, Thief, true, true, true), Is.True);
        Assert.That(HoldAttack.ChainAllowed(true, false, Thief, true, true, true), Is.False, "the key let go");
        Assert.That(HoldAttack.ChainAllowed(false, true, Thief, true, true, true), Is.False, "feature off");
        Assert.That(HoldAttack.ChainAllowed(true, true, 80, true, true, true), Is.False, "not job group 0x46");
        Assert.That(HoldAttack.ChainAllowed(true, true, Thief, false, true, true), Is.False, "no running record");
        Assert.That(HoldAttack.ChainAllowed(true, true, Thief, true, false, true), Is.False, "the actor gone");
        Assert.That(HoldAttack.ChainAllowed(true, true, Thief, true, true, false), Is.False, "not a CNpc");
    }

    [Test]
    public void TheRecordCarriesTheActorAndNodeAndGoesBackToTheHold()
    {
        var r = HoldAttack.Attach(new CastRecord(), 4321, "Hold_Point00");
        Assert.That((r.AttachId, r.AttachNode, r.Attached), Is.EqualTo((4321, "Hold_Point00", true)));
        Assert.That(HoldAttack.Attach(new CastRecord(), 5, null).AttachNode, Is.EqualTo(""));
        Assert.That(HoldAttack.Attach(null, 5, "n"), Is.Null);
        Assert.That(HoldAttack.BackToHold(r, out int id, out string node), Is.True);
        Assert.That((id, node), Is.EqualTo((4321, "Hold_Point00")));
        Assert.That(HoldAttack.BackToHold(new CastRecord(), out id, out node), Is.False, "an unattached record: idle");
        Assert.That((id, node), Is.EqualTo((0, (string)null)));
        Assert.That(HoldAttack.BackToHold(null, out _, out _), Is.False);
    }

    [Test]
    public void TheCastStandsOnTheNodeOfALiveNpcElseFalls()
    {
        Assert.That(HoldAttack.Place(true, true, false), Is.EqualTo(HoldAttack.Placement.Placed));
        Assert.That(HoldAttack.Place(true, false, false), Is.EqualTo(HoldAttack.Placement.Fall), "the node gone");
        Assert.That(HoldAttack.Place(true, true, true), Is.EqualTo(HoldAttack.Placement.Fall), "the npc dead");
        Assert.That(HoldAttack.Place(false, true, false), Is.EqualTo(HoldAttack.Placement.Fall), "not a CNpc");
    }

    [Test]
    public void TheKeyPollStillRunsDuringAnAttachedCast()
    {
        // StateSkill::vfunc_8 polls the keys (FUN_1417eeb10(false)) before the chain (FUN_1417eeb10(true)) for every record:
        // another skill key during the hold attack becomes the next cast unless the queued hold attack overwrites it this frame
        Assert.That(HoldAttack.KeyPollRuns(false, false), Is.True, "nothing queued, the attack key up");
        Assert.That(HoldAttack.KeyPollRuns(false, true), Is.True, "nothing queued yet, the attack key held");
        Assert.That(HoldAttack.KeyPollRuns(true, false), Is.True, "a hold attack queued, the attack key let go");
        Assert.That(HoldAttack.KeyPollRuns(true, true), Is.False, "a hold attack queued and the chain still gives one");
    }
}
