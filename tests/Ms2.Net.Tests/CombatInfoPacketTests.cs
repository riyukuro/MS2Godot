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
        Assert.That((ushort) Inbound.DpsStat, Is.EqualTo(0x86));
        Assert.That((ushort) Inbound.MyInfo, Is.EqualTo(0xAE));
        Assert.That((ushort) Inbound.PotentialAbility, Is.EqualTo(0xBE));
        Assert.That((ushort) Outbound.MyInfo, Is.EqualTo(0x3D));
        Assert.That((ushort) Outbound.DpsMode, Is.EqualTo(0x56));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.FindFields), Is.EqualTo(0x83));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.DpsStat), Is.EqualTo(0x88));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.MyInfo), Is.EqualTo(0xB0));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.PotentialAbility), Is.EqualTo(0xC0));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.MyInfo), Is.EqualTo(0x3E));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.DpsMode), Is.EqualTo(0x57));
    }

    /// <summary>FindFields: u32 count, then count u32 field ids.</summary>
    [Test] public void FindFieldsReadsTheCountedIds() {
        var r = new ByteReader(Of(w => { w.WriteInt(3); w.WriteInt(2000062); w.WriteInt(2000023); w.WriteInt(63000001); }));
        Assert.That(FindFields.Read(r).FieldIds, Is.EqualTo(new[] { 2000062, 2000023, 63000001 }));
        Assert.That(r.Available, Is.EqualTo(0));
        Assert.That(FindFields.Read(new ByteReader(Of(w => w.WriteInt(0)))).FieldIds, Is.Empty);
    }

    /// <summary>DpsStat: mode 0 flag + type + value, mode 1 three values, mode 2 kind + value.</summary>
    [Test] public void DpsStatReadsEachModesFields() {
        var r = new ByteReader(Of(w => { w.WriteByte(0); w.WriteByte(1); w.WriteInt(7); w.WriteInt(1234); }));
        Assert.That(DpsStat.Read(r), Is.EqualTo(new DpsStat(0, 1, 7, 1234, 0, 0)));
        r = new ByteReader(Of(w => { w.WriteByte(1); w.WriteInt(5); w.WriteInt(6); w.WriteInt(7); }));
        Assert.That(DpsStat.Read(r), Is.EqualTo(new DpsStat(1, 0, 0, 5, 6, 7)));
        r = new ByteReader(Of(w => { w.WriteByte(2); w.WriteByte(1); w.WriteInt(99); }));
        Assert.That(DpsStat.Read(r), Is.EqualTo(new DpsStat(2, 1, 0, 99, 0, 0)));
        Assert.That(r.Available, Is.EqualTo(0));
        Assert.That(new DpsStat(0, 0, 4, 1, 0, 0).Counted && new DpsStat(0, 0, 10, 1, 0, 0).Counted, Is.True);
        Assert.That(new DpsStat(0, 0, 5, 1, 0, 0).Counted || new DpsStat(2, 2, 0, 1, 0, 0).Counted, Is.False);
    }

    /// <summary>The meter's open / close: u8 1 / 0.</summary>
    [Test] public void DpsModeWritesTheOpenFlag() {
        Assert.That(Bytes(new DpsModeRequest(true)), Is.EqualTo(new byte[] { 1 }));
        Assert.That(Bytes(new DpsModeRequest(false)), Is.EqualTo(new byte[] { 0 }));
        Assert.That(new DpsModeRequest(true).Op, Is.EqualTo(Outbound.DpsMode));
    }

    /// <summary>MyInfo: i32 object id, motto; only for the own object the result and message follow.</summary>
    [Test] public void MyInfoReadsTheResultOnlyForTheOwnObject() {
        var other = new ByteReader(Of(w => { w.WriteInt(55); w.WriteUnicodeString("hi"); }));
        Assert.That(MyInfoNotice.Read(other, 10), Is.EqualTo(new MyInfoNotice(55, "hi", false, 0, "")));
        Assert.That(other.Available, Is.EqualTo(0));
        var own = new ByteReader(Of(w => { w.WriteInt(10); w.WriteUnicodeString("me"); w.WriteInt(1); w.WriteUnicodeString("no"); }));
        Assert.That(MyInfoNotice.Read(own, 10), Is.EqualTo(new MyInfoNotice(10, "me", true, 1, "no")));
        Assert.That(own.Available, Is.EqualTo(0));
    }

    /// <summary>The motto send: u8 0, the motto.</summary>
    [Test] public void MyInfoMottoWritesModeZeroAndTheMotto() {
        Assert.That(Bytes(new MyInfoMottoRequest("hello")), Is.EqualTo(Of(w => { w.WriteByte(0); w.WriteUnicodeString("hello"); })));
        Assert.That(new MyInfoMottoRequest("x").Op, Is.EqualTo(Outbound.MyInfo));
    }
}
