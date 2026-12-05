using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// RequestReport: UIReportDialog::SendReport (@0x141ab9d70, uireportdialog.cpp). The expected bytes are written field by field
/// as the client writes them: name, text, kind (u8), flags (i32), then the kind's own fields.
/// </summary>
public class ReportRequestTests
{
    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }
    static byte[] Bytes(Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    [Test]
    public void OpcodeIsTheClientsAndTheGms2Shift()
    {
        Assert.That((ushort)Outbound.RequestReport, Is.EqualTo(0x52));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.RequestReport), Is.EqualTo((ushort)0x53));
    }

    [Test]
    public void CharacterWritesNameTextKindAndFlags()
    {
        var p = new ReportRequest(ReportKind.Character, "Bad", "spam", 5);
        Assert.That(Bytes(p), Is.EqualTo(Bytes(w => { w.WriteUnicodeString("Bad"); w.WriteUnicodeString("spam"); w.WriteByte(0); w.WriteInt(5); })));
    }

    [Test]
    public void EachKindAppendsItsOwnFields()
    {
        Assert.That(Bytes(new ReportRequest(ReportKind.Chatting, "A", "t", 1, Chat: "line")),
            Is.EqualTo(Bytes(w => { w.WriteUnicodeString("A"); w.WriteUnicodeString("t"); w.WriteByte(1); w.WriteInt(1); w.WriteUnicodeString("line"); })));
        Assert.That(Bytes(new ReportRequest(ReportKind.WallPoster, "A", "t", 2, Id: 99, Url: "u")),
            Is.EqualTo(Bytes(w => { w.WriteUnicodeString("A"); w.WriteUnicodeString("t"); w.WriteByte(2); w.WriteInt(2); w.WriteLong(99); w.WriteUnicodeString("u"); })));
        Assert.That(Bytes(new ReportRequest(ReportKind.DesignItem, "A", "t", 0x80, Id: 7)),
            Is.EqualTo(Bytes(w => { w.WriteUnicodeString("A"); w.WriteUnicodeString("t"); w.WriteByte(3); w.WriteInt(0x80); w.WriteLong(7); })));
        Assert.That(Bytes(new ReportRequest(ReportKind.RealEstate, "A", "t", 8, Id: 5, PageArg1: 1, PageArg2: 2)),
            Is.EqualTo(Bytes(w => { w.WriteUnicodeString("A"); w.WriteUnicodeString("t"); w.WriteByte(4); w.WriteInt(8); w.WriteLong(5); w.WriteInt(1); w.WriteInt(2); })));
        Assert.That(Bytes(new ReportRequest(ReportKind.Pet, "A", "t", 3, Pet: "Rex")),
            Is.EqualTo(Bytes(w => { w.WriteUnicodeString("A"); w.WriteUnicodeString("t"); w.WriteByte(7); w.WriteInt(3); w.WriteUnicodeString("Rex"); })));
    }
}
