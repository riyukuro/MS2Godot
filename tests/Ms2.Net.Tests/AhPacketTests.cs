using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// Inbound Ah (RecvOp::Ah, commonfiles/opcodes.h:155; KMS 0x93, GMS2 0x95):
/// CNetworkService::OnPacket (@0x141539880, networkservice.cpp:689) -> IClientPlatform::vfunc_32
/// (ms2clientplatformbase.cpp:300-301 @0x140c75b20; unit_140c77ab0_clientplatformnexonkorea.cpp:375 @0x140c78c80 ->
/// CAntiHackManager::FUN_1409a3410 @0x1409a3410, antihackmanager.cpp:79).
/// </summary>
public class AhPacketTests
{
    /// <summary>Runtime failing-before test: KMS 0x93 and GMS2 0x95 resolve to Inbound.Ah via ProtocolProfile.TryInbound.</summary>
    [Test]
    public void AhOpcodeResolvesOnKmsAndGms2Profiles()
    {
        Assert.That(ProtocolProfile.Kms2525.TryInbound(0x93, out var kmsOp), Is.True, "KMS 0x93 must map to Inbound.Ah");
        Assert.That(ProtocolProfile.Gms2.TryInbound(0x95, out var gmsOp), Is.True, "GMS2 0x95 must map to Inbound.Ah");
        Assert.That(kmsOp.ToString(), Is.EqualTo("Ah"));
        Assert.That(gmsOp, Is.EqualTo(kmsOp));
    }

    [Test]
    public void AhMessageAcceptsEmptyAndArbitraryPayloadsWithoutThrowingOrConsuming()
    {
        var empty = new ByteReader(Array.Empty<byte>());
        Assert.That(AhMessage.Read(empty).PayloadLength, Is.EqualTo(0));
        Assert.That(empty.Available, Is.EqualTo(0));

        var small = new ByteReader(new byte[] { 0x01, 0x02, 0x03, 0x04 });
        Assert.That(AhMessage.Read(small).PayloadLength, Is.EqualTo(4));
        Assert.That(small.Available, Is.EqualTo(4));

        var large = new ByteReader(new byte[512]);
        Assert.That(AhMessage.Read(large).PayloadLength, Is.EqualTo(512));
        Assert.That(large.Available, Is.EqualTo(512));
    }
}
