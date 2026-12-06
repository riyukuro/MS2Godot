using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The uploads the game server takes first (CUgcManager, ugcmanager_4.cpp): SendUGCMode1 (@0x141883170) and
/// SendUGCMode3 (@0x1418832a0) with CUgcUpload::Write (@0x140893780), and the answers OnUgc reads, mode 2
/// (OnUploadAccepted @0x14188dd70) and mode 4 (CheckUploadResponse @0x14188e0d0). The answer bytes are those the server
/// fork's UgcPacket.Upload and UpdatePath write.</summary>
public class UgcUploadPacketTests
{
    static string Hex(IOutPacket p)
    {
        var w = new ByteWriter();
        p.Write(w);
        Assert.That(p.Op, Is.EqualTo(Outbound.Ugc));
        return Convert.ToHexString(w.Buffer.AsSpan(0, w.Length));
    }

    static ByteReader Reader(string hex) => new(Convert.FromHexString(hex));

    // u8 kind 6, i16 2; user: i32 1, i64 account 0x64, i64 character 0xc8, "" and ""; upload: i64 uid, name, u8 type, u8 0xff, path
    const string GuildHead = "06" + "0200" + "01000000" + "6400000000000000" + "C800000000000000" + "0000" + "0000";

    [Test]
    public void UgcOpcodesMatchBothTables()
    {
        // SendOp / RecvOp Ugc (commonfiles/opcodes.h): 0x38 and 0x6B; GMS2 0x39 and 0x6D
        Assert.That(((ushort)Outbound.Ugc, (ushort)Inbound.Ugc), Is.EqualTo(((ushort)0x38, (ushort)0x6B)));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.Ugc), Is.EqualTo((ushort)0x39));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.Ugc), Is.EqualTo((ushort)0x6D));
    }

    [Test]
    public void GuildMarkUploadWritesTheHeadThenTheGuildId()
    {
        var head = new UgcUploadHead(6, 1, 0x64, 0xc8, 0, "", 1, "");
        Assert.That(Hex(new UgcUploadRequest(0, head, 0x1234)), Is.EqualTo(
            "01" + "0000000000000000" + GuildHead + "0000000000000000" + "0000" + "01" + "FF" + "0000" + "3412000000000000"));
    }

    [Test]
    public void ConfirmWritesTheHeadWithTheUidAndPath()
    {
        var head = new UgcUploadHead(6, 1, 0x64, 0xc8, 0x2a, "42", 1, "p");
        Assert.That(Hex(new UgcConfirmRequest(head)), Is.EqualTo(
            "03" + GuildHead + "2A00000000000000" + "0200" + "34003200" + "01" + "FF" + "0100" + "7000"));
    }

    [Test]
    public void ModeTwoReadsTheKindUidAndName()
    {
        // UgcPacket.Upload: u8 2, u8 type 6, i64 id 0x2a, unicode "42"
        var r = Reader("02" + "06" + "2A00000000000000" + "0200" + "34003200");
        var m = UgcMessage.Read(r) as UgcUploadAccepted;
        Assert.That(m, Is.Not.Null);
        Assert.That((m.Kind, m.Uid, m.Name), Is.EqualTo(((byte)6, 0x2aL, "42")));
        Assert.That(r.Available, Is.EqualTo(0));
    }

    [Test]
    public void ModeFourReadsTheKindUidAndPath()
    {
        // UgcPacket.UpdatePath: u8 4, u8 type 6, i64 id 0x2a, unicode path "a/b"
        var r = Reader("04" + "06" + "2A00000000000000" + "0300" + "61002F006200");
        var m = UgcMessage.Read(r) as UgcUploadPath;
        Assert.That(m, Is.Not.Null);
        Assert.That((m.Kind, m.Uid, m.Path), Is.EqualTo(((byte)6, 0x2aL, "a/b")));
        Assert.That(r.Available, Is.EqualTo(0));
    }
}
