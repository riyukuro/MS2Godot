using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The alliance quest dialog's requests (UIAllianceQuestDialog, unit_140bf60f0_uialliancequestdialog.cpp): NpcTalk modes 8 and 9,
/// Quest modes 0x21, 0x22 and 0x23.</summary>
public class AllianceQuestRequestTests {
    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    // :296-308: u8 8, i32 quest, i16 2 (complete) or 0 (start)
    [Test] public void AcceptIsNpcTalkMode8WithTheQuestAndKind() {
        var p = new NpcTalkAllianceQuestRequest(70200001, 2);
        Assert.That(p.Op, Is.EqualTo(Outbound.NpcTalk));
        Assert.That(Bytes(p), Is.EqualTo(new byte[] { 8, 0xC1, 0x2A, 0x2F, 0x04, 2, 0 }));
        Assert.That(Bytes(new NpcTalkAllianceQuestRequest(70200001, 0)), Is.EqualTo(new byte[] { 8, 0xC1, 0x2A, 0x2F, 0x04, 0, 0 }));
    }

    // :329-331: u8 9
    [Test] public void TalkIsNpcTalkMode9() {
        var p = new NpcTalkAllianceRequest();
        Assert.That(p.Op, Is.EqualTo(Outbound.NpcTalk));
        Assert.That(Bytes(p), Is.EqualTo(new byte[] { 9 }));
    }

    // :710-713, :685-687, :697-699
    [Test] public void TicketAcceptAllAndCompleteAllAreQuestModes0x21To0x23() {
        var t = new QuestAllianceTicketRequest(70200001);
        Assert.That(t.Op, Is.EqualTo(Outbound.Quest));
        Assert.That(Bytes(t), Is.EqualTo(new byte[] { 0x21, 0xC1, 0x2A, 0x2F, 0x04 }));
        Assert.That(new QuestAllianceAcceptAllRequest().Op, Is.EqualTo(Outbound.Quest));
        Assert.That(Bytes(new QuestAllianceAcceptAllRequest()), Is.EqualTo(new byte[] { 0x22 }));
        Assert.That(new QuestAllianceCompleteAllRequest().Op, Is.EqualTo(Outbound.Quest));
        Assert.That(Bytes(new QuestAllianceCompleteAllRequest()), Is.EqualTo(new byte[] { 0x23 }));
    }
}
