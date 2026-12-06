using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The roulette dialog's packets (UIRouletteDialog, uirewardnotify.cpp): the talk action RouletteDialog sends BonusGame 0 and an atoi
/// (uitalkcinematic.cpp:1133), the last spin's end sends BonusGame 3 (vfunc_28), and RecvOp::BonusGame mode 1 and 2 (OnRoulettePacket @0x141ac5e70)
/// carry the twelve slots and the spins. The opcode was not known to the client's tables before.</summary>
public class RoulettePacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());
    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    [Test] public void TheRequestsAreBonusGameModesZeroAndThree() {
        Assert.That(Bytes(new BonusGameRequest(BonusGameRequest.LoadCommand, 7)), Is.EqualTo(new byte[] { 0, 7, 0, 0, 0 }));
        Assert.That(Bytes(new BonusGameRequest(BonusGameRequest.EndCommand)), Is.EqualTo(new byte[] { 3 }));
        Assert.That(new BonusGameRequest(BonusGameRequest.LoadCommand, 1).Op, Is.EqualTo(Outbound.BonusGame));
        Assert.That(new BonusGameRequest(BonusGameRequest.EndCommand).Op, Is.EqualTo(Outbound.BonusGame));
    }

    [Test] public void TheOpcodesAreTheClientsOnKmsAndShiftedByTwoAndOneOnGms2() {
        Assert.That(ProtocolProfile.Kms2525.Number(Inbound.BonusGame), Is.EqualTo(0x7C));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.BonusGame), Is.EqualTo(0x7E));
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.BonusGame), Is.EqualTo(0x43));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.BonusGame), Is.EqualTo(0x44));
    }

    [Test] public void ModeOneCarriesTheFlagTheTwelveSlotsAndTheValue() {
        var w = new ByteWriter(); w.WriteByte(1); w.WriteByte(1); w.WriteInt(12);
        for (int i = 0; i < 12; i++) { w.WriteInt(20300001 + i); w.WriteByte((byte) (i % 3)); w.WriteInt(i + 1); }
        w.WriteInt(99);
        var r = Reader(w);
        var m = RouletteMessage.Read(r);
        Assert.That((m.Mode, m.Flag, m.Extra), Is.EqualTo(((byte) 1, (byte) 1, 99)));
        Assert.That(m.Items, Has.Count.EqualTo(12));
        Assert.That(m.Items[5], Is.EqualTo(new RouletteItem(20300006, 2, 6)));
        r.ExpectEnd("roulette open");
    }

    [Test] public void ModeTwoCarriesTheSpinsWithTheRarityAsAShort() {
        var w = new ByteWriter(); w.WriteByte(2); w.WriteInt(2);
        w.WriteInt(4); w.WriteInt(20300005); w.WriteInt(3); w.WriteShort(1);
        w.WriteInt(11); w.WriteInt(20300012); w.WriteInt(1); w.WriteShort(5);
        var r = Reader(w);
        var m = RouletteMessage.Read(r);
        Assert.That(m.Mode, Is.EqualTo((byte) 2));
        Assert.That(m.Spins, Is.EqualTo(new[] { new RouletteSpin(4, 20300005, 3, 1), new RouletteSpin(11, 20300012, 1, 5) }));
        r.ExpectEnd("roulette spin");
    }

    [Test] public void OtherModesAreLeftAlone() {
        var w = new ByteWriter(); w.WriteByte(3);
        Assert.That(RouletteMessage.Read(Reader(w)), Is.Null);
    }
}
