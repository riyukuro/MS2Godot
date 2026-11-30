using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

// The home info packets: RequestCube 0x15 / 0x1d / 0x19 / 0x38 / 0x3a, RequestHomeBank / RequestHomeDoctor, their ResponseCube
// answers and HomeBank / HomeDoctor (client uihomeinfodialog.cpp, uihomeinfoeditdialog.cpp, scenestategame.cpp).
public class HomeInfoPacketTests {
    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }
    static byte[] Of(System.Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }
    static ByteReader R(System.Action<ByteWriter> f) => new(Of(f));

    [Test] public void TheOpcodesAreTheClientsAndTheGms2Servers() {
        Assert.That((ushort) Outbound.RequestHomeBank, Is.EqualTo(0x4D));
        Assert.That((ushort) Outbound.RequestHomeDoctor, Is.EqualTo(0x4E));
        Assert.That((ushort) Inbound.HomeBank, Is.EqualTo(0xDC));
        Assert.That((ushort) Inbound.HomeDoctor, Is.EqualTo(0xDD));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.RequestHomeBank), Is.EqualTo(0x4E));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.RequestHomeDoctor), Is.EqualTo(0x4F));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.HomeBank), Is.EqualTo(0xDE));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.HomeDoctor), Is.EqualTo(0xDF));
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.RequestHomeBank), Is.EqualTo(0x4D));
        Assert.That(ProtocolProfile.Kms2525.Number(Inbound.HomeDoctor), Is.EqualTo(0xDD));
    }

    [Test] public void TheSendsWriteTheClientsBytes() {
        Assert.That(Bytes(new HomeNameRequest("Ab")), Is.EqualTo(Of(w => { w.WriteByte(0x15); w.WriteUnicodeString("Ab"); })));
        Assert.That(Bytes(new HomeMessageRequest("")), Is.EqualTo(Of(w => { w.WriteByte(0x1d); w.WriteUnicodeString(""); })));
        Assert.That(Bytes(new HomeVoteRequest()), Is.EqualTo(new byte[] { 0x19 }));
        Assert.That(Bytes(new HomeBudgetRequest(1234567, 89)), Is.EqualTo(Of(w => { w.WriteByte(0x38); w.WriteLong(1234567); w.WriteLong(89); })));
        Assert.That(Bytes(new HomeHelperRemoveRequest("Cd")), Is.EqualTo(Of(w => { w.WriteByte(0x3a); w.WriteUnicodeString("Cd"); })));
        Assert.That(Bytes(new HomeBankRequest(2)), Is.EqualTo(new byte[] { 2 }));
        Assert.That(Bytes(new HomeDoctorRequest()), Is.Empty);
        foreach (IOutPacket p in new IOutPacket[] { new HomeNameRequest(""), new HomeMessageRequest(""), new HomeVoteRequest(), new HomeBudgetRequest(0, 0), new HomeHelperRemoveRequest("") })
            Assert.That(p.Op, Is.EqualTo(Outbound.RequestCube));
        Assert.That(new HomeBankRequest(1).Op, Is.EqualTo(Outbound.RequestHomeBank));
        Assert.That(new HomeDoctorRequest().Op, Is.EqualTo(Outbound.RequestHomeDoctor));
    }

    [Test] public void NameAndNoticeReadTheirErrorsCharacterId() {
        Assert.That(ResponseCubeHomeName.Read(R(w => { w.WriteByte(0); w.WriteLong(77); w.WriteInt(3); w.WriteInt(4); w.WriteUnicodeString("Home"); })),
            Is.EqualTo(new ResponseCubeHomeName(0, 77, 3, 4, "Home", 0)));
        Assert.That(ResponseCubeHomeName.Read(R(w => { w.WriteByte(5); w.WriteInt(1001); })), Is.EqualTo(new ResponseCubeHomeName(5, 0, 0, 0, "", 1001)));
        Assert.That(ResponseCubeHomeMessage.Read(R(w => { w.WriteByte(0); w.WriteUnicodeString("Hi"); })), Is.EqualTo(new ResponseCubeHomeMessage(0, "Hi", 0)));
        Assert.That(ResponseCubeHomeMessage.Read(R(w => { w.WriteByte(9); w.WriteInt(1002); })), Is.EqualTo(new ResponseCubeHomeMessage(9, "", 1002)));
    }

    [Test] public void HomeCommandVoteTimeReadsModesZeroAndTwoOnly() {
        Assert.That(HomeCommandVoteTime.Read(R(w => { w.WriteByte(0); w.WriteLong(42); w.WriteLong(1700000000); })), Is.EqualTo(new HomeCommandVoteTime(0, 42, 1700000000)));
        Assert.That(HomeCommandVoteTime.Read(R(w => { w.WriteByte(2); w.WriteLong(42); w.WriteLong(5); })), Is.EqualTo(new HomeCommandVoteTime(2, 42, 5)));
        Assert.That(HomeCommandVoteTime.Read(R(w => { w.WriteByte(1); w.WriteInt(9); w.WriteLong(1700000000); w.WriteInt(4); w.WriteInt(250); })), Is.Null);
    }

    [Test] public void VoteScoreBudgetAndHelpersRead() {
        Assert.That(ResponseCubeHomeVote.Read(R(w => { w.WriteByte(0); w.WriteLong(42); w.WriteLong(1700000000); })), Is.EqualTo(new ResponseCubeHomeVote(0, 42, 1700000000)));
        var refused = R(w => { w.WriteByte(3); w.WriteLong(42); });
        Assert.That(ResponseCubeHomeVote.Read(refused), Is.EqualTo(new ResponseCubeHomeVote(3, 0, 0)));
        Assert.That(refused.Available, Is.EqualTo(8));                          // an error reads nothing more
        Assert.That(ResponseCubeHomeScore.Read(R(w => { w.WriteInt(12); w.WriteInt(100); })), Is.EqualTo(new ResponseCubeHomeScore(12, 100)));
        Assert.That(ResponseCubeHomeBudget.Read(R(w => { w.WriteByte(0); w.WriteLong(500000); w.WriteLong(30); })), Is.EqualTo(new ResponseCubeHomeBudget(0, 500000, 30)));
        Assert.That(ResponseCubeHomeBudget.Read(R(w => w.WriteByte(7))), Is.EqualTo(new ResponseCubeHomeBudget(7, 0, 0)));
        Assert.That(ResponseCubeHomeHelper.Read(R(w => { w.WriteByte(0); w.WriteLong(55); }), 0x39), Is.EqualTo(new ResponseCubeHomeHelper(0x39, 0, 55)));
        Assert.That(ResponseCubeHomeHelper.Read(R(w => w.WriteByte(2)), 0x3a), Is.EqualTo(new ResponseCubeHomeHelper(0x3a, 2, 0)));
        var list = ResponseCubeHomeHelpers.Read(R(w => { w.WriteInt(2); w.WriteLong(5); w.WriteLong(6); }));
        Assert.That(list.CharacterIds, Is.EqualTo(new long[] { 5, 6 }));
        Assert.That(ResponseCubeHomeHelpers.Read(R(w => w.WriteInt(-1))).CharacterIds, Is.Empty);
        Assert.That(HomeServiceUsed.Read(R(w => w.WriteLong(1700000123))).Time, Is.EqualTo(1700000123));
    }

    [Test] public void HouseOwnerCarriesTheBalance() {
        var m = ResponseCubeHouseOwner.Read(R(w => { w.WriteLong(42); w.WriteLong(77); w.WriteLong(1000); w.WriteLong(20); }));
        Assert.That((m.Meso, m.Merat), Is.EqualTo((1000L, 20L)));
    }
}
