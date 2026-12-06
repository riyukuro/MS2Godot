using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// The Ugd opcode numbers of the game maker dialog's script packet (UIGameMakerMainDialog, SendOp::Ugd; its bytes are in
/// MinigamesBPacketTests) and the blueprint dialog's SendRequestCube (@0x14188feb0: RequestCube mode 0x3f).
/// </summary>
public class UgdBlueprintPacketTests
{
    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    [Test]
    public void TheUgdOpcodeIsInBothNumberings()
    {
        Assert.That(new UgdScriptRequest("").Op, Is.EqualTo(Outbound.Ugd));
        Assert.That((ushort)Outbound.Ugd, Is.EqualTo(0xAE));
        // upstream RecvOp Ugd
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.Ugd), Is.EqualTo(0xB0));
    }

    [Test]
    public void TheBlueprintUploadAsksForTheCubeMode3f()
    {
        var p = new BlueprintUploadRequest();
        Assert.That(p.Op, Is.EqualTo(Outbound.RequestCube));
        Assert.That(Bytes(p), Is.EqualTo(new byte[] { 0x3f }));
    }
}
