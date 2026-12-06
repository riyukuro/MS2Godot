using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The item edit dialog's reader of inbound 0x31 (UIItemEditDialog vfunc_79 @0x1419bcfd0, uiitemeditdialog.cpp).</summary>
public class BeautyEditPacketTests
{
    static BeautyEditPacket Read(ByteWriter w) => BeautyEditPacket.Read(new ByteReader(w.Buffer[..w.Length]));

    [Test] public void Mode8ReadsTheResult() {
        var w = new ByteWriter(); w.WriteByte(8); w.WriteInt(5);
        var p = Read(w);
        Assert.That((p.Mode, p.Result), Is.EqualTo((8, 5)));
    }

    [Test] public void OtherModesReadNothing() {
        var w = new ByteWriter(); w.WriteByte(1); w.WriteInt(99);
        var r = new ByteReader(w.Buffer[..w.Length]);
        var p = BeautyEditPacket.Read(r);
        Assert.That((p.Mode, p.Result), Is.EqualTo((1, 0)));
        Assert.That(r.Available, Is.EqualTo(4), "no field is read for a mode other than 8");
    }
}
