using System.Collections.Generic;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// The home access packets: HomeInvite (OnHomeInvite @0x14173a990), RequestHome's answer (SendRequestHome @0x141740200),
/// PlayerHost (FUN_14173b5a0), HomeAction (OnHomeAction @0x141738b40), HomeBlock (HomeBlockManager::OnPacket and its
/// sends) and the password and summon cube requests, on both protocol profiles.
/// </summary>
public class HomeAccessPacketTests {
    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }
    static ByteReader R(Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }
    static byte[] B(Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    static void In(Inbound op, ushort kms, ushort gms) {
        Assert.That((ushort) op, Is.EqualTo(kms), op.ToString());
        Assert.That(ProtocolProfile.Kms2525.TryInbound(kms, out var k) ? k : default, Is.EqualTo(op), op.ToString());
        Assert.That(ProtocolProfile.Gms2.TryInbound(gms, out var g) ? g : default, Is.EqualTo(op), op.ToString());
    }

    static void Out(Outbound op, ushort kms, ushort gms) {
        Assert.That(ProtocolProfile.Kms2525.Number(op), Is.EqualTo(kms), op.ToString());
        Assert.That(ProtocolProfile.Gms2.Number(op), Is.EqualTo(gms), op.ToString());
    }

    [Test] public void TheOpsAreTheClientsOnBothProfiles() {
        In(Inbound.HomeAction, 0xEA, 0xEC);
        In(Inbound.HomeInvite, 0xF8, 0xFA);
        In(Inbound.PlayerHost, 0x105, 0x107);
        Assert.That(ProtocolProfile.Kms2525.Number(Inbound.HomeBlock), Is.EqualTo((ushort) 0x138));
        Assert.That(ProtocolProfile.Gms2.TryInbound(0x13A, out _), Is.False, "the GMS2 client has no handler past 0x131");
        Assert.Throws<KeyNotFoundException>(() => ProtocolProfile.Gms2.Number(Inbound.HomeBlock));
        Out(Outbound.HomeBlock, 0xC1, 0xC3);
        Out(Outbound.RequestHome, 0x51, 0x52);
    }

    [Test] public void HomeInviteRequestIsTheAccountIdThenTheName() {
        var p = HomeInvitePacket.Read(R(w => { w.WriteByte(2); w.WriteLong(0x1122334455L); w.WriteUnicodeString("Mira"); }));
        Assert.That(p, Is.EqualTo(new HomeInvitePacket.Request(0x1122334455L, "Mira")));
    }

    [Test] public void HomeInviteResultIsTheCodeThenTheName() {
        var p = HomeInvitePacket.Read(R(w => { w.WriteByte(0); w.WriteByte(5); w.WriteUnicodeString("Mira"); }));
        Assert.That(p, Is.EqualTo(new HomeInvitePacket.Result(5, "Mira")));
        Assert.That(HomeInvitePacket.Read(R(w => w.WriteByte(7))), Is.EqualTo(new HomeInvitePacket.Other(7)));
    }

    [Test] public void HomeInviteResultNoticesFollowTheClientTable() {
        Assert.That(HomeInvitePacket.ResultNotice(1), Is.EqualTo((0x880, true)));
        Assert.That(HomeInvitePacket.ResultNotice(3), Is.EqualTo((0x882, false)));
        Assert.That(HomeInvitePacket.ResultNotice(7), Is.EqualTo((0x886, false)));
        Assert.That(HomeInvitePacket.ResultNotice(9), Is.EqualTo((0x887, true)));
        Assert.That(HomeInvitePacket.ResultNotice(8), Is.EqualTo((0, false)));
        Assert.That(HomeInvitePacket.ResultNotice(0), Is.EqualTo((0, false)));
    }

    [Test] public void HomeInviteAnswerIsModeZeroNameAnswer() {
        var p = new HomeInviteAnswer("Mira", HomeInviteAnswer.TimedOut);
        Assert.That(p.Op, Is.EqualTo(Outbound.RequestHome));
        Assert.That(Bytes(p), Is.EqualTo(B(w => { w.WriteByte(0); w.WriteUnicodeString("Mira"); w.WriteByte(6); })));
        Assert.That((HomeInviteAnswer.Accept, HomeInviteAnswer.Decline, HomeInviteAnswer.Refused), Is.EqualTo(((byte) 1, (byte) 2, (byte) 5)));
    }

    [Test] public void PlayerHostEnvelopeOpenedReadsFiveIntsThenTheName() {
        var p = PlayerHostPacket.Read(R(w => { w.WriteByte(0); w.WriteInt(10); w.WriteInt(11); w.WriteInt(12); w.WriteInt(13); w.WriteInt(14); w.WriteUnicodeString("Mira"); }));
        Assert.That(p, Is.EqualTo(new PlayerHostPacket.EnvelopeOpened(10, 11, 12, 13, 14, "Mira")));
    }

    [Test] public void PlayerHostShareReadsTheRestOnlyWhenGot() {
        var got = PlayerHostPacket.Read(R(w => { w.WriteByte(2); w.WriteBool(true); w.WriteInt(1); w.WriteInt(2); w.WriteInt(3); w.WriteUnicodeString("A"); w.WriteUnicodeString("B"); }));
        Assert.That(got, Is.EqualTo(new PlayerHostPacket.EnvelopeShare(true, 1, 2, 3, "A", "B")));
        var r = R(w => { w.WriteByte(2); w.WriteBool(false); w.WriteInt(99); });
        Assert.That(PlayerHostPacket.Read(r), Is.EqualTo(new PlayerHostPacket.EnvelopeShare(false, 0, 0, 0, "", "")));
        Assert.That(r.Available, Is.EqualTo(4));
    }

    [Test] public void PlayerHostMassiveAndExtraReward() {
        Assert.That(PlayerHostPacket.Read(R(w => { w.WriteByte(3); w.WriteUnicodeString("A"); w.WriteInt(2000062); })),
            Is.EqualTo(new PlayerHostPacket.MassiveOpen("A", 2000062)));
        Assert.That(PlayerHostPacket.Read(R(w => { w.WriteByte(5); w.WriteInt(3); w.WriteInt(9); })),
            Is.EqualTo(new PlayerHostPacket.ExtraReward(true, 3, 9)));
        Assert.That(PlayerHostPacket.Read(R(w => { w.WriteByte(4); w.WriteInt(3); w.WriteInt(9); })),
            Is.EqualTo(new PlayerHostPacket.ExtraReward(false, 3, 9)));
        Assert.That(PlayerHostPacket.Read(R(w => w.WriteByte(1))), Is.EqualTo(new PlayerHostPacket.Other(1)));
    }

    [Test] public void HomeActionNoticeIsAStringIdText() {
        var p = (HomeActionPacket.Notice) HomeActionPacket.Read(R(w => { w.WriteByte(4); w.WriteBool(false); w.WriteInt(3); w.WriteUnicodeString("hi"); }));
        Assert.That((p.Text.Formatted, p.Text.Kind, p.Text.Text), Is.EqualTo((false, 3, "hi")));
    }

    [Test] public void HomeActionFormattedLineReadsIdFourStringsAndValue() {
        var p = HomeActionPacket.Read(R(w => {
            w.WriteByte(8); w.WriteByte(0); w.WriteInt(0x55);
            w.WriteUnicodeString("a"); w.WriteUnicodeString("b"); w.WriteUnicodeString("c"); w.WriteUnicodeString("d"); w.WriteInt(7);
        }));
        Assert.That(p, Is.EqualTo(new HomeActionPacket.FormattedLine(0x55, "a", "b", "c", "d", 7)));
        Assert.That(HomeActionPacket.Read(R(w => { w.WriteByte(8); w.WriteByte(1); })), Is.EqualTo(new HomeActionPacket.Other(8, 1)));
    }

    [Test] public void HomeActionChatLineReadsCharacterNameTypeText() {
        var p = (HomeActionPacket.ChatLine) HomeActionPacket.Read(R(w => {
            w.WriteByte(11); w.WriteLong(42); w.WriteUnicodeString("Mira"); w.WriteByte(2); w.WriteBool(false); w.WriteInt(0); w.WriteUnicodeString("yo");
        }));
        Assert.That((p.CharacterId, p.Name, p.Type, p.Text.Text), Is.EqualTo((42L, "Mira", (byte) 2, "yo")));
    }

    [Test] public void HomeActionCubeNoticeAndOtherKinds() {
        Assert.That(HomeActionPacket.Read(R(w => { w.WriteByte(12); w.WriteByte(0); w.WriteInt(5); w.WriteUnicodeString("t"); w.WriteByte(1); })),
            Is.EqualTo(new HomeActionPacket.CubeNotice(5, "t", 1)));
        Assert.That(HomeActionPacket.Read(R(w => { w.WriteByte(12); w.WriteByte(2); })), Is.EqualTo(new HomeActionPacket.Other(12, 2)));
        Assert.That(HomeActionPacket.Read(R(w => { w.WriteByte(14); w.WriteByte(3); })), Is.EqualTo(new HomeActionPacket.Other(14, 3)));
        Assert.That(HomeActionPacket.Read(R(w => w.WriteByte(7))), Is.EqualTo(new HomeActionPacket.Other(7, -1)));
        Assert.That(HomeActionPacket.Read(R(w => w.WriteByte(13))), Is.EqualTo(new HomeActionPacket.Other(13, -1)));
    }

    /// <summary>Kind 12 sub 1 opens the notice cube's edit window with its text and distance (FUN_140faf900); OnApply sends the
    /// same three fields back after u8 0xc, u8 1.</summary>
    [Test] public void HomeActionNoticeEditReadsAndTheApplyWrites() {
        Assert.That(HomeActionPacket.Read(R(w => { w.WriteByte(12); w.WriteByte(1); w.WriteInt(0x020304); w.WriteUnicodeString("Welcome"); w.WriteByte(3); })),
            Is.EqualTo(new HomeActionPacket.CubeNoticeEdit(0x020304, "Welcome", 3)));
        Assert.That(Bytes(new HomeActionCubeNoticeSet(0x020304, "Hi", 4)),
            Is.EqualTo(B(w => { w.WriteByte(0xc); w.WriteByte(1); w.WriteInt(0x020304); w.WriteUnicodeString("Hi"); w.WriteByte(4); })));
        Out(Outbound.HomeAction, 0x90, 0x91);   // upstream RecvOp.HomeAction 0x0091
    }

    /// <summary>Kind 6 sub 0 opens the portal window (ReadPortal): key, name, trigger, target type, target and the other portal
    /// names; OnApply sends u8 6, u8 0, key, name, trigger, target type and the target row id.</summary>
    [Test] public void HomeActionPortalSettingsReadAndTheApplyWrites() {
        var p = (HomeActionPacket.PortalSettings) HomeActionPacket.Read(R(w => {
            w.WriteByte(6); w.WriteByte(0); w.WriteInt(0x010203); w.WriteUnicodeString("Gate"); w.WriteByte(1); w.WriteByte(2);
            w.WriteUnicodeString("77"); w.WriteInt(2); w.WriteUnicodeString("B"); w.WriteUnicodeString("A");
        }));
        Assert.That((p.CubeKey, p.Name, p.Trigger, p.TargetType, p.Target), Is.EqualTo((0x010203, "Gate", (byte) 1, (byte) 2, "77")));
        Assert.That(p.Names, Is.EqualTo(new[] { "B", "A" }));
        Assert.That(HomeActionPacket.Read(R(w => { w.WriteByte(6); w.WriteByte(1); })), Is.EqualTo(new HomeActionPacket.Other(6, 1)));
        Assert.Throws<PacketLayoutException>(() => HomeActionPacket.Read(R(w => {
            w.WriteByte(6); w.WriteByte(0); w.WriteInt(1); w.WriteUnicodeString("Gate"); w.WriteByte(1); w.WriteByte(2);
            w.WriteUnicodeString("77"); w.WriteInt(1000); w.WriteUnicodeString("B");
        })), "a name count past the bytes left");
        Assert.That(Bytes(new HomeActionPortalSet(0x010203, "Gate", 1, 0, "A")),
            Is.EqualTo(B(w => { w.WriteByte(6); w.WriteByte(0); w.WriteInt(0x010203); w.WriteUnicodeString("Gate"); w.WriteByte(1); w.WriteByte(0); w.WriteUnicodeString("A"); })));
    }

    /// <summary>Kind 10 is the UGC OX quiz: the one reader hands its body to the OX quiz's stage reader.</summary>
    [Test] public void HomeActionKindTenIsTheOxQuiz() {
        Assert.That(HomeActionPacket.Read(R(w => { w.WriteByte(10); w.WriteByte(0xe); w.WriteLong(55); w.WriteByte(2); w.WriteByte(3); w.WriteLong(1000); w.WriteLong(250); })),
            Is.EqualTo(new HomeActionPacket.UgcOx(new UgcOxStage(0xe, 55, 2, 3, 1000, 250))));
        Assert.That(HomeActionPacket.Read(R(w => { w.WriteByte(10); w.WriteByte(3); })),
            Is.EqualTo(new HomeActionPacket.UgcOx(new HomeActionOther(10, 3))), "a sub type the OX reader does not take");
    }

    internal static void WriteBlockEntry(ByteWriter w, long id, long account, long character, string name, string memo) {
        w.WriteLong(id); w.WriteLong(account); w.WriteLong(character); w.WriteUnicodeString(name);
        w.WriteShort(55); w.WriteInt(10); w.WriteInt(100); w.WriteUnicodeString("p.png"); w.WriteUnicodeString(memo);
    }

    [Test] public void HomeBlockListReadsEachHomeBlockInfo() {
        var p = (HomeBlockPacket.List) HomeBlockPacket.Read(R(w => {
            w.WriteByte(4); w.WriteInt(2);
            WriteBlockEntry(w, 9, 90, 900, "B", "m2");
            WriteBlockEntry(w, 3, 30, 300, "A", "m1");
        }));
        Assert.That(p.Mode, Is.EqualTo(4));
        Assert.That(p.Entries, Has.Length.EqualTo(2));
        Assert.That(p.Entries[1], Is.EqualTo(new HomeBlockEntry(3, 30, 300, "A", 55, 10, 100, "p.png", "m1")));
    }

    [Test] public void HomeBlockAddRemoveMemoResult() {
        Assert.That(HomeBlockPacket.Read(R(w => { w.WriteByte(2); WriteBlockEntry(w, 3, 30, 300, "A", ""); })),
            Is.EqualTo(new HomeBlockPacket.Added(new HomeBlockEntry(3, 30, 300, "A", 55, 10, 100, "p.png", ""))));
        Assert.That(HomeBlockPacket.Read(R(w => { w.WriteByte(3); w.WriteLong(3); })), Is.EqualTo(new HomeBlockPacket.Removed(3)));
        Assert.That(HomeBlockPacket.Read(R(w => { w.WriteByte(5); w.WriteLong(3); w.WriteUnicodeString("x"); })), Is.EqualTo(new HomeBlockPacket.MemoChanged(3, "x")));
        Assert.That(HomeBlockPacket.Read(R(w => { w.WriteByte(6); w.WriteInt(4); })), Is.EqualTo(new HomeBlockPacket.Result(4)));
        var other = HomeBlockPacket.Read(R(w => w.WriteByte(9)));
        Assert.That((other, other.Mode), Is.EqualTo(((HomeBlockPacket) new HomeBlockPacket.Other(9), (byte) 9)));
    }

    [Test] public void HomeBlockRequestsWriteTheMemoExceptOnRemove() {
        Assert.That(HomeBlockRequest.Add(7, "m").Op, Is.EqualTo(Outbound.HomeBlock));
        Assert.That(Bytes(HomeBlockRequest.Add(7, "m")), Is.EqualTo(B(w => { w.WriteByte(2); w.WriteLong(7); w.WriteUnicodeString("m"); })));
        Assert.That(Bytes(HomeBlockRequest.Remove(7)), Is.EqualTo(B(w => { w.WriteByte(3); w.WriteLong(7); })));
        Assert.That(Bytes(HomeBlockRequest.EditMemo(7, "n")), Is.EqualTo(B(w => { w.WriteByte(5); w.WriteLong(7); w.WriteUnicodeString("n"); })));
    }

    [Test] public void PasswordAndSummonCubeRequests() {
        Assert.That(Bytes(new HomePasswordRequest(1, "123456")), Is.EqualTo(B(w => { w.WriteByte(0x18); w.WriteByte(1); w.WriteUnicodeString("123456"); })));
        Assert.That(new HomePasswordCloseRequest("c1").Op, Is.EqualTo(Outbound.FunctionCube));
        Assert.That(Bytes(new HomePasswordCloseRequest("c1")), Is.EqualTo(B(w => { w.WriteByte(7); w.WriteUnicodeString("c1"); })));
        Assert.That(Bytes(new HomeSummonRequest("c1", "Mira")), Is.EqualTo(B(w => { w.WriteByte(0x1e); w.WriteUnicodeString("c1"); w.WriteUnicodeString("Mira"); })));
    }

    /// <summary>GMS2's password dialog close (@0x140a08f80) writes mode 6 (0x140a08fc8); KMS keeps 7.</summary>
    [Test] public void TheGms2PasswordCloseIsModeSix() {
        var p = new HomePasswordCloseRequest("c1");
        Assert.That(Wire(p, ProtocolProfile.Gms2), Is.EqualTo(B(x => { x.WriteByte(6); x.WriteUnicodeString("c1"); })));
        Assert.That(Wire(p, ProtocolProfile.Kms2525), Is.EqualTo(B(x => { x.WriteByte(7); x.WriteUnicodeString("c1"); })));
    }

    /// <summary>The bytes the transport writes for the profile (TcpTransport: a profile-aware packet writes its profile's shape).</summary>
    static byte[] Wire(IOutPacket p, ProtocolProfile profile) {
        var w = new ByteWriter();
        if (p is IProfileOutPacket pp) pp.Write(w, profile); else p.Write(w);
        return w.Buffer.AsSpan(0, w.Length).ToArray();
    }
}
