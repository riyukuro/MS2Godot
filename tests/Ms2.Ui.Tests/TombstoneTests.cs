using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The tombstone's states (CBreakableObject, breakableobject.cpp) and the Tombstone packet's hits (PC::FUN_14165d300).</summary>
public class TombstoneTests
{
    const string Prefix = "co_obj_brk_tomb_ani_";

    static Tombstone Make() => new(Prefix + "Regen_A", Prefix + "Damg_A", Prefix + "Idle_A", "Dead_A", n => n - 1);

    [Test]
    public void BarIsHiddenForAHostilePcAndInTheOtherCasesOfVfunc8()
    {
        // uihpbar.cpp:484: shown only for a dead PC that is no PvP opponent, with a tomb, the revival open and the camera near
        bool Hidden(bool dead = true, bool hostile = false, bool blocked = false, bool tomb = true, bool keep = true, bool anchor = true,
            float far = 100, float max = 400, bool groggy = false) => Tombstone.BarHidden(dead, hostile, blocked, tomb, keep, anchor, far, max, groggy);
        Assert.That(Hidden(), Is.False);
        Assert.That(Hidden(hostile: true), Is.True);
        Assert.That(Hidden(dead: false), Is.True);
        Assert.That(Hidden(blocked: true), Is.True);
        Assert.That(Hidden(tomb: false), Is.True);
        Assert.That(Hidden(keep: false), Is.True);
        Assert.That(Hidden(anchor: false), Is.True);
        Assert.That(Hidden(far: 400), Is.False);
        Assert.That(Hidden(far: 400.5f), Is.True);
        // the global client's groggy player is not dead, and its opponents see the tomb too (@gms uihpbar.cpp:611-618)
        Assert.That(Hidden(dead: false, groggy: true), Is.False);
        Assert.That(Hidden(hostile: true, groggy: true), Is.False);
        Assert.That(Hidden(dead: false, groggy: true, tomb: false), Is.True);
    }

    [TestCase(100, 107, 10_000, 7)]
    [TestCase(100, 130, 10_000, 10)]        // never more than the map's interval
    [TestCase(100, 101, 10_999, 1)]
    [TestCase(100, 100, 10_000, null)]      // the last second's text stays
    [TestCase(100, 90, 10_000, null)]
    [TestCase(100, 0, 10_000, null)]        // the state has not told its end
    [TestCase(100, 107, 999, null)]
    public void GroggySeconds(long now, long end, long interval, int? left) => Assert.That(Tombstone.GroggySeconds(now, end, interval), Is.EqualTo(left));

    [Test]
    public void SetupKeepsIdleWithoutTimer()
    {
        var t = Make();
        Assert.That(t.Initial, Is.EqualTo(Prefix + "Regen_A"));
        Assert.That(t.State, Is.EqualTo(Tombstone.Idle));
        Assert.That(t.Play, Is.Null);
        t.Update(1_000_000);
        Assert.That(t.State, Is.EqualTo(Tombstone.Idle));
        Assert.That(t.KeepFor(true), Is.True);
        Assert.That(t.KeepFor(false), Is.False);       // PC::vfunc_142: not breaking and the PC left StateDead
    }

    [Test]
    public void HitPlaysDamageThenIdle()
    {
        var t = Make();
        Assert.That(t.Apply(2, 5, 100), Is.EqualTo(2));
        Assert.That((t.State, t.Play, t.PlayForce), Is.EqualTo((Tombstone.Hit, Prefix + "Damg_A", true)));
        t.Played();
        t.Update(1099);
        Assert.That(t.State, Is.EqualTo(Tombstone.Hit));
        t.Update(1100);
        Assert.That((t.State, t.Play), Is.EqualTo((Tombstone.Idle, Prefix + "Idle_A")));
        Assert.That(t.Visible, Is.True);
    }

    [Test]
    public void TheEndOfTheDamageSequenceGoesToIdleBeforeTheTimer()
    {
        // EndOfSequence (breakableobject.cpp:570-575) runs FUN_140adf6e0: 6 goes to 2 and the timer is reset
        var t = Make();
        t.Apply(2, 5, 100);
        t.Played();
        t.EndOfSequence(433);
        Assert.That((t.State, t.Play, t.PlayForce), Is.EqualTo((Tombstone.Idle, Prefix + "Idle_A", true)));
        t.Played();
        t.Update(1100);
        Assert.That((t.State, t.Play), Is.EqualTo((Tombstone.Idle, (string)null)));
    }

