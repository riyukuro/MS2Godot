using Ms2.Net.Packets;
using Ms2.Net.Replay;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The own pc while riding: PCBase::vfunc_59 (@0x14166c800, pcbase.cpp:1098-1111) hands every state to the ridee when the pc
/// is in StateRide with m_spB10 set, and the ridee's ChangeState takes only the ids Ridee registers (ridee.cpp:365-374,
/// statemanager.cpp:295). The table covers every id the pc registers (pc.cpp:668-721), so every state the server (OnUserState),
/// a buff (the stun's 0x12), the hit reaction (0xd), the death (0xc), the revival (0x18) or a trigger (0x35) can give.
/// </summary>
public class OwnPcStateRidingTests
{
    /// <summary>The ids PC registers (pc.cpp:668-721), as MyCharacter.RegisteredStates.</summary>
    static readonly int[] PcIds =
    {
        1, 2, 3, 4, 5, 6, 7, 8, 9, 0xb, 0xc, 0xd, 0xe, 0xf, 0x10, 0x11, 0x12, 0x14, 0x15, 0x16, 0x18, 0x19, 0x1a, 0x1b, 0x1c,
        0x1d, 0x1e, 0x1f, 0x20, 0x21, 0x22, 0x25, 0x26, 0x28, 0x29, 0x2a, 0x2b, 0x2c, 0x2d, 0x2f, 0x35, 0x36, 0x37, 0x39, 0x3a,
        0x3b, 0x3c, 0x3d, 0x3e, 0x3f, 0x40, 0x45, 0x46, 0x47,
    };

    /// <summary>Ridee's RegisterState calls (ridee.cpp:365-374).</summary>
    static readonly int[] RideeIds = { 1, 2, 4, 5, 6, 0x10, 0x1b, 0x16, 0x35, 0x46 };

    [Test]
    public void TheRideeTakesOnlyTheStatesRideeRegisters()
    {
        var wrong = new List<string>();
        foreach (int id in PcIds.Append(0))
            if (RideeState.Takes(id) != (id == 0 || RideeIds.Contains(id))) wrong.Add($"0x{id:x}");
        Assert.That(wrong, Is.Empty);
        Assert.That(PcIds.Count(RideeState.Takes), Is.EqualTo(RideeIds.Length), "every ridee id is a pc id");
        Assert.That(RideeState.Takes(-1) || RideeState.Takes(256), Is.False);
        Assert.That(RemotePcStates.RideeStates, Is.EquivalentTo(RideeState.Ids), "the remote ridee's manager uses the same set");
    }

    /// <summary>rc-ridee item 5's list: the states the server or a buff gives a riding pc that its mount never takes, and the
    /// ones it does.</summary>
    [TestCase(8, false, TestName = "Ladder")]
    [TestCase(9, false, TestName = "Rope")]
    [TestCase(0x1d, false, TestName = "Climb")]
    [TestCase(0x14, false, TestName = "Dash")]
    [TestCase(0xc, false, TestName = "Dead")]
    [TestCase(0xd, false, TestName = "Hit")]
    [TestCase(0x12, false, TestName = "Stun")]
    [TestCase(0x1f, false, TestName = "FallDamage")]
    [TestCase(0x20, false, TestName = "Hold")]
    [TestCase(0x18, false, TestName = "Revival")]
    [TestCase(0xb, false, TestName = "Emotion")]
    [TestCase(0x28, false, TestName = "PvpWinLose")]
    [TestCase(0x3a, false, TestName = "CoupleEmotion")]
    [TestCase(0x21, false, TestName = "RideAgain")]
    [TestCase(1, true, TestName = "Idle")]
    [TestCase(2, true, TestName = "Walk")]
    [TestCase(4, true, TestName = "Land")]
    [TestCase(5, true, TestName = "Fall")]
    [TestCase(6, true, TestName = "Jump")]
    [TestCase(0x1b, true, TestName = "Swim")]
    [TestCase(0x35, true, TestName = "TriggerEmotion")]
    [TestCase(0x46, true, TestName = "TriggerFollowNpc")]
    public void TheMountsStateAfterTheRiderIsGivenOne(int asked, bool takes)
    {
        Assert.That(RideeState.Takes(asked), Is.EqualTo(takes));
        Assert.That(RideeState.After(2, asked), Is.EqualTo(takes ? asked : 2), "a refused state leaves the mount walking");
    }

    static MyCharacter Riding(bool riding, long hp = 500)
    {
        var me = new MyCharacter();
        var u = new FieldAddUser { ObjectId = 9, User = new UserBlock { Name = "a" } };
        u.Stats[0].Health = 500; u.Stats[2].Health = hp;
        me.Apply(u);
        me.RidesRidee = () => riding;
        return me;
    }

    /// <summary>Every state the server sends a riding pc (OnUserState, scenestategame.cpp:5758) goes to the ridee: the pc's own
    /// state stays StateRide, no state of its own is entered (so no own-state exit, no interaction leave), and the state id
    /// the gates read is 0x21. On foot the same ids enter as before.</summary>
    [Test]
    public void TheServersStateNeverChangesARidingPcsOwnState()
    {
        var entered = new List<string>();
        foreach (int id in PcIds)
        {
            var me = Riding(true);
            int raised = 0; me.StateEntered += _ => raised++;
            me.ApplyUserState(9, id);
            if (me.State != 0 || raised != 0 || OwnPcState.CurStateId(me.State, true, false, 2) != OwnPcState.StateRide) entered.Add($"0x{id:x}");
            var foot = Riding(false);
            foot.ApplyUserState(9, id);
            Assert.That(foot.State, Is.EqualTo(id), $"on foot 0x{id:x} enters");
        }
        Assert.That(entered, Is.Empty, "states the riding pc entered itself");
    }

    /// <summary>The stun buff's vfunc_59(0x12) (additionalcli_2.cpp:831) and PvP's 0x28 through EnterOwnState: riding, the
    /// ridee has neither.</summary>
    [Test]
    public void TheOwnStunAndPvpPoseGoToTheRidee()
    {
        Assert.That(Riding(true).EnterOwnState(0x12), Is.False);
        Assert.That(Riding(true).EnterOwnState(0x28), Is.False);
        Assert.That(Riding(false).EnterOwnState(0x12), Is.True);
    }

    /// <summary>A death while riding (a ride the server keeps on death): MyPC::vfunc_137 sets the dead flag and opens the
    /// revival, but its vfunc_59(0xc) goes to the ridee, which has no StateDead, so the pc stays in StateRide.</summary>
    [Test]
    public void ADeathWhileRidingSetsTheFlagButEntersNoState()
    {
        var me = Riding(true, hp: 0);      // the own FieldAddUser with no health sets the dead flag
        int died = 0; me.Died += () => died++;
        me.ApplyUserState(9, 12);
        Assert.That((me.Dead, me.State, died), Is.EqualTo((true, 0, 1)), "the revival opens; the pc stays in StateRide");
        var foot = Riding(false, hp: 0);
        foot.ApplyUserState(9, 12);
        Assert.That((foot.Dead, foot.State), Is.EqualTo((true, 0xc)), "on foot: the death state");
    }
}
