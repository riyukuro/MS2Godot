using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// AdditionalCliList's stun (m_motion.m_nStun, IsStunned @0x1409709d0, additionalcli_2.cpp:549): FUN_1409713b0 (:829) keeps the
/// stun of the effect that enters StateStun, and only the next sum of a changed list (Update :450-451, ResetSums :1160) clears it.
/// </summary>
public class BuffStunLatchTests
{
    static readonly AdditionalLevelData Stun = new() { Level = 1, Stun = 1 };
    static readonly AdditionalLevelData Plain = new() { Level = 1 };
    static AdditionalLevelData Level(uint id, ushort level) => id switch { 1 => Stun, 2 => Plain, _ => null };

    static BuffPacket Add(int key, uint id, byte enabled = 1) =>
        new(BuffPacket.Add, 5, key, 7, 0, new BuffState(0, 1000, id, 1, 1, enabled), 0);
    static BuffPacket Modify(int key, uint id, byte enabled) =>
        new(BuffPacket.Modify, 5, key, 7, BuffPacket.ModifyState, new BuffState(0, 2000, id, 1, 1, enabled), null);

    /// <summary>One frame of the list for the own PC: the sum, then the stun entry when the owner's checks pass.</summary>
    static void Frame(AdditionalBuffList list, bool mayEnter = true)
    {
        list.SumIfDirty();
        if (mayEnter && list.StunEntry(true) is { } s) list.LatchStun(s.Stun);
    }

    [Test]
    public void TheStunStaysUntilTheListChanges()
    {
        var list = new AdditionalBuffList(Level);
        list.Add(Add(1, 1));
        Assert.That(list.IsStunned, Is.False, "nothing entered yet");
        Frame(list);
        Assert.That(list.IsStunned, Is.True);

        // the owner's checks fail (FUN_1409713b0 returns before its loop): the kept stun stays
        Frame(list, mayEnter: false);
        Assert.That(list.IsStunned, Is.True, "m_nStun is cleared only by a sum");

        // another effect's change sums again; the stun effect enters again the same frame
        list.Add(Add(2, 2));
        Frame(list, mayEnter: false);
        Assert.That(list.IsStunned, Is.False, "the sum cleared it and nothing entered");
        Frame(list);
        Assert.That(list.IsStunned, Is.True);

        list.Remove(1, 7);
        Assert.That(list.IsStunned, Is.True, "until the next Update");
        Frame(list);
        Assert.That(list.IsStunned, Is.False, "the removal's sum");
    }

    [Test]
    public void ADisabledStunEffectStunsNot()
    {
        var list = new AdditionalBuffList(Level);
        list.Add(Add(1, 1, enabled: 0));
        Frame(list);
        Assert.That(list.IsStunned, Is.False);
        list.Modify(Modify(1, 1, enabled: 1));
        Frame(list);
        Assert.That(list.IsStunned, Is.True);
        list.Modify(Modify(1, 1, enabled: 0));
        Frame(list);
        Assert.That(list.IsStunned, Is.False, "DecodeModifyPacket's SetDirty (:305)");
    }

    [Test]
    public void ClearingTheListOrLeavingTheFieldClearsTheStun()
    {
        var list = new AdditionalBuffList(Level);
        list.Add(Add(1, 1));
        Frame(list);
        list.ClearAll();
        Frame(list);
        Assert.That(list.IsStunned, Is.False, "ClearAll's SetDirty (:471)");

        list.Add(Add(1, 1));
        Frame(list);
        list.ForgetEffects();
        Assert.That(list.IsStunned, Is.False, "the next field's list is new (ResetSums in its ctor, :178)");
    }
}