    [Test]
    public void TheEndOfASequenceInTheOtherStates()
    {
        var t = Make();
        t.EndOfSequence(0);                              // idle (the regen InitialSequence ending): nothing
        Assert.That((t.State, t.Play, t.Finished), Is.EqualTo((Tombstone.Idle, (string)null, false)));
        t.SetState(Tombstone.Regen, 0, 0);
        t.Played();
        t.EndOfSequence(10);
        Assert.That((t.State, t.Play), Is.EqualTo((Tombstone.Idle, Prefix + "Idle_A")));
        t.Apply(0, 0, 20);                               // the revive entry ending finishes a breaking tomb (m_n184)
        t.Played();
        t.EndOfSequence(30);
        Assert.That(t.Finished, Is.True);
    }

    [Test]
    public void BreakHidesAndFinishes()
    {
        var t = Make();
        Assert.That(t.Apply(0, 0, 0), Is.Null);
        Assert.That((t.State, t.Play, t.PlayForce, t.Visible), Is.EqualTo((Tombstone.Break, "Dead_A", false, false)));
        Assert.That(t.KeepFor(false), Is.True);        // a breaking tomb outlives the revival
        t.Update(999);
        Assert.That(t.Finished, Is.False);
        t.Update(1000);
        Assert.That(t.Finished, Is.True);
        Assert.That(t.KeepFor(true), Is.False);
    }

    [Test]
    public void RegenGoesToIdle()
    {
        var t = Make();
        t.SetState(Tombstone.Regen, 500, 0);
        Assert.That(t.Play, Is.EqualTo(Prefix + "Regen_A"));
        t.Update(500);
        Assert.That(t.State, Is.EqualTo(Tombstone.Idle));
    }

    [Test]
    public void TheEntityAddStartsRegenForAPcSeenDyingElseIdle()
    {
        // PC::FUN_14165c970 (pc.cpp:2666-2674) -> vfunc_1's SetState (breakableobject.cpp:265): m_nFF4 ? 5 : 2, no delay
        var seen = Make();
        seen.Added(true, 0);
        Assert.That((seen.State, seen.Play, seen.PlayForce), Is.EqualTo((Tombstone.Regen, Prefix + "Regen_A", true)));
        seen.Played();
        seen.Update(1_000_000);
        Assert.That(seen.State, Is.EqualTo(Tombstone.Regen), "no timer: only the sequence's end leaves the regen");
        Assert.That(seen.CanBeHit, Is.False);
        seen.EndOfSequence(1_000_001);
        Assert.That((seen.State, seen.Play, seen.PlayForce), Is.EqualTo((Tombstone.Idle, Prefix + "Idle_A", true)));

        var unseen = Make();
        unseen.Added(false, 0);
        Assert.That((unseen.State, unseen.Play, unseen.PlayForce), Is.EqualTo((Tombstone.Idle, Prefix + "Idle_A", true)),
            "the idle, forced, over the initial regen entry");
        Assert.That(unseen.IdleSequence, Is.EqualTo(Prefix + "Idle_A"));
        unseen.Played();
        unseen.Update(1_000_000);
        Assert.That((unseen.State, unseen.Play), Is.EqualTo((Tombstone.Idle, (string)null)));
    }

    [Test]
    public void EmptyListsPlayNothing()
    {
        var t = new Tombstone(null, "", "idle", null);
        Assert.That(t.Initial, Is.EqualTo("idle"));
        t.Apply(1, 3, 0);
        Assert.That(t.Play, Is.Null);
        t.SetState(Tombstone.Hidden, 0, 0);
        Assert.That(t.Visible, Is.False);
    }

