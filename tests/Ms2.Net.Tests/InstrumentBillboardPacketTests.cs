using System.Numerics;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// PlayInstrument (CInstrumentManager::OnPacket @0x140d061b0 and its senders), UgcItemTitle (CSceneStateGame::OnUgcItemTitle @0x14173b220) and the item
/// billboard (UIItemBillBoardDialog::OnBillboardPacket @0x140c32020, SendItemBillboard @0x140c33fd0). The readers and writers are new (the old code dropped
/// these opcodes before parsing), so these tests do not compile on the old code.
/// </summary>
public class InstrumentBillboardPacketTests
{
    static ByteReader Reader(Action<ByteWriter> write)
    {
        var w = new ByteWriter();
        write(w);
        return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray());
    }

    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    [Test]
    public void OpcodesMatchTheClientAndUpstreamTables()
    {
        // opcodes-kms2.tsv: recv PlayInstrument 0xc7/0xc9, recv UgcItemTitle 0xfd/0xff, recv 0x105/0x107, send PlayInstrument 0x74/0x75, send ItemBillboard 0x9e/0x9f
        Assert.That((ushort)Inbound.PlayInstrument, Is.EqualTo(0xC7));
        Assert.That((ushort)Inbound.UgcItemTitle, Is.EqualTo(0xFD));
        Assert.That((ushort)Inbound.PlayerHost, Is.EqualTo(0x105));
        Assert.That((ushort)Outbound.PlayInstrument, Is.EqualTo(0x74));
        Assert.That((ushort)Outbound.ItemBillboard, Is.EqualTo(0x9E));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.PlayInstrument), Is.EqualTo(0xC9));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.UgcItemTitle), Is.EqualTo(0xFF));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.PlayerHost), Is.EqualTo(0x107));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.PlayInstrument), Is.EqualTo(0x75));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.ItemBillboard), Is.EqualTo(0x9F));
    }

    [Test]
    public void ProgramAndNoteAndStop()
    {
        var program = InstrumentMessage.Read(Reader(w => { w.WriteByte(0); w.WriteInt(7); w.WriteInt(1234); w.WriteFloat(1); w.WriteFloat(2); w.WriteFloat(3); w.WriteInt(24); w.WriteInt(0); }));
        Assert.That(program, Is.EqualTo(new InstrumentMessage.Program(7, 1234, new Vector3(1, 2, 3), 24, 0)));
        var note = InstrumentMessage.Read(Reader(w => { w.WriteByte(1); w.WriteInt(7); w.WriteInt(1234); w.WriteInt(0x64453C90); }));
        Assert.That(note, Is.EqualTo(new InstrumentMessage.Note(7, 1234, 0x64453C90)));
        Assert.That(InstrumentMessage.Read(Reader(w => { w.WriteByte(2); w.WriteInt(7); w.WriteInt(1234); })), Is.EqualTo(new InstrumentMessage.Stop(7, 1234, false)));
        Assert.That(InstrumentMessage.Read(Reader(w => { w.WriteByte(4); w.WriteInt(7); w.WriteInt(1234); })), Is.EqualTo(new InstrumentMessage.Stop(7, 1234, true)));
    }

    [Test]
    public void ScoreStartCarriesAFileNameOrTheScoreText()
    {
        var file = (InstrumentMessage.ScoreStart)InstrumentMessage.Read(Reader(w =>
        {
            w.WriteByte(3); w.WriteByte(0); w.WriteInt(7); w.WriteInt(1234); w.WriteFloat(0); w.WriteFloat(0); w.WriteFloat(0);
            w.WriteInt(500); w.WriteInt(24); w.WriteInt(0); w.WriteBool(true); w.WriteUnicodeString("score.mml");
        }));
        Assert.That(file.Text, Is.EqualTo("score.mml"));
        Assert.That(file.StartTick, Is.EqualTo(500));
        Assert.That(file.Remote, Is.True);
        var text = (InstrumentMessage.ScoreStart)InstrumentMessage.Read(Reader(w =>
        {
            w.WriteByte(3); w.WriteByte(1); w.WriteInt(7); w.WriteInt(1234); w.WriteFloat(0); w.WriteFloat(0); w.WriteFloat(0);
            w.WriteInt(500); w.WriteInt(24); w.WriteInt(0); w.WriteBool(false); w.WriteString("t120 c d e");
        }));
        Assert.That(text.Kind, Is.EqualTo(1));
        Assert.That(text.Text, Is.EqualTo("t120 c d e"));
    }

    [Test]
    public void ScoreItemEnsembleAndComposeTypes()
    {
        Assert.That(InstrumentMessage.Read(Reader(w => w.WriteByte(6))), Is.TypeOf<InstrumentMessage.EnsembleCancelled>());
        var made = (InstrumentMessage.ScoreMade)InstrumentMessage.Read(Reader(w => { w.WriteByte(8); w.WriteLong(99); w.WriteBytes(new byte[] { 1, 2, 3 }); }));
        Assert.That(made.ItemUid, Is.EqualTo(99));
        Assert.That(made.ItemBody, Is.EqualTo(new byte[] { 1, 2, 3 }));
        Assert.That(InstrumentMessage.Read(Reader(w => { w.WriteByte(9); w.WriteLong(99); w.WriteInt(5); })), Is.EqualTo(new InstrumentMessage.ScoreValue(99, 5)));
        Assert.That(InstrumentMessage.Read(Reader(w => { w.WriteByte(10); w.WriteLong(99); w.WriteString("c d e"); })), Is.EqualTo(new InstrumentMessage.ScoreText(99, "c d e")));
        Assert.That(InstrumentMessage.Read(Reader(w => { w.WriteByte(14); w.WriteInt(1234); })), Is.EqualTo(new InstrumentMessage.ConcertFirework(1234)));
        Assert.That(InstrumentMessage.Read(Reader(w => { w.WriteByte(17); w.WriteByte(2); })), Is.EqualTo(new InstrumentMessage.ComposeResult(2)));
        Assert.That(InstrumentMessage.Read(Reader(w => w.WriteByte(12))), Is.EqualTo(new InstrumentMessage.Other(12)));
    }

    /// <summary>
    /// Type 8 (instrumentmanager.cpp:446-455): the bag item the uid names reads the rest of the packet (CItem::ReadFromStream), so the
    /// written score's title, writer, play time and category reach the item; an uid the bag does not hold reads nothing. The old code
    /// kept the body raw and never read it.
    /// </summary>
    [TestCase("kms")]
    [TestCase("gms2")]
    public void TheScoreMadeBodyIsReadIntoTheBagItem(string set)
    {
        var profile = set == "gms2" ? ProtocolProfile.Gms2 : ProtocolProfile.Kms2525;
        const int scoreId = 35200001;
        var old = ItemReader.ExtraOf;
        try
        {
            ItemReader.ExtraOf = id => id == scoreId ? ItemExtra.Music : ItemExtra.None;
            // the body without the music block, measured on zeros, and its tail after the block: transfer, socket, couple, binding
            var zeros = new ByteReader(new byte[600]);
            ItemReader.ReadBodyInto(zeros, new EquipItem { Id = 1 }, profile);
            int plain = zeros.Position;
            var tr = new ByteReader(new byte[64]); ItemReader.ReadTransfer(tr, new ItemTransfer());
            var so = new ByteReader(new byte[64]); ItemReader.ReadSocket(so);
            int tail = tr.Position + so.Position + 8 + 8 + 2;
            var body = new ByteWriter();
            body.WriteBytes(new byte[plain - tail]);
            body.WriteInt(42000); body.WriteInt(7); body.WriteUnicodeString("Song"); body.WriteUnicodeString("Me");
            body.WriteInt(0); body.WriteLong(0); body.WriteByte(0); body.WriteLong(0); body.WriteLong(0);
            body.WriteBytes(new byte[tail]);
            var made = (InstrumentMessage.ScoreMade)InstrumentMessage.Read(Reader(w => { w.WriteByte(8); w.WriteLong(99); w.WriteBytes(body.Buffer.AsSpan(0, body.Length).ToArray()); }));
            var held = new EquipItem { Id = scoreId, Uid = 99, HasMusic = true, Amount = 1 };
            var it = made.ReadItem(uid => uid == 99 ? held : null, profile);
            Assert.That((it.HasMusic, it.MusicTitle, it.MusicWriter, it.MusicDuration, it.MusicCategory), Is.EqualTo((true, "Song", "Me", 42000, 7)));
            Assert.That((it.Uid, it.Id), Is.EqualTo((99L, scoreId)));
            Assert.That(held.MusicWriter, Is.EqualTo(""), "the read makes a new record; the bag's own item changes only through the update");
            Assert.That(made.ReadItem(_ => null, profile), Is.Null, "an uid not in the bag reads nothing");
        }
        finally { ItemReader.ExtraOf = old; }
    }

    [Test]
    public void ATrailingByteIsRefused()
    {
        Assert.Throws<PacketLayoutException>(() => InstrumentMessage.Read(Reader(w => { w.WriteByte(2); w.WriteInt(7); w.WriteInt(1234); w.WriteByte(0); })));
    }

    [Test]
    public void RequestsLayEachModeOutLikeTheClient()
    {
        Assert.That(Bytes(PlayInstrumentRequest.Start(77)), Is.EqualTo(new byte[] { 0, 77, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.That(Bytes(PlayInstrumentRequest.Note(0x64453C90)), Is.EqualTo(new byte[] { 1, 0x90, 0x3C, 0x45, 0x64 }));
        Assert.That(Bytes(PlayInstrumentRequest.StopSolo()), Is.EqualTo(new byte[] { 2 }));
        Assert.That(Bytes(PlayInstrumentRequest.PlayScore(1, 2)), Is.EqualTo(new byte[] { 3, 1, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.That(Bytes(PlayInstrumentRequest.StopPerform()), Is.EqualTo(new byte[] { 4 }));
        Assert.That(Bytes(PlayInstrumentRequest.PlayEnsemble(1, 2)), Is.EqualTo(new byte[] { 5, 1, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.That(Bytes(PlayInstrumentRequest.StopEnsemble()), Is.EqualTo(new byte[] { 6 }));
        Assert.That(Bytes(PlayInstrumentRequest.Compose(new byte[] { 9, 8 })), Is.EqualTo(new byte[] { 8, 9, 8 }));
        Assert.That(Bytes(PlayInstrumentRequest.ScoreText(3)), Is.EqualTo(new byte[] { 10, 3, 0, 0, 0, 0, 0, 0, 0 }));
        foreach (byte mode in new byte[] { 0xb, 0xc, 0xd, 0xe })
            Assert.That(Bytes(PlayInstrumentRequest.Concert(mode)), Is.EqualTo(new[] { mode }));
        Assert.That(Bytes(PlayInstrumentRequest.ConcertEmotion(5)), Is.EqualTo(new byte[] { 0xf, 5, 0, 0, 0 }));
    }

    [Test]
    public void UgcItemTitleReadsUidValueAndTitle()
    {
        var m = UgcItemTitleMessage.Read(Reader(w => { w.WriteLong(0x1122334455); w.WriteInt(6); w.WriteUnicodeString("My hat"); }));
        Assert.That(m, Is.EqualTo(new UgcItemTitleMessage(0x1122334455, 6, "My hat")));
        Assert.Throws<PacketLayoutException>(() => UgcItemTitleMessage.Read(Reader(w => { w.WriteLong(1); w.WriteInt(1); w.WriteUnicodeString("a"); w.WriteByte(0); })));
    }

    [Test]
    public void BillboardInfoAndInstallResult()
    {
        var info = ItemBillboardMessage.Read(Reader(w =>
        {
            w.WriteByte(6);
            w.WriteLong(1); w.WriteLong(2); w.WriteUnicodeString("A"); w.WriteUnicodeString("B");
            w.WriteShort(3); w.WriteInt(4); w.WriteUnicodeString("Title"); w.WriteUnicodeString("Text");
            w.WriteBool(true); w.WriteLong(10); w.WriteLong(20); w.WriteLong(30);
        }));
        Assert.That(info, Is.EqualTo(new ItemBillboardMessage.Info(new BillboardInfo(1, 2, "A", "B", 3, 4, "Title", "Text", true, 10, 20, 30))));
        foreach (int result in new[] { 0, 2, 3, 1 })
            Assert.That(ItemBillboardMessage.Read(Reader(w => { w.WriteByte(7); w.WriteInt(result); })), Is.EqualTo(new ItemBillboardMessage.InstallResult(result)));
        // the red envelope notices (modes 0-5) are the scene state's, not the billboard dialog's
        Assert.That(ItemBillboardMessage.Read(Reader(w => { w.WriteByte(3); w.WriteInt(1); })), Is.EqualTo(new ItemBillboardMessage.Other(3)));
    }

    [Test]
    public void ItemBillboardRequests()
    {
        Assert.That(Bytes(ItemBillboardRequest.GmRemove(0x0102030405)), Is.EqualTo(new byte[] { 8, 5, 4, 3, 2, 1, 0, 0, 0 }));
        Assert.That(Bytes(ItemBillboardRequest.Envelope(258)), Is.EqualTo(new byte[] { 1, 2, 1, 0, 0 }));
    }
}
