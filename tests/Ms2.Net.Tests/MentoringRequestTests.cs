using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The Mentoring sends (SendOp::Mentor): the writers of commonfiles/mentor.cpp the mentoring dialogs and the game
/// menu use (uiinvitementoringdialog.cpp:150,266,424,453, uimentoringmenteeregisterpage.cpp:164, uimentoringmentorpage.cpp:371,
/// uimentoringrewardpage.cpp:154, uigamemenudialog.cpp:2094). The fork's reader takes the same bytes.</summary>
public class MentoringRequestTests {
    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }
    static byte[] Str(string s) { var w = new ByteWriter(); w.WriteUnicodeString(s); return w.Buffer.AsSpan(0, w.Length).ToArray(); }
    static byte[] Cat(params byte[][] parts) => parts.SelectMany(x => x).ToArray();
    static readonly byte[] Id9 = { 9, 0, 0, 0, 0, 0, 0, 0 };

    [Test]
    public void TheRequestsWriteTheirProtocolAndFields() {
        Assert.That(MentoringRequest.Reward().Op, Is.EqualTo(Outbound.Mentor));
        Assert.That(Bytes(MentoringRequest.Reward()), Is.EqualTo(new byte[] { 0 }), "ASMentoringRewardPage::OnReward: Encode1(0)");
        Assert.That(Bytes(MentoringRequest.MentorList()), Is.EqualTo(new byte[] { 2, 0, 0, 0, 0 }), "an empty MENTOR_LIST: protocol and a zero count");
        Assert.That(Bytes(MentoringRequest.AssignMentee()), Is.EqualTo(new byte[] { 4 }));
        Assert.That(Bytes(MentoringRequest.Invite(9, "Mochi")), Is.EqualTo(Cat(new byte[] { 5 }, Id9, Str("Mochi"))));
        Assert.That(Bytes(MentoringRequest.Accept(9)), Is.EqualTo(Cat(new byte[] { 6 }, Id9)));
        Assert.That(Bytes(MentoringRequest.Decline(9)), Is.EqualTo(Cat(new byte[] { 7 }, Id9)));
        Assert.That(Bytes(MentoringRequest.AssignMentor()), Is.EqualTo(new byte[] { 8 }));
        Assert.That(Bytes(MentoringRequest.Load()), Is.EqualTo(new byte[] { 9 }));
    }

    [Test]
    public void TheRequestsReadBackAsTheirInboundTwinsWhereOneExists() {
        // the invite, the accept and the decline are the layouts of the inbound modes 5, 6 and 7 (the same payload structs)
        var invite = MentoringPacket.Read(new ByteReader(Bytes(MentoringRequest.Invite(9, "Mochi"))));
        Assert.That((invite.Mode, invite.Id, invite.Name), Is.EqualTo(((byte) 5, 9L, "Mochi")));
        Assert.That(MentoringPacket.Read(new ByteReader(Bytes(MentoringRequest.Accept(9)))).Id, Is.EqualTo(9));
        Assert.That(MentoringPacket.Read(new ByteReader(Bytes(MentoringRequest.Decline(9)))).Id, Is.EqualTo(9));
        Assert.That(MentoringPacket.Read(new ByteReader(Bytes(MentoringRequest.MentorList()))).Entries, Is.Empty);
    }

    [Test]
    public void TheOpcodesAreTheClientsAndTheGms2s() {
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.Mentor), Is.EqualTo(0xA1), "SendOp::Mentor (commonfiles/opcodes.h:464)");
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.Mentor), Is.EqualTo(0xA2), "the upstream server's RecvOp.Mentor");
    }
}