    [TestCase(0, 5, 0)]
    [TestCase(1, 5, 1)]
    [TestCase(4, 5, 4)]
    [TestCase(5, 5, null)]
    [TestCase(1, 3, 2)]       // ceil(5/3 x 1) = 2
    [TestCase(2, 3, 4)]       // ceil(3.33) = 4
    [TestCase(1, 0, null)]    // max(1, 0): ceil(5) = 5
    [TestCase(1, 10, 1)]      // ceil(0.5)
    public void GaugeStage(int hit, int max, int? stage) => Assert.That(Tombstone.GaugeStage(hit, max), Is.EqualTo(stage));
    /// <summary>FUN_14165d300 (pc.cpp:3464): a hit always plays FUN_140ade030's hit sound; a break only with a hitter, and the
    /// local player's break with a hitter then plays PlayEventVoice(4). The relation is 1 for the own tomb, else 3.</summary>
    [TestCase(3, 1, true, true, 1, false)]
    [TestCase(3, 0, false, true, 3, false)]
    [TestCase(0, 1, true, true, 1, true)]
    [TestCase(0, 1, false, true, 3, false)]
    [TestCase(0, 0, true, false, 1, false)]
    [TestCase(0, 0, false, false, 3, false)]
    public void ThePacketsSoundsFollowFun14165d300(int kind, int hitter, bool local, bool hitSound, int relation, bool voice) =>
        Assert.That(Tombstone.PacketSounds(kind, hitter, local), Is.EqualTo((hitSound, relation, voice)));

    /// <summary>FUN_140ade030's volume: VolumeMyPcToBreakableObject for relation 1 or 2, else VolumePcToBreakableObject;
    /// the Define 0.1 without the tables; the tables' "0.8f" and "0.3f" read through atof.</summary>
    [Test]
    public void TheHitVolumeIsTheBreakableObjectConstantOfTheRelation()
    {
        var c = new Ms2.Formats.World.ClientConstants(new Dictionary<string, string> { ["VolumeMyPcToBreakableObject"] = "0.8f", ["VolumePcToBreakableObject"] = "0.3f" });
        Assert.That((Tombstone.HitVolume(1, c), Tombstone.HitVolume(2, c), Tombstone.HitVolume(3, c), Tombstone.HitVolume(0, c)), Is.EqualTo((0.8f, 0.8f, 0.3f, 0.3f)));
        Assert.That((Tombstone.HitVolume(1, null), Tombstone.HitVolume(3, null)), Is.EqualTo((0.1f, 0.1f)));
    }

    static readonly TombGems.Attr Coffin = new("tomb_coffin_A01.kfm", "CH/Tomb/Eff_Tomb_coffin_A01_regen.xml",
        "CH/Tomb/Eff_Tomb_coffin_A01_idle.xml", "CH/Tomb/Eff_Tomb_coffin_A01_dmg.xml", "CH/Tomb/Eff_Tomb_coffin_A01_revive.xml");

    static List<string> Take(Tombstone t)
    {
        var list = t.Effects.ToList();
        t.EffectsTaken();
        return list;
    }

    [Test]
    public void GemTombTakesTheGemSequencesAndTheFlatsReviveList()
    {
        // FUN_140adf370 with spTomb (breakableobject.cpp:485-490), then FUN_140adf9d0's revive list (:607-611); FUN_140ae0c20 not run
        var t = Tombstone.ForGem(Prefix + "Idle_A", "Dead_A", Coffin, n => n - 1);
        Assert.That(t.Initial, Is.EqualTo(Prefix + "Idle_A"));
        Assert.That(t.IdleSequence, Is.EqualTo("Idle_A"));
        t.Added(true, 0);
        Assert.That((t.Play, t.PlayForce), Is.EqualTo(("Regen_A", true)));
        t.Played();
        t.SetState(Tombstone.Hit, 1000, 0);
        Assert.That(t.Play, Is.EqualTo("Damg_A"));
        t.SetState(Tombstone.Break, 1000, 0);
        Assert.That((t.Play, t.PlayForce), Is.EqualTo(("Dead_A", false)));     // not "Revive_A"
        t.SetState(Tombstone.Idle, 0, 0);
        Assert.That(t.Play, Is.EqualTo("Idle_A"));
    }

