using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>PersonalInfoAgreement 0xC0 (CPersonalInfoAgreement::SendAgreement, gameoptionstruct.cpp:3445-3452).</summary>
public class PersonalInfoAgreementTests {
    [Test] public void WritesGroupThenFlagsUnderOpcode0xC0() {
        Assert.That((ushort)Outbound.PersonalInfoAgreement, Is.EqualTo(0x00C0));
        var p = new PersonalInfoAgreement(2, 0x0A);
        Assert.That(p.Op, Is.EqualTo(Outbound.PersonalInfoAgreement));
        var w = new ByteWriter();
        p.Write(w);
        var bytes = w.ToArray();
        Assert.That(bytes, Is.EqualTo(new byte[] { 2, 0, 0, 0, 0x0A, 0, 0, 0 }));
        Assert.That(PersonalInfoAgreement.Read(new ByteReader(bytes)), Is.EqualTo(p));
    }
}

/// <summary>MyPC::SendHouseSetting (@0x141530720): RequestCube 0x37, u8 0x18, u8 kind, string, u8 flag.</summary>
public class HouseSettingPacketTests {
    static byte[] Bytes(Ms2.Net.Wire.IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer[..w.Length]; }

    [Test] public void PasswordKindWritesTheSixDigitsAndAZeroFlag() {
        var p = new HouseSettingRequest(1, "123456", false);
        Assert.That(p.Op, Is.EqualTo(Outbound.RequestCube));
        var w = new ByteWriter(); w.WriteByte(0x18); w.WriteByte(1); w.WriteUnicodeString("123456"); w.WriteByte(0);
        Assert.That(Bytes(p), Is.EqualTo(w.Buffer[..w.Length]));
    }

    [Test] public void HomeOptionRowPacketsAreMode42AndMode43() {
        Assert.That(Bytes(new HomeOptionRowSwitchRequest(3, true)), Is.EqualTo(new byte[] { 0x2a, 3, 1 }));
        Assert.That(Bytes(new HomeOptionRowLevelRequest(8, 4)), Is.EqualTo(new byte[] { 0x2b, 8, 4 }));
        Assert.That(new HomeOptionRowLevelRequest(0, 0).Op, Is.EqualTo(Outbound.RequestCube));
    }

    [Test] public void KickUsersIsModeOnly0x31() {
        var p = new HomeKickUsersRequest();
        Assert.That(p.Op, Is.EqualTo(Outbound.RequestCube));
        Assert.That(Bytes(p), Is.EqualTo(new byte[] { 0x31 }));
    }

    [Test] public void HomeInsideOptionPacketsAreModes0x33And0x34And0x36() {
        Assert.That(Bytes(new HomeInsideOptionRequest(HomeInsideOptionRequest.Background, 4)), Is.EqualTo(new byte[] { 0x33, 4 }));
        Assert.That(Bytes(new HomeInsideOptionRequest(HomeInsideOptionRequest.Light, 1)), Is.EqualTo(new byte[] { 0x34, 1 }));
        Assert.That(Bytes(new HomeInsideOptionRequest(HomeInsideOptionRequest.Camera, 2)), Is.EqualTo(new byte[] { 0x36, 2 }));
        Assert.That(new HomeInsideOptionRequest(0x33, 0).Op, Is.EqualTo(Outbound.RequestCube));
    }

    [Test] public void DemolishIsMode0x1fOnly() {
        var p = new HomeDemolishRequest();
        Assert.That(p.Op, Is.EqualTo(Outbound.RequestCube));
        Assert.That(Bytes(p), Is.EqualTo(new byte[] { 0x1f }));
    }

    [Test] public void PublicKindWritesAnEmptyStringAndAOneFlag() {
        var b = Bytes(new HouseSettingRequest(0, "", true));
        Assert.That(b, Is.EqualTo(new byte[] { 0x18, 0, 0, 0, 1 }));
    }

