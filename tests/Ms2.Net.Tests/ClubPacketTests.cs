using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// Club (KMS 0xF6, GMS2 0xF8): CClubClientManager::OnClub (clubcli.cpp:792, @0x140b158c0), 28 receive modes, and its eight sends
/// (SendOp::Club 0x95). The fixtures are written field by field as the client reads them (clubcommon.cpp: CClub::Read,
/// CClubMember::Read, CClubMemberProxy::Read, Club::PacketInvite); the Maple2 fork's ClubPacket writers produce the same
/// layouts for the modes it sends.
/// </summary>
public class ClubPacketTests {
    static ByteReader R(Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }
    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }
    static byte[] Bytes(Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    static void Proxy(ByteWriter w, long account, long character, string name) {
        w.WriteLong(account); w.WriteLong(character); w.WriteUnicodeString(name); w.WriteByte(1);
        w.WriteInt(10); w.WriteInt(11); w.WriteShort(60); w.WriteInt(2000062); w.WriteShort(3); w.WriteUnicodeString("pic");
        w.WriteInt(1); w.WriteInt(2); w.WriteInt(3); w.WriteLong(4); w.WriteInt(5); w.WriteInt(6); w.WriteInt(7);
    }
    static void Member(ByteWriter w, long clubId, long account, long character, string name, bool online) {
        w.WriteByte(2); w.WriteLong(clubId); Proxy(w, account, character, name);
        w.WriteLong(1000 + character); w.WriteLong(2000 + character); w.WriteBool(!online);
    }
    static void Club(ByteWriter w, long id, string name, byte state, params (long Account, long Character, string Name)[] members) {
        w.WriteLong(id); w.WriteUnicodeString(name);
        w.WriteLong(members[0].Account); w.WriteLong(members[0].Character); w.WriteUnicodeString(members[0].Name);
        w.WriteLong(555); w.WriteByte(state); w.WriteInt(7); w.WriteInt(8); w.WriteLong(999);
        w.WriteByte((byte) members.Length);
        foreach (var m in members) Member(w, id, m.Account, m.Character, m.Name, true);
    }
    static ClubPacket Read(byte mode, Action<ByteWriter> body) => ClubPacket.Read(R(w => { w.WriteByte(mode); body(w); }));
    static void Invite(ByteWriter w, long id) { w.WriteLong(id); w.WriteUnicodeString("Club"); w.WriteUnicodeString("Lead"); w.WriteUnicodeString("Guest"); }

    [Test] public void OpcodesAreTheClientsAndTheGms2Shift() {
        Assert.That((ushort) Inbound.Club, Is.EqualTo(0xF6));
        Assert.That((ushort) Outbound.Club, Is.EqualTo(0x95));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.Club), Is.EqualTo(0xF8));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.Club), Is.EqualTo(0x96));
    }

    [Test] public void ClubRecordHoldsItsMembers() {
        var p = Read(0, w => Club(w, 77, "Club", 1, (10, 100, "Lead"), (11, 101, "Mate")));
        var c = p.Club;
        Assert.That((c.Id, c.Name, c.LeaderAccountId, c.LeaderCharacterId, c.LeaderName, c.CreationTime, c.State, c.BuffId, c.BuffLevel, c.NameChangeAvailableTime),
            Is.EqualTo((77L, "Club", 10L, 100L, "Lead", 555L, 1, 7, 8, 999L)));
        Assert.That(c.Members.Select(m => m.Info.Name), Is.EqualTo(new[] { "Lead", "Mate" }));
        Assert.That(c.Leader.Info.CharacterId, Is.EqualTo(100));
        var m1 = c.FindMember("mate");     // the member map is case-insensitive
        Assert.That((m1.Type, m1.ClubId, m1.JoinTime, m1.LastOnlineTime, m1.IsOnline), Is.EqualTo(((byte) 2, 77L, 1101L, 2101L, true)));
        Assert.That((m1.Info.Gender, m1.Info.JobCode, m1.Info.Job, m1.Info.Level, m1.Info.MapId, m1.Info.Channel, m1.Info.Picture),
            Is.EqualTo(((byte) 1, 10, 11, (short) 60, 2000062, 3, "pic")));
        Assert.That((m1.Info.HomeMapId, m1.Info.HomePlot, m1.Info.HomeApartment, m1.Info.HomeExpiry, m1.Info.Trophy), Is.EqualTo((1, 2, 3, 4L, (5, 6, 7))));
    }

    [Test] public void ClubTakesTenMembersAtMost() {
        var rows = Enumerable.Range(0, 12).Select(i => ((long) i, (long) 100 + i, "M" + i)).ToArray();
        var p = Read(2, w => Club(w, 1, "Big", 2, rows));
        Assert.That(p.Club.MemberCount, Is.EqualTo(10));     // CClub::vfunc_4 adds a member only while there are fewer than 10
    }

    [Test] public void MemberOfAnotherTypeReadsTheShortProxy() {
        var m = ClubMember.Read(R(w => {
            w.WriteByte(1); w.WriteLong(5); w.WriteUnicodeString("Ann"); w.WriteInt(3); w.WriteInt(4); w.WriteShort(9); w.WriteUnicodeString("p");
        }));
        Assert.That((m.Type, m.ClubId, m.Info.Name, m.Info.JobCode, m.Info.Job, m.Info.Level, m.Info.Picture), Is.EqualTo(((byte) 1, 5L, "Ann", 3, 4, (short) 9, "p")));
    }

    [Test] public void EveryReceiveModeReadsToItsEnd() {
        // the mode, its body as the client reads it (OnClub's switch), and a check of the fields it fills
        var cases = new List<(byte Mode, Action<ByteWriter> Body, Action<ClubPacket> Check)> {
            (0, w => Club(w, 1, "A", 2, (1, 2, "L")), p => Assert.That(p.Club.Id, Is.EqualTo(1))),
            (1, w => { w.WriteLong(9); w.WriteUnicodeString("Est"); }, p => Assert.That((p.ClubId, p.Name), Is.EqualTo((9L, "Est")))),
            (2, w => Club(w, 3, "B", 1, (1, 2, "L")), p => Assert.That(p.Club.State, Is.EqualTo(1))),
            (4, w => { w.WriteLong(9); w.WriteByte(0); }, p => Assert.That((p.ClubId, p.Result), Is.EqualTo((9L, 0)))),
            (5, w => { w.WriteLong(9); w.WriteInt(0x4c); }, p => Assert.That((p.ClubId, p.Result), Is.EqualTo((9L, 0x4c)))),
            (6, w => { w.WriteLong(9); w.WriteUnicodeString("Who"); }, p => Assert.That(p.Name, Is.EqualTo("Who"))),
            (7, w => Invite(w, 5), p => Assert.That((p.Invite.InviteId, p.Invite.ClubName, p.Invite.LeaderName, p.Invite.InviteeName), Is.EqualTo((5L, "Club", "Lead", "Guest")))),
            (8, w => { Invite(w, 5); w.WriteInt(0x46); }, p => Assert.That((p.Invite.InviteId, p.Result), Is.EqualTo((5L, 0x46)))),
            (9, w => { w.WriteLong(9); w.WriteUnicodeString("Who"); w.WriteByte(2); w.WriteByte(3); }, p => Assert.That((p.Name, p.Type, p.Code), Is.EqualTo(("Who", (byte) 2, (byte) 3)))),
            (10, w => w.WriteLong(9), p => Assert.That(p.ClubId, Is.EqualTo(9))),
            (12, w => { w.WriteLong(9); w.WriteUnicodeString("X"); }, p => Assert.That(p.Name, Is.EqualTo("X"))),
            (13, w => { w.WriteLong(9); w.WriteInt(4); w.WriteInt(5); }, p => Assert.That((p.BuffId, p.BuffLevel), Is.EqualTo((4, 5)))),
            (15, w => { w.WriteLong(9); w.WriteInt(0x4c); w.WriteUnicodeString("Who"); }, p => Assert.That((p.Result, p.Name), Is.EqualTo((0x4c, "Who")))),
            (16, w => { w.WriteLong(9); w.WriteUnicodeString("Who"); w.WriteInt(207); }, p => Assert.That((p.Name, p.Result), Is.EqualTo(("Who", 207)))),
            (17, w => { w.WriteLong(9); w.WriteUnicodeString("Inviter"); Member(w, 9, 1, 2, "New", true); }, p => Assert.That((p.Name, p.Member.Info.Name), Is.EqualTo(("Inviter", "New")))),
            (18, w => { w.WriteLong(9); w.WriteUnicodeString("Who"); }, p => Assert.That(p.Name, Is.EqualTo("Who"))),
            (19, w => { w.WriteLong(9); w.WriteUnicodeString("Who"); }, p => Assert.That(p.Name, Is.EqualTo("Who"))),
            (20, w => { w.WriteLong(9); w.WriteUnicodeString("Who"); w.WriteLong(123); }, p => Assert.That(p.Time, Is.EqualTo(123))),
            (21, w => { w.WriteLong(9); w.WriteUnicodeString("Old"); w.WriteUnicodeString("New"); w.WriteByte(1); }, p => Assert.That((p.Name, p.OtherName, p.Flag), Is.EqualTo(("Old", "New", (byte) 1)))),
            (22, w => { w.WriteLong(9); w.WriteInt(4); w.WriteInt(5); }, p => Assert.That((p.BuffId, p.BuffLevel), Is.EqualTo((4, 5)))),
            (23, w => { w.WriteLong(9); w.WriteUnicodeString("Who"); w.WriteInt(2000001); }, p => Assert.That(p.MapId, Is.EqualTo(2000001))),
            (24, w => { w.WriteLong(9); w.WriteUnicodeString("Who"); Proxy(w, 1, 2, "Who"); }, p => Assert.That(p.Info.CharacterId, Is.EqualTo(2))),
            (25, w => { w.WriteLong(9); w.WriteUnicodeString("Who"); }, p => Assert.That(p.Name, Is.EqualTo("Who"))),
            (26, w => { w.WriteLong(9); w.WriteUnicodeString("Renamed"); w.WriteLong(77); }, p => Assert.That((p.Name, p.Time), Is.EqualTo(("Renamed", 77L)))),
            (27, w => { w.WriteLong(9); w.WriteUnicodeString("Old"); w.WriteUnicodeString("New"); }, p => Assert.That((p.Name, p.OtherName), Is.EqualTo(("Old", "New")))),
            (28, w => { w.WriteLong(9); w.WriteUnicodeString("Who"); }, p => Assert.That(p.Name, Is.EqualTo("Who"))),
            (29, w => { w.WriteByte(1); w.WriteInt(14); }, p => Assert.That((p.Kind, p.Result), Is.EqualTo(((byte) 1, 14)))),
            (30, w => { w.WriteLong(9); w.WriteUnicodeString("A"); w.WriteUnicodeString("B"); }, p => Assert.That((p.Name, p.OtherName), Is.EqualTo(("A", "B")))),
        };
        Assert.That(cases, Has.Count.EqualTo(28));
        foreach (var (mode, body, check) in cases) {
            var p = Read(mode, body);
            Assert.That(p, Is.Not.Null, $"mode {mode}");
            Assert.That(p.Mode, Is.EqualTo(mode));
            check(p);
        }
    }

    [Test] public void ModesOutsideTheSwitchAreNotRead() {
        // OnClub's switch holds 28 modes; 3, 11, 14 and 31 and up reach its assert
        foreach (int mode in new[] { 3, 11, 14, 31, 40, 255 }) {
            Assert.That(ClubPacket.IsClientMode(mode), Is.False, $"mode {mode}");
            Assert.That(ClubPacket.Read(R(w => w.WriteByte((byte) mode))), Is.Null);
        }
        Assert.That(Enumerable.Range(0, 32).Count(ClubPacket.IsClientMode), Is.EqualTo(28));
    }

    [Test] public void AShortBodyOrALeftoverByteFails() {
        Assert.That(() => Read(10, w => { }), Throws.Exception);
        Assert.That(() => Read(10, w => { w.WriteLong(1); w.WriteByte(0); }), Throws.Exception);       // ExpectEnd
        Assert.That(() => Read(4, w => { w.WriteLong(1); w.WriteInt(0); }), Throws.Exception);          // the result is one byte
    }

    [Test] public void SendWritersAreTheClientsSendModes() {
        Assert.That(Bytes(new ClubCreateRequest("Club1")), Is.EqualTo(Bytes(w => { w.WriteByte(1); w.WriteUnicodeString("Club1"); })));
        Assert.That(Bytes(new ClubStagedAnswerRequest(9, 0x4c)), Is.EqualTo(Bytes(w => { w.WriteByte(3); w.WriteLong(9); w.WriteInt(0x4c); })));
        Assert.That(Bytes(new ClubInviteRequest(9, "Guest")), Is.EqualTo(Bytes(w => { w.WriteByte(6); w.WriteLong(9); w.WriteUnicodeString("Guest"); })));
        var inv = new ClubInvite { InviteId = 5, ClubName = "Club", LeaderName = "Lead", InviteeName = "Guest" };
        Assert.That(Bytes(new ClubInviteAnswerRequest(inv, true)), Is.EqualTo(Bytes(w => { w.WriteByte(8); Invite(w, 5); w.WriteByte(1); })));
        Assert.That(Bytes(new ClubInviteAnswerRequest(inv, false)).Last(), Is.EqualTo(0));
        Assert.That(Bytes(new ClubLeaveRequest(9)), Is.EqualTo(Bytes(w => { w.WriteByte(10); w.WriteLong(9); })));
        Assert.That(Bytes(new ClubChangeLeaderRequest(9, "Mate")), Is.EqualTo(Bytes(w => { w.WriteByte(12); w.WriteLong(9); w.WriteUnicodeString("Mate"); })));
        Assert.That(Bytes(new ClubBuffRequest(9, 4, 5)), Is.EqualTo(Bytes(w => { w.WriteByte(13); w.WriteLong(9); w.WriteInt(4); w.WriteInt(5); })));
        Assert.That(Bytes(new ClubRenameRequest(9, "Next")), Is.EqualTo(Bytes(w => { w.WriteByte(14); w.WriteLong(9); w.WriteUnicodeString("Next"); })));
        foreach (IOutPacket p in new IOutPacket[] { new ClubCreateRequest("a"), new ClubStagedAnswerRequest(1, 0), new ClubInviteRequest(1, "a"), new ClubInviteAnswerRequest(inv, true),
            new ClubLeaveRequest(1), new ClubChangeLeaderRequest(1, "a"), new ClubBuffRequest(1, 0, 0), new ClubRenameRequest(1, "a") })
            Assert.That(p.Op, Is.EqualTo(Outbound.Club));
    }

    [Test] public void ARecordedGms2ClubPacketReadsToItsEnd() => RecordedReadsToItsEnd("gms2", ProtocolProfile.Gms2.Number(Inbound.Club));

    [Test] public void ARecordedKms2ClubPacketReadsToItsEnd() => RecordedReadsToItsEnd("kms2", (ushort) Inbound.Club);

    static void RecordedReadsToItsEnd(string set, ushort opcode) {
        var all = Gms2Sniffs.Inbound(set, opcode);
        if (all.Count == 0) Assert.Ignore("no recorded Club packets");
        var modes = new SortedDictionary<int, int>();
        foreach (var (file, data) in all) {
            var r = new ByteReader(data);
            ClubPacket p = null;
            Assert.DoesNotThrow(() => p = ClubPacket.Read(r), file);
            Assert.That(p, Is.Not.Null, $"{file}: mode {data[0]} is outside the client's switch");
            modes[p.Mode] = modes.GetValueOrDefault(p.Mode) + 1;
        }
        TestContext.Out.WriteLine($"{set} club packets: {all.Count}, modes {string.Join(" ", modes.Select(m => $"{m.Key}x{m.Value}"))}");
    }
    /// <summary>Mode 24 from the upstream GMS2 server: its UpdateMember writes ClubMember.WriteInfo, the proxy and then the join
    /// time, the last online time and the offline flag (17 bytes) that the client's FUN_140b13c60 never reads. On GMS2 the
    /// tail is read and kept raw so the member update is not refused; on KMS (the fork writes the proxy only) it is still a
    /// layout error, and any other GMS2 leftover too.</summary>
    [Test] public void TheGms2MemberUpdateCarriesTheMemberTailAfterTheProxy() {
        static byte[] Body(int tail) => Bytes(w => {
            w.WriteByte(24); w.WriteLong(9); w.WriteUnicodeString("Who"); Proxy(w, 1, 2, "Who");
            if (tail == 17) { w.WriteLong(1234); w.WriteLong(5678); w.WriteBool(true); }
            else for (int i = 0; i < tail; i++) w.WriteByte(0);
        });
        var g = ClubPacket.Read(new ByteReader(Body(17)), ProtocolProfile.Gms2);
        Assert.That(g.Info.CharacterId, Is.EqualTo(2));
        Assert.That(g.Gms2MemberTail, Is.EqualTo(((long) 1234, (long) 5678, (byte) 1)));
        Assert.That(ClubPacket.Read(new ByteReader(Body(0)), ProtocolProfile.Gms2).Gms2MemberTail, Is.Null);
        Assert.Throws<PacketLayoutException>(() => ClubPacket.Read(new ByteReader(Body(17)), ProtocolProfile.Kms2525));
        Assert.Throws<PacketLayoutException>(() => ClubPacket.Read(new ByteReader(Body(16)), ProtocolProfile.Gms2));
    }
}
