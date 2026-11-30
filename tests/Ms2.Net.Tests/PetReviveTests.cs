using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>A pet's StateSummonRevive (statesummon.cpp:787-815): the state a pet's sync block enters and the Revival mode 3 send.</summary>
public class PetReviveTests
{
    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    [Test]
    public void TheRequestIsModeThreeAndThePetObjectIdOnTheRevivalOpcode()
    {
        var p = new PetRevivalRequest(0x01020304);
        Assert.That(p.Op, Is.EqualTo(Outbound.Revival));
        Assert.That(Bytes(p), Is.EqualTo(new byte[] { 3, 4, 3, 2, 1 }));
    }

    [Test]
    public void OnlyAPetEntersTheReviveState()
    {
        Assert.That(NpcStates.BlockEnters(0x30), Is.False, "a plain npc has no StateSummonRevive");
        Assert.That(NpcStates.BlockEntersPet(0x30, false), Is.True);
        Assert.That(NpcStates.BlockEntersPet(0x30, true), Is.False, "a stunned pet takes no state change but the four branches'");
        for (int s = 0; s < 256; s++)
            if (s != 0x30)
                foreach (bool stunned in new[] { false, true })
                    Assert.That(NpcStates.BlockEntersPet((byte)s, stunned), Is.EqualTo(NpcStates.BlockEnters((byte)s, stunned)), $"state 0x{s:x}");
    }

    [Test]
    public void TheTimerRunsOutThreeSecondsAfterTheEntryAndSendsOnlyForADeadOwnerWhoseRevivalIsOpen()
    {
        var s = new PetReviveState();
        Assert.That(s.Update(10_000, true, false), Is.False, "not entered");
        s.Enter(1000);
        Assert.That(s.Update(3999, true, false), Is.False, "2999 ms in");
        Assert.That(s.Update(4000, true, false), Is.True, "3000 ms in");
    }

    [Test]
    public void ARunOutTimerIsResetWhetherOrNotThePacketWentOut()
    {
        foreach (var (dead, blocked) in new[] { (false, false), (true, true), (false, true) })
        {
            var s = new PetReviveState();
            s.Enter(0);
            Assert.That(s.Update(3000, dead, blocked), Is.False, $"dead {dead} blocked {blocked}");
            Assert.That(s.Running, Is.False);
            Assert.That(s.Update(6000, true, false), Is.False, "Timer::Reset zeroes the period: it never runs out again");
        }
    }

    [Test]
    public void OneSendForEachEntryAndTheExitDisarmsTheTimer()
    {
        var s = new PetReviveState();
        s.Enter(0);
        Assert.That(s.Update(3000, true, false), Is.True);
        Assert.That(s.Update(6000, true, false), Is.False);
        Assert.That(s.Update(9000, true, false), Is.False);
        s.Enter(9000);
        s.Exit();
        Assert.That(s.Update(20_000, true, false), Is.False, "left before it ran out");
        s.Enter(20_000);
        Assert.That(s.Update(23_000, true, false), Is.True, "a new entry sends again");
    }
}
