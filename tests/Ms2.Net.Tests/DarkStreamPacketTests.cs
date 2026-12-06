using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The DarkStream packet (CSceneStateGame::OnDarkStream @0x141734ca0, scenestategame.cpp:8120, and UIDarkStreamResultDialog::ReadResultPacket @0x140f34ab0): the op on both profiles and the three modes.</summary>
public class DarkStreamPacketTests
{
    static ByteReader R(Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }

    static void Item(ByteWriter w, int id, int rank, int count)
    {
        w.WriteInt(id); w.WriteShort((short)rank); w.WriteInt(count);
        w.WriteByte(1); w.WriteByte(0); w.WriteByte(0); w.WriteByte(1);
    }

    [Test]
    public void TheOpIsTheClientsRecvOpOnBothProfiles()
    {
        Assert.That((ushort)Inbound.DarkStream, Is.EqualTo(0xC5));
        Assert.That(RcLane.Gms2Inbound(Inbound.DarkStream), Is.EqualTo((ushort)0xC7));
    }

    [Test]
    public void ModeZeroOpensAndReadsNothingMore()
    {
        var p = DarkStreamPacket.Read(R(w => { w.WriteByte(0); w.WriteInt(99); }));
        Assert.That(p, Is.EqualTo(new DarkStreamPacket(DarkStreamPacket.Open, 0, null)));
    }

    [Test]
    public void ModeOneSetsTheScore()
    {
        var p = DarkStreamPacket.Read(R(w => { w.WriteByte(1); w.WriteInt(-4); }));
        Assert.That((p.Mode, p.Score, p.Result), Is.EqualTo((DarkStreamPacket.SetScore, -4, (DarkStreamResult)null)));
    }

    [Test]
    public void ModeTwoReadsFiveNumbersAndAByteCountedItemList()
    {
        var p = DarkStreamPacket.Read(R(w =>
        {
            w.WriteByte(2);
            for (int i = 1; i <= 5; i++) w.WriteInt(i * 10);
            w.WriteByte(2);
            Item(w, 20000001, 3, 7);
            Item(w, 20000002, 0, 1);
        }));
        Assert.That(p.Mode, Is.EqualTo(DarkStreamPacket.ShowResult));
        var r = p.Result;
        Assert.That((r.Value0, r.Value1, r.Value2, r.Value3, r.Value4), Is.EqualTo((10, 20, 30, 40, 50)));
        Assert.That(r.Items, Is.EqualTo(new[]
        {
            new GuildStorageItem(20000001, 3, 7, true, false, false, true),
            new GuildStorageItem(20000002, 0, 1, true, false, false, true),
        }));
    }

    [Test]
    public void ModeTwoWithAnEmptyListHasNoItems()
    {
        var p = DarkStreamPacket.Read(R(w => { w.WriteByte(2); for (int i = 0; i < 5; i++) w.WriteInt(1); w.WriteByte(0); }));
        Assert.That(p.Result.Items, Is.Empty);
    }

    [Test]
    public void AShortItemListRunsOutOfBody()
    {
        // the count is a byte (ReadUInt8), not an int: an int count would read 5 numbers, then 0x00000002 and run past the items
        Assert.That(() => DarkStreamPacket.Read(R(w => { w.WriteByte(2); for (int i = 0; i < 5; i++) w.WriteInt(1); w.WriteByte(3); Item(w, 1, 0, 1); })), Throws.Exception);
    }

    [Test]
    public void AnotherModeReadsNothing()
    {
        var p = DarkStreamPacket.Read(R(w => { w.WriteByte(7); w.WriteInt(5); }));
        Assert.That(p, Is.EqualTo(new DarkStreamPacket(7, 0, null)));
    }
}
