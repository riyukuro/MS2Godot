using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>PetSkinBadge (KMS 0x108, GMS2 0x10A): UIPetExtractionScrollDialog::vfunc_79 (@0x140e712e0). The server writes
/// u8 0, i64 pet uid, i64 badge uid, i32 pet id for a made badge and the bare result for an error.</summary>
public class PetSkinBadgeTests {
    static ByteReader R(Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }

    [Test] public void AMadeBadgeIsThePetUidTheBadgeUidAndThePetId() {
        var p = PetSkinBadge.Read(R(w => { w.WriteByte(0); w.WriteLong(0x1122334455667788L); w.WriteLong(42); w.WriteInt(61000017); }));
        Assert.That(p, Is.EqualTo(new PetSkinBadge(PetSkinBadge.Extracted, 0x1122334455667788L, 42, 61000017)));
    }

    [Test] public void AnErrorIsTheResultAlone() {
        Assert.That(PetSkinBadge.Read(R(w => w.WriteByte(2))), Is.EqualTo(new PetSkinBadge(PetSkinBadge.InventoryFull, 0, 0, 0)));
        Assert.That(PetSkinBadge.Read(R(w => w.WriteByte(3))).Result, Is.EqualTo(PetSkinBadge.Invalid));
        Assert.That(PetSkinBadge.Read(R(w => w.WriteByte(7))).Result, Is.EqualTo((byte) 7), "an unknown result reads nothing more");
    }

    [Test] public void BytesLeftOverAreALayoutError() {
        Assert.Throws<PacketLayoutException>(() => PetSkinBadge.Read(R(w => { w.WriteByte(2); w.WriteByte(0); })));
        Assert.Throws<PacketLayoutException>(() => PetSkinBadge.Read(R(w => { w.WriteByte(0); w.WriteLong(1); w.WriteLong(2); w.WriteInt(3); w.WriteShort(0); })));
    }
}
