using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>TransferEnchant (UIItemEnchantTransformDialog::OnSubmitTransform @0x140c3e820; RecvOp 0x104 read by nothing).</summary>
public class TransferEnchantPacketTests
{
    [Test]
    public void OpcodesMatchTheClient()
    {
        // KMS2 SendOp TransferEnchant 0x77 / RecvOp 0x104; GMS2 upstream 0x78 / 0x106
        Assert.That(((ushort)Inbound.TransferEnchant, (ushort)Outbound.TransferEnchant), Is.EqualTo(((ushort)0x104, (ushort)0x77)));
        Assert.That((ProtocolProfile.Gms2.Number(Inbound.TransferEnchant), ProtocolProfile.Gms2.Number(Outbound.TransferEnchant)),
            Is.EqualTo(((ushort)0x106, (ushort)0x78)));
    }

    [Test]
    public void TheRequestIsTheUid()
    {
        var p = new TransferEnchantRequest(0x0102030405060708);
        Assert.That(p.Op, Is.EqualTo(Outbound.TransferEnchant));
        var w = new ByteWriter();
        p.Write(w);
        Assert.That(Convert.ToHexString(w.Buffer.AsSpan(0, w.Length).ToArray()), Is.EqualTo("0807060504030201"));
    }
}
