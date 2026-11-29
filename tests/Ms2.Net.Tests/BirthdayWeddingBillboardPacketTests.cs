using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// The BirthdayCard packet (CSceneStateGame::OnBirthdayCard @0x14173c7a0, scenestategame.cpp:6683), its request (UIBirthdayCardDialog::SendBirthdayCard
/// @0x140bb9900) and the WeddingBillboard packet (UIWeddingBillboardDialog's raw handler and requests, uiweddingbillboarddialog.cpp). The bodies are built the
/// way the Maple2 fork's writers lay them out (BirthdayCardPacket.Set, WeddingBillboardPacket.Load with WeddingHall.WriteTo). The readers are new
/// (the old code dropped both opcodes before parsing), so these tests do not compile on the old code.
/// </summary>
public class BirthdayWeddingBillboardPacketTests
{
    static ByteReader Reader(Action<ByteWriter> write)
    {
        var w = new ByteWriter();
        write(w);
        return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray());
    }

    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    // WeddingHall.WriteTo of the fork: i64 id, i32 package, i32 hall, i64 time, bool public, i64 account, i64 character, two unicode names, five i64 zero, i32 coupon
    static void Hall(ByteWriter w, long id, int package, int hall, long time, bool pub, string groom, string bride)
    {
        w.WriteLong(id); w.WriteInt(package); w.WriteInt(hall); w.WriteLong(time); w.WriteBool(pub);
        w.WriteLong(11); w.WriteLong(22); w.WriteUnicodeString(groom); w.WriteUnicodeString(bride);
        for (int i = 0; i < 5; i++) w.WriteLong(0);
        w.WriteInt(0);
    }

    [Test]
    public void OpcodesMatchTheClientAndUpstreamTables()
    {
        // opcodes.h: RecvOp::BirthdayCard 0x111, RecvOp::WeddingBillboard 0x12A, SendOp::BirthdayCard 0xA6, SendOp::WeddingBillboard 0xBB;
        // GMS2: opcodes-kms2.tsv confirms recv BirthdayCard 0x113, send BirthdayCard 0xA7, send WeddingBillboard 0xBD (recv WeddingBillboard 0x12C is by-model only)
        Assert.That((ushort)Inbound.BirthdayCard, Is.EqualTo(0x111));
        Assert.That((ushort)Inbound.WeddingBillboard, Is.EqualTo(0x12A));
        Assert.That((ushort)Outbound.BirthdayCard, Is.EqualTo(0xA6));
        Assert.That((ushort)Outbound.WeddingBillboard, Is.EqualTo(0xBB));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.BirthdayCard), Is.EqualTo(0x113));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.BirthdayCard), Is.EqualTo(0xA7));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.WeddingBillboard), Is.EqualTo(0xBD));
        Assert.That(() => ProtocolProfile.Gms2.Number(Inbound.WeddingBillboard), Throws.TypeOf<KeyNotFoundException>());
    }

    [Test]
    public void TheBirthdayModeOneReads()
    {
        var m = (BirthdayCardMessage.Set)BirthdayCardMessage.Read(Reader(w => { w.WriteByte(1); w.WriteInt(0x01020304); w.WriteLong(1600000000L); }));
        Assert.That(m, Is.EqualTo(new BirthdayCardMessage.Set(0x01020304, 1600000000L)));
        // no other mode is acted on, nothing more is read
        Assert.That(BirthdayCardMessage.Read(Reader(w => { w.WriteByte(2); w.WriteInt(1); })), Is.EqualTo(new BirthdayCardMessage.Other(2)));
        // a longer mode 1 body is a protocol error
        Assert.That(() => BirthdayCardMessage.Read(Reader(w => { w.WriteByte(1); w.WriteInt(1); w.WriteLong(2); w.WriteByte(0); })), Throws.Exception);
    }

    [Test]
    public void TheBirthdayRequestWritesModeZero()
    {
        Assert.That(Bytes(new BirthdayCardRequest()), Is.EqualTo(new byte[] { 0 }));
    }

    [Test]
    public void TheBillboardListReads()
    {
        var m = (WeddingBillboardMessage.List)WeddingBillboardMessage.Read(Reader(w =>
        {
            w.WriteByte(4); w.WriteInt(2);
            w.WriteLong(900); Hall(w, 1, 5, 2, 1700000000L, true, "Groom", "Bride");
            w.WriteLong(901); Hall(w, 2, 6, 1, 1700003600L, false, "A", "B");
        }));
        Assert.That(m.Entries.Count, Is.EqualTo(2));
        Assert.That(m.Entries[0].WeddingSn, Is.EqualTo(900));
        Assert.That(m.Entries[0].Ticket.PackageId, Is.EqualTo(5));
        Assert.That(m.Entries[0].Ticket.HallId, Is.EqualTo(2));
        Assert.That(m.Entries[0].Ticket.Time, Is.EqualTo(1700000000L));
        Assert.That(m.Entries[0].Ticket.Public, Is.True);
        Assert.That(m.Entries[0].Ticket.Groom, Is.EqualTo("Groom"));
        Assert.That(m.Entries[0].Ticket.Bride, Is.EqualTo("Bride"));
        Assert.That(m.Entries[1].Ticket.Public, Is.False);
        // an empty list and a type the handler does not act on
        Assert.That(((WeddingBillboardMessage.List)WeddingBillboardMessage.Read(Reader(w => { w.WriteByte(4); w.WriteInt(0); }))).Entries, Is.Empty);
        Assert.That(WeddingBillboardMessage.Read(Reader(w => { w.WriteByte(3); w.WriteInt(7); })), Is.EqualTo(new WeddingBillboardMessage.Other(3)));
        // trailing bytes and an impossible count are protocol errors
        Assert.That(() => WeddingBillboardMessage.Read(Reader(w => { w.WriteByte(4); w.WriteInt(0); w.WriteByte(0); })), Throws.Exception);
        Assert.That(() => WeddingBillboardMessage.Read(Reader(w => { w.WriteByte(4); w.WriteInt(1000); })), Throws.Exception);
    }

    [Test]
    public void TheBillboardRequestWritesTypeFourAndZero()
    {
        Assert.That(Bytes(new WeddingBillboardRequest()), Is.EqualTo(new byte[] { 4, 0, 0, 0, 0 }));
    }

    [TestCase("gms2")]
    [TestCase("kms2")]
    public void EveryRecordedBirthdayCardPacketReadsToItsEnd(string set)
    {
        ushort op = (ushort)(set == "gms2" ? ProtocolProfile.Gms2.Number(Inbound.BirthdayCard) : (ushort)Inbound.BirthdayCard);
        var all = Gms2Sniffs.Inbound(set, op);
        foreach (var (file, data) in all) Assert.That(BirthdayCardMessage.Read(new ByteReader(data)), Is.TypeOf<BirthdayCardMessage.Set>(), file);
        TestContext.WriteLine($"{set}: {all.Count} BirthdayCard packets");
    }

    [Test]
    public void EveryRecordedKmsBillboardPacketReadsToItsEnd()
    {
        var all = Gms2Sniffs.Inbound("kms2", (ushort)Inbound.WeddingBillboard);
        foreach (var (file, data) in all) Assert.That(WeddingBillboardMessage.Read(new ByteReader(data)), Is.TypeOf<WeddingBillboardMessage.List>(), file);
        TestContext.WriteLine($"kms2: {all.Count} WeddingBillboard packets");
    }
}
