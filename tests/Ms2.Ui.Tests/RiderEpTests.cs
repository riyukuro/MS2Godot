using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The EP the mount's dash and the move states test (PCBase::FUN_141670a00(10), statemanager.cpp:788) is stat 10's current value, not
/// the HUD gauge, which an EP ball and a state's consume move on their own; the HUD's copy is only the answer before the first Stat.
/// </summary>
public class RiderEpTests
{
    [Test]
    public void TheRidersEpIsTheStatsCurrentValueOnceTheTotalIsKnownAndTheHudsBefore()
    {
        Assert.That(RiderEp.Current(total: 100, current: 19, hud: 80), Is.EqualTo(19), "the stat, not the gauge");
        Assert.That(RiderEp.Current(total: 100, current: 0, hud: 80), Is.Zero, "an empty stat stays empty");
        Assert.That(RiderEp.Current(total: 0, current: 0, hud: 80), Is.EqualTo(80), "before the first Stat");
    }

    /// <summary>The live session's read (LiveSession.OwnStatEp): the own character after a decoded Stat packet's stat 10 row
    /// (PCInfo::ReadStats, a non-health stat's three i32), so the stat index and the block are the ones the packet fills.</summary>
    [Test]
    public void TheOwnCharactersDecodedStatTenIsTheRidersEp()
    {
        var me = new MyCharacter();
        Assert.That(RiderEp.Of(me, hud: 80), Is.EqualTo(80), "no Stat yet: the HUD's copy");
        var w = new ByteWriter();
        w.WriteInt(7); w.WriteByte(0); w.WriteByte(1);
        w.WriteByte(PlayerStat.Stamina); w.WriteInt(120); w.WriteInt(120); w.WriteInt(19);
        me.Apply(PlayerStat.Read(new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray())));
        Assert.That(RiderEp.Of(me, hud: 80), Is.EqualTo(19), "the stat's current value, not the gauge's 80");
    }
}
