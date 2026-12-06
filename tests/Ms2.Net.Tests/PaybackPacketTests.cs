using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The Payback packet (PaybackManagerClient::OnPaybackPacket @0x140a8afb0, networkservice.cpp:717; the writers' layout is
/// packetserializers.cpp:1065) and the FinishPayback game event the payback window needs held.</summary>
public class PaybackPacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    [Test] public void TheNumbersFollowTheProfiles() {
        Assert.That(ProtocolProfile.Kms2525.Number(Inbound.Payback), Is.EqualTo(0x12D));
        Assert.That(ProtocolProfile.Kms2525.Is(0x12D, Inbound.Payback), Is.True);
        // opcodes-kms2.tsv: recv 0x12d -> 0x12f Payback (confirmed, +2); GMS2 0x12D is HideAndSeek
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.Payback), Is.EqualTo(0x12F));
        Assert.That(ProtocolProfile.Gms2.Is(0x12D, Inbound.Payback), Is.False);
    }

    [Test] public void KindZeroKeepsTheLevelAndTheMerat() {
        var w = new ByteWriter();
        w.WriteByte(0); w.WriteInt(12); w.WriteInt(unchecked((int) 4000000000u));
        var r = Reader(w);
        var m = PaybackMessage.Read(r);
        r.ExpectEnd("payback");
        Assert.That(m, Is.EqualTo(new PaybackStatus(12, 4000000000u)));
    }

    [Test] public void KindOneReadsTheProductList() {
        var w = new ByteWriter();
        w.WriteByte(1); w.WriteInt(2);
        MeretMarketAllModesTests.Product(w, false, true, id: 140500130);
        MeretMarketAllModesTests.Product(w, false, true, id: 140500131);
        var r = Reader(w);
        var m = (PaybackProducts) PaybackMessage.Read(r);
        r.ExpectEnd("payback");
        Assert.That(m.List.Select(p => p.Premium.Id), Is.EqualTo(new[] { 140500130, 140500131 }));
    }

    [Test] public void AnotherKindReadsNothingMore() {
        var w = new ByteWriter();
        w.WriteByte(7);
        var r = Reader(w);
        Assert.That(PaybackMessage.Read(r), Is.EqualTo(new PaybackOther(7)));
        r.ExpectEnd("payback");
    }

    [Test] public void TheFinishPaybackEventKeepsItsId() {
        var w = new ByteWriter();
        w.WriteByte(0); w.WriteInt(1);                  // kind 0, one event
        w.WriteUnicodeString("FinishPayback");
        w.WriteInt(77);
        var r = Reader(w);
        var m = GameEventMessage.Read(r);
        Assert.That(m.Truncated, Is.False);
        Assert.That(m.EventContexts, Is.EqualTo(new object[] { new FinishPaybackEvent(77) }));
    }
}