    [Test]
    public void GemTombStartsItsEffectsOnStateChangesOnly()
    {
        var t = Tombstone.ForGem(Prefix + "Idle_A", "Dead_A", Coffin, n => n - 1);
        Assert.That(t.Effects, Is.Empty);
        // vfunc_1 (breakableobject.cpp:252-257): the idle effect, then SetState(5): the regen effect (:278-286)
        t.Added(true, 0);
        Assert.That(Take(t), Is.EqualTo(new[] { Coffin.IdleEffect, Coffin.RegenEffect }));
        t.Update(10_000);
        Assert.That(t.Effects, Is.Empty);
        t.EndOfSequence(10_000);      // 5 -> 2: the idle state starts no effect (:294-304)
        Assert.That(t.State, Is.EqualTo(Tombstone.Idle));
        Assert.That(t.Effects, Is.Empty);
        t.Apply(1, 3, 20_000);        // 6: the damage effect (:306-317)
        Assert.That(Take(t), Is.EqualTo(new[] { Coffin.DmgEffect }));
        t.Update(21_000);
        Assert.That(t.Effects, Is.Empty);
        t.Apply(0, 0, 30_000);        // 3: the dead effect, the row's reviveEffect (:318-329, FUN_140adf370 :496)
        Assert.That(Take(t), Is.EqualTo(new[] { Coffin.ReviveEffect }));
        t.SetState(Tombstone.Hidden, 0, 31_000);
        Assert.That(t.Effects, Is.Empty);
    }

    [Test]
    public void SeenAliveGemTombStartsOnlyTheIdleEffect()
    {
        var t = Tombstone.ForGem(Prefix + "Idle_A", "Dead_A", Coffin);
        t.Added(false, 0);
        Assert.That(Take(t), Is.EqualTo(new[] { Coffin.IdleEffect }));
        Assert.That((t.Play, t.PlayForce), Is.EqualTo(("Idle_A", true)));
    }

    [Test]
    public void DarkAttributesAreTheRevivalBlockedOnes()
    {
        var dark = Coffin with { IdleEffect = "CH/Tomb/Eff_Tomb_coffin_A01_dark_idle.xml" };
        var gem = new TombGems.Gem(70500001, default, Coffin, dark);
        Assert.That(gem.For(false), Is.SameAs(Coffin));
        Assert.That(gem.For(true), Is.SameAs(dark));
    }

    [Test]
    public void GemWithoutRowHasTheGemSequencesButNoEffects()
    {
        // FUN_140adf370: spTomb set, GetData() null: the sequence names only; m_bTombEffects keeps reactionEffectXml out
        var t = Tombstone.ForGem(Prefix + "Idle_A", "Dead_A", null);
        t.Added(true, 0);
        Assert.That(t.Play, Is.EqualTo("Regen_A"));
        t.Apply(1, 1, 0);
        t.Apply(0, 0, 0);
        Assert.That(t.Effects, Is.Empty);
    }

    [Test]
    public void PlainTombStartsOnlyTheFlatsReactionEffect()
    {
        // FUN_140adf9d0 (breakableobject.cpp:612-618): without the gem's effects the dead effect is reactionEffectXml when set
        var plain = Make();
        plain.Added(true, 0);
        plain.Apply(1, 1, 0);
        plain.Apply(0, 0, 0);
        Assert.That(plain.Effects, Is.Empty);
        var withXml = new Tombstone(Prefix + "Regen_A", Prefix + "Damg_A", Prefix + "Idle_A", "Dead_A", n => n - 1, "x.xml");
        withXml.Added(true, 0);
        Assert.That(withXml.Effects, Is.Empty);
        withXml.Apply(0, 0, 0);
        Assert.That(Take(withXml), Is.EqualTo(new[] { "x.xml" }));
    }

    [TestCase("tomb_coffin_A01.kfm", "tomb_coffin_A01")]
    [TestCase("tomb_coffin_A01.kf", "tomb_coffin_A01")]
    [TestCase("ch/tomb/tomb_coffin_A01/tomb_coffin_A01.kfm", "tomb_coffin_A01")]
    [TestCase("ch\\tomb\\x.kfm", "x")]
    [TestCase("noext", "noext")]
    [TestCase("", "")]
    public void KfmNameIsTheFileNameWithoutExtension(string kfm, string name) =>
        Assert.That(TombGems.KfmName(kfm), Is.EqualTo(name));
}
