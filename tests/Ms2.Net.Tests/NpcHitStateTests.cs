using Ms2.Net.Packets;
using Ms2.Net.Replay;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// <see cref="NpcHitState"/> as StateHitNPC (statehit.cpp:251-345) runs it, and the hit block's tail
/// (CNpc::ApplySyncBlock, unit_14108e1e0_npcactorandvibrate.cpp:1014-1023).
/// </summary>
public class NpcHitStateTests
{
    static byte[] Tail(float delay, float push, float lift, bool down)
    {
        var b = new byte[NpcHitData.Size];
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(b, delay);
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(4), push);
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(8), lift);
        b[12] = (byte)(down ? 1 : 0);
        return b;
    }

    [Test] public void TheHitBlockTailIsStayPushLiftDown()
    {
        var s = new NpcSync { State = 0xd, Tail = Tail(0.1f, 0.5f, 100f, true) };
        Assert.That(s.HitData, Is.EqualTo(new NpcHitData(0.1f, 0.5f, 100f, true)));
        Assert.That(new NpcSync { State = 1, Tail = Tail(0.1f, 0.5f, 100f, true) }.HitData, Is.Null, "another state's tail");
        Assert.That(new NpcSync { State = 0xd, Tail = new byte[12] }.HitData, Is.Null, "a short tail");
    }

    [Test] public void TheLiftArcPeaksHalfwayAndLandsAtThePushEnd()
    {
        var h = new NpcHitState();
        h.Enter(new NpcHitData(0.1f, 0.5f, 100f, false), 10f, 50f);
        Assert.That(h.Height(10f), Is.EqualTo(50f).Within(1e-3), "the entry");
        Assert.That(h.Height(10.25f), Is.EqualTo(150f).Within(1e-2), "4 Lift f (1 - f) at f 0.5 is the lift");
        Assert.That(h.Height(10.125f), Is.EqualTo(50f + 75f).Within(1e-2), "f 0.25");
        Assert.That(h.Height(10.5f), Is.EqualTo(50f), "the push end");
        Assert.That(h.Height(11f), Is.EqualTo(50f), "after it the entry height");
    }

    [Test] public void NoPushTimeKeepsTheEntryHeight()
    {
        var h = new NpcHitState();
        h.Enter(new NpcHitData(0f, 0f, 100f, false), 10f, 50f);
        Assert.That(h.Height(10f), Is.EqualTo(50f));
        Assert.That(float.IsFinite(h.Height(10f)), Is.True);
    }

    [Test] public void TheStateEndsAtTheLaterOfTheSequenceEndAndThePushPlusTheStay()
    {
        var h = new NpcHitState();
        h.Enter(new NpcHitData(0.1f, 0.5f, 100f, false), 10f, 0f);
        Assert.That(h.Update(10.7f), Is.EqualTo(NpcHitState.Step.Hold), "no end before the sequence ended");
        Assert.That(h.OnSequenceEnd(false), Is.False, "a sequence end before the push end sets the end time");
        Assert.That(h.EndTime, Is.EqualTo(10.6f).Within(1e-4));
        Assert.That(h.Update(10.59f), Is.EqualTo(NpcHitState.Step.Hold));
        Assert.That(h.Update(10.6f), Is.EqualTo(NpcHitState.Step.Idle));

        h.Enter(new NpcHitData(0.1f, 0.5f, 0f, false), 10f, 0f);
        Assert.That(h.OnSequenceEnd(false), Is.False);
        Assert.That(h.Update(11.2f), Is.EqualTo(NpcHitState.Step.Idle), "a sequence that ends after the push and the stay ends it at once");
    }

    [Test] public void ADownHitGetsUpWithDamgCThenIdles()
    {
        var h = new NpcHitState();
        h.Enter(new NpcHitData(0.1f, 0.5f, 0f, true), 10f, 0f);
        h.OnSequenceEnd(false);
        Assert.That(h.Update(10.6f), Is.EqualTo(NpcHitState.Step.GetUp));
        Assert.That(h.Update(10.7f), Is.EqualTo(NpcHitState.Step.GetUp), "a plain play each frame");
        Assert.That(h.OnSequenceEnd(true), Is.True, "Damg_C's end goes to idle");
    }

    [Test] public void ABlockWithoutFieldsEndsAtTheSequenceEndAtGameTimeZero()
    {
        var h = new NpcHitState();
        h.Enter(null, 0f, 30f);
        Assert.That(h.Height(0.2f), Is.EqualTo(30f), "a block without fields keeps the npc's height");
        Assert.That(h.OnSequenceEnd(false), Is.True, "no push end and no stay");
    }

    [Test] public void AnEntryAnewRestartsTheArcFromTheHeightItHas()
    {
        var h = new NpcHitState();
        h.Enter(new NpcHitData(0f, 0.5f, 100f, false), 10f, 0f);
        float mid = h.Height(10.25f);
        h.OnSequenceEnd(false);
        h.Enter(new NpcHitData(0f, 0.5f, 100f, false), 10.25f, mid);
        Assert.That(h.EndTime, Is.EqualTo(0f), "the end time is cleared");
        Assert.That(h.Height(10.75f), Is.EqualTo(mid), "lands at the height of the second entry");
    }
}