    /// <summary>GMS2 SetHomeOpenType (@0x140894cf0, sent at 0x140894e9e) ends after the string: no flag byte.</summary>
    [Test] public void TheGms2HouseSettingHasNoFlagByte() {
        var p = new HouseSettingRequest(1, "123456", true);
        var e = new ByteWriter(); e.WriteByte(0x18); e.WriteByte(1); e.WriteUnicodeString("123456");
        Assert.That(Wire(p, ProtocolProfile.Gms2), Is.EqualTo(e.Buffer[..e.Length]));
        e.WriteByte(1);
        Assert.That(Wire(p, ProtocolProfile.Kms2525), Is.EqualTo(e.Buffer[..e.Length]));
    }

    /// <summary>The bytes the transport writes for the profile (TcpTransport: a profile-aware packet writes its profile's shape).</summary>
    static byte[] Wire(Ms2.Net.Wire.IOutPacket p, ProtocolProfile profile) {
        var w = new ByteWriter();
        if (p is Ms2.Net.Wire.IProfileOutPacket pp) pp.Write(w, profile); else p.Write(w);
        return w.Buffer[..w.Length];
    }

    [Test] public void SameOpcodeAsTheOtherCubeRequestsInBothProfiles() {
        Assert.That((ushort) Outbound.RequestCube, Is.EqualTo(0x37));
    }
}

/// <summary>The home save slot dialog's sends (unit_140fa9eb0_uihomesaveslotdialog.cpp): RequestCube modes 0x2e, 0x2f, 0x23, 0x40, 0x41.</summary>
public class HomeSaveSlotPacketTests {
    static byte[] Bytes(Ms2.Net.Wire.IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer[..w.Length]; }

    [Test] public void SaveWritesModeSlotAndUnicodeName() {
        var w = new ByteWriter(); w.WriteByte(0x2e); w.WriteInt(3); w.WriteUnicodeString("ab");
        Assert.That(Bytes(new HomeDesignSaveRequest(3, "ab")), Is.EqualTo(w.Buffer[..w.Length]));
        w = new ByteWriter(); w.WriteByte(0x40); w.WriteInt(1); w.WriteUnicodeString("");
        Assert.That(Bytes(new HomeBlueprintSaveRequest(1, "")), Is.EqualTo(w.Buffer[..w.Length]));
    }

    [Test] public void LoadsWriteModeAndSlot() {
        Assert.That(Bytes(new HomeDesignLoadDirectRequest(2)), Is.EqualTo(new byte[] { 0x2f, 2, 0, 0, 0 }));
        Assert.That(Bytes(new HomeDesignBillRequest(4)), Is.EqualTo(new byte[] { 0x23, 4, 0, 0, 0 }));
        Assert.That(Bytes(new HomeBlueprintLoadRequest(5)), Is.EqualTo(new byte[] { 0x41, 5, 0, 0, 0 }));
        Assert.That(new HomeBlueprintLoadRequest(0).Op, Is.EqualTo(Outbound.RequestCube));
    }
}

/// <summary>The vs game registration sends (CGuildManager::SendGuildMode115/116 @0x1413bd2e0/@0x1413bd3f0): Guild modes 0x73 and 0x74, no body.</summary>
public class GuildVsGameRequestTests {
    static byte[] Bytes(Ms2.Net.Wire.IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer[..w.Length]; }

    [Test] public void RegisterIsMode0x73AndUnregisterIsMode0x74() {
        Assert.That(Bytes(new GuildVsGameRegisterRequest()), Is.EqualTo(new byte[] { 0x73 }));
        Assert.That(Bytes(new GuildVsGameUnregisterRequest()), Is.EqualTo(new byte[] { 0x74 }));
        Assert.That(new GuildVsGameRegisterRequest().Op, Is.EqualTo(Outbound.Guild));
        Assert.That(new GuildVsGameUnregisterRequest().Op, Is.EqualTo(Outbound.Guild));
    }
}
