using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The nest pet's states (StateIdleSpawnObject / StateInterActionSpawnObject, statenurturing.cpp:425-590).</summary>
public class NurturingPetStatesTests
{
    sealed class Rig
    {
        public readonly NurturingPetStates S = new();
        public readonly List<string> Log = new();
        public bool Gated;
        public long Time = 1000;
        public Rig()
        {
            S.Anim = a => Log.Add("anim " + NurturingPetStates.AnimName(a));
            S.Balloon = a => Log.Add("balloon " + NurturingPetStates.AnimName(a));
            S.Gate = () => Gated;
            S.Now = () => Time;
        }
        public List<string> Take() { var l = Log.ToList(); Log.Clear(); return l; }
    }

    [Test]
    public void PlacedThenModelReady_FullThenGrowThenFull()
    {
        var r = new Rig { Gated = true };
        // vfunc_9: vfunc_59(1, NULL, 0, 0): the idle's enter turns 0xa2 to full
        r.S.Change(NurturingPetStates.Idle);
        Assert.That(r.Take(), Is.EqualTo(new[] { "anim Full_A", "balloon Full_A" }));
        Assert.That(r.S.Sub, Is.EqualTo(NurturingPetStates.SubFull));
        // vfunc_12: vfunc_59(1, NULL, 0xa8, 0): same state, the sub only (vfunc_25 → vfunc_2), grow plays
        r.S.Change(NurturingPetStates.Idle, NurturingPetStates.SubGrow);
        Assert.That(r.Take(), Is.EqualTo(new[] { "anim Grow_A", "balloon Grow_A" }));
        // the first update's balloon is the sub's (none for grow); grow stays while gated
        r.S.Update();
        Assert.That(r.Take(), Is.Empty);
        // EndOfSequence → 0xa2, then the update shows the idle balloon only after 60 s and turns full
        r.S.EndOfSequence();
        Assert.That(r.S.Sub, Is.EqualTo(NurturingPetStates.SubIdle));
        r.S.Update();
        Assert.That(r.Take(), Is.EqualTo(new[] { "anim Full_A", "balloon Full_A" }));
    }

    [Test]
    public void BalloonEverySixtySeconds()
    {
        var r = new Rig { Gated = true };
        r.S.Change(NurturingPetStates.Idle);
        r.Take();
        r.S.Update();
        Assert.That(r.Take(), Is.EqualTo(new[] { "balloon Full_A" }), "the first check fires at once (m_nLast 0)");
        r.Time += 59999;
        r.S.Update();
        Assert.That(r.Take(), Is.Empty);
        r.Time += 1;
        r.S.Update();
        Assert.That(r.Take(), Is.EqualTo(new[] { "balloon Full_A" }));
    }

    [Test]
    public void NotGated_GrowTurnsFullAtTheNextUpdate()
    {
        var r = new Rig();
        r.S.Change(NurturingPetStates.Idle);
        r.S.Change(NurturingPetStates.Idle, NurturingPetStates.SubGrow);
        r.Take();
        r.S.Update();
        Assert.That(r.Take(), Is.EqualTo(new[] { "anim Full_A", "balloon Full_A" }));
    }

    [Test]
    public void Interaction_PlaysOnEnter_BalloonOnExit_IdleBackToFull()
    {
        var r = new Rig { Gated = true };
        r.S.Change(NurturingPetStates.Idle);
        r.Take();
        // the PC's StateNurturing enter: vfunc_59(0x19, 0, sub, 0)
        r.S.Change(NurturingPetStates.Interaction, NurturingPetStates.SubEat);
        Assert.That(r.Take(), Is.EqualTo(new[] { "anim Eat_A" }));
        r.S.Update();
        Assert.That(r.Take(), Is.Empty, "the interaction has no update");
        // its exit: vfunc_59(1, 0, 0xa2, 0): the eat balloon, then the idle's enter (gated, 0xa2) is full
        r.S.Change(NurturingPetStates.Idle, NurturingPetStates.SubIdle);
        Assert.That(r.Take(), Is.EqualTo(new[] { "balloon Eat_A", "anim Full_A", "balloon Full_A" }));
        r.S.Change(NurturingPetStates.Interaction, NurturingPetStates.SubPlay);
        r.S.Change(NurturingPetStates.Idle, NurturingPetStates.SubIdle);
        Assert.That(r.Take(), Is.EqualTo(new[] { "anim Play_A", "balloon Play_A", "anim Full_A", "balloon Full_A" }));
        r.S.Change(NurturingPetStates.Interaction, NurturingPetStates.SubGift);
        Assert.That(r.Take(), Is.EqualTo(new[] { "anim Gift_A" }));
    }

    [Test]
    public void UnknownStateChangesNothing()
    {
        var r = new Rig();
        r.S.Change(0x40, NurturingPetStates.SubGrow);
        Assert.That(r.S.State, Is.EqualTo(0));
        Assert.That(r.Take(), Is.Empty);
    }

    [Test]
    public void AnimNames() =>
        Assert.That(new[] { 0x5a, 0x62, 99, 100, 0x65, 0x66, 0x67, 0x61 }.Select(NurturingPetStates.AnimName),
            Is.EqualTo(new[] { "Idle_A", "Grow_A", "Full_A", "Gift_A", "Play_A", "Hungry_A", "Eat_A", null }));
}
