using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// The client's FurnishingStorage sends: SendRetrieveFurnishingItem (@0x141538600, networkservice.cpp:497: u8 4, i64 uid, i16 slot,
/// i32 count) and the palette's destroy box OK (FUN_140eec330, uiugccubepalettedialog.cpp:1294: u8 6, i64 uid), on the KMS2
/// number (0x53, commonfiles/opcodes.h:388) and the GMS2 one (0x54, the upstream server's RecvOp).
/// </summary>
public class FurnishingStorageRequestTests {
    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    [Test] public void RetrieveIsModeFourUidSlotAndCount() {
        var p = new FurnishingRetrieveRequest(0x1122334455667788, 7, 3);
        Assert.That(p.Op, Is.EqualTo(Outbound.FurnishingStorage));
        Assert.That(Bytes(p), Is.EqualTo(new byte[] { 4, 0x88, 0x77, 0x66, 0x55, 0x44, 0x33, 0x22, 0x11, 7, 0, 3, 0, 0, 0 }));
    }

    [Test] public void DestroyIsModeSixAndTheUid() {
        var p = new FurnishingDestroyRequest(0x0102030405060708);
        Assert.That(p.Op, Is.EqualTo(Outbound.FurnishingStorage));
        Assert.That(Bytes(p), Is.EqualTo(new byte[] { 6, 8, 7, 6, 5, 4, 3, 2, 1 }));
    }

    [Test] public void TheOpIsFiftyThreeOnKmsAndFiftyFourOnGms2() {
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.FurnishingStorage), Is.EqualTo((ushort) 0x53));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.FurnishingStorage), Is.EqualTo((ushort) 0x54));
        // the neighbours keep their own numbers
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.RequestReport), Is.EqualTo((ushort) 0x52));
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.RequestMoveEventField), Is.EqualTo((ushort) 0x54));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.RequestMoveEventField), Is.EqualTo((ushort) 0x55));
    }
}
