using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>CGameRule::m_transferItemBound (FUN_140a6a0d0) as the game event list sets it (GameEventManagerCli Add, Remove,
/// Update and Clear with GameEventTransferItemBound's OnStart = m_d0 and vfunc_6 = !m_d0).</summary>
public class TransferItemBoundRuleTests
{
    static GameEventMessage Events(byte kind, params TransferItemBoundEvent[] e) =>
        new(kind, Array.Empty<ShutdownInteractObjectEvent>(), Array.Empty<int>(), false) { TransferItemBoundEvents = e };

    static GameEventMessage Removed(params int[] ids) =>
        new(2, Array.Empty<ShutdownInteractObjectEvent>(), ids, false);

    [Test]
    public void TheLastStartOrEndWritesTheFlag()
    {
        var r = new TransferItemBoundRule();
        Assert.That(r.Bound, Is.False, "false at construction");
        r.Apply(Events(0, new TransferItemBoundEvent(5, true)));
        Assert.That(r.Bound, Is.True, "OnStart writes m_d0");
        r.Apply(Events(1, new TransferItemBoundEvent(5, false)));
        Assert.That(r.Bound, Is.True, "an id already held is not started again");
        r.Apply(Removed(99));
        Assert.That(r.Bound, Is.True, "an id not held: nothing");
        r.Apply(Events(3, new TransferItemBoundEvent(5, false)));
        Assert.That(r.Bound, Is.False, "an update ends the held event and starts the new one");
        r.Apply(Removed(5));
        Assert.That(r.Bound, Is.True, "vfunc_6 writes !m_d0");
    }

    [Test]
    public void ANewGameSceneEndsEveryEvent()
    {
        var r = new TransferItemBoundRule();
        r.Apply(Events(0, new TransferItemBoundEvent(8, true)));
        r.Clear();
        Assert.That(r.Bound, Is.False, "Clear runs the held event's vfunc_6");
        r.Apply(Removed(8));
        Assert.That(r.Bound, Is.False, "nothing is held after Clear");
    }
}
