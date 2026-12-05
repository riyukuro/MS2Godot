using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

// Inbound FindFields (KMS 0x81, GMS2 0x83), DpsStat (0x86, 0x88), MyInfo (0xAE, 0xB0), PotentialAbility (0xBE, 0xC0);
// outbound MyInfo (0x3D, 0x3E) and DpsMode (0x56, 0x57). Neither sniff set holds a recording of any of them.
[DataFixture]
public class CombatInfoPacketTests {
    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }
    static byte[] Of(System.Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    [Test] public void TheOpcodesAreTheClientsOnBothProfiles() {
        Assert.That((ushort) Inbound.FindFields, Is.EqualTo(0x81));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.FindFields), Is.EqualTo(0x83));
    }

    /// <summary>FindFields: u32 count, then count u32 field ids.</summary>
    [Test] public void FindFieldsReadsTheCountedIds() {
        var r = new ByteReader(Of(w => { w.WriteInt(3); w.WriteInt(2000062); w.WriteInt(2000023); w.WriteInt(63000001); }));
        Assert.That(FindFields.Read(r).FieldIds, Is.EqualTo(new[] { 2000062, 2000023, 63000001 }));
        Assert.That(r.Available, Is.EqualTo(0));
        Assert.That(FindFields.Read(new ByteReader(Of(w => w.WriteInt(0)))).FieldIds, Is.Empty);
    }

}
