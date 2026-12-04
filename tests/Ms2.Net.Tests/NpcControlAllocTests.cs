using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// NpcControl comes several times a second per field with a block per moving npc. Its blocks are read in place in the
/// packet: what a packet costs the tracker is the blocks and events it hands on, not a copy, a reader and a boss delegate
/// per block or a new list per packet. A boss's owner actor, a jump arc and a tail still end each block where its size says.
/// </summary>
public class NpcControlAllocTests {
    static byte[] Bytes(ByteWriter w) => w.Buffer.AsSpan(0, w.Length).ToArray();

    static void AddNpc(FieldTracker t, int objectId) {
        var w = new ByteWriter();
        w.WriteInt(objectId); w.WriteInt(21000001);
        w.WriteFloat(1); w.WriteFloat(2); w.WriteFloat(3);
        w.WriteFloat(0); w.WriteFloat(0); w.WriteFloat(90);
        w.WriteByte(0);
        for (int i = 0; i < 3; i++) { w.WriteLong(100); w.WriteInt(10); }
        w.WriteByte(0); w.WriteShort(0); w.WriteLong(0); w.WriteByte(1); w.WriteInt(1); w.WriteInt(0); w.WriteByte(1);
        t.Inbound(new RawPacket((ushort) Inbound.FieldAddNpc, Bytes(w)));
    }

    /// <summary>A block: id, flags, position, rotation, velocity, speed, [owner], state, sequence, serial, [arc], tail.</summary>
    static byte[] Block(int id, bool boss = false, short sequence = 1, byte[] tail = null) {
        var b = new ByteWriter();
        b.WriteInt(id); b.WriteByte(1);
        b.WriteShort(10); b.WriteShort(20); b.WriteShort((short) id);
        b.WriteShort(900);
        b.WriteShort(1); b.WriteShort(2); b.WriteShort(3);
        b.WriteShort(150);
        if (boss) b.WriteInt(777);
        b.WriteByte(0x17); b.WriteShort(sequence); b.WriteShort(9);
        if (sequence is -2 or -3) { b.WriteByte(0); b.WriteFloat(4); b.WriteFloat(5); b.WriteFloat(6); }
        if (tail != null) b.WriteBytes(tail);
        return Bytes(b);
    }

    static byte[] Control(params byte[][] blocks) {
        var w = new ByteWriter();
        w.WriteShort((short) blocks.Length);
        foreach (var bl in blocks) { w.WriteShort((short) bl.Length); w.WriteBytes(bl); }
        return Bytes(w);
    }

    [Test]
    public void BlocksAreReadInPlaceToTheirEnds() {
        var c = NpcControl.Read(new ByteReader(Control(Block(1, boss: true, tail: new byte[] { 1, 2, 3 }), Block(2, sequence: -2), Block(3, tail: new byte[] { 9 }))), id => id == 1);
        Assert.That(c.Blocks.Select(b => b.ObjectId), Is.EqualTo(new[] { 1, 2, 3 }));
        var (boss, jump, last) = (c.Blocks[0], c.Blocks[1], c.Blocks[2]);
        Assert.That(boss.OwnerActor, Is.EqualTo(777));
        Assert.That(boss.Tail, Is.EqualTo(new byte[] { 1, 2, 3 }));
        Assert.That((boss.State, boss.Sequence, boss.Serial, boss.RotationZ, boss.AnimSpeed), Is.EqualTo(((byte) 0x17, (short) 1, (ushort) 9, 90f, 1.5f)));
        Assert.That(jump.OwnerActor, Is.EqualTo(0));
        Assert.That(jump.JumpTo, Is.EqualTo(new System.Numerics.Vector3(4, 5, 6)));
        Assert.That(jump.Tail, Is.Empty);
        Assert.That(last.Tail, Is.EqualTo(new byte[] { 9 }));
        // a block that says it is shorter than what its fields read is an error, not the next block's bytes
        var cut = Block(4);
        var w = new ByteWriter();
        w.WriteShort(2); w.WriteShort((short) (cut.Length - 2)); w.WriteBytes(cut); w.WriteShort((short) cut.Length); w.WriteBytes(cut);
        Assert.Throws<System.IO.InvalidDataException>(() => NpcControl.Read(new ByteReader(Bytes(w)), _ => false));
    }

    [Test]
    public void APacketCostsTheBlocksItHandsOn() {
        var t = new FieldTracker { NpcLayoutOf = _ => default };
        const int npcs = 20;
        for (int i = 0; i < npcs; i++) AddNpc(t, 100 + i);
        var packet = new RawPacket((ushort) Inbound.NpcControl, Control(Enumerable.Range(100, npcs).Select(id => Block(id)).ToArray()));
        void Packets(int n) { for (int i = 0; i < n; i++) { t.Inbound(packet); while (t.Events.TryDequeue(out _)) { } } }
        Packets(50);
        long least = long.MaxValue;
        for (int k = 0; k < 5; k++) {
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            Packets(100);
            least = Math.Min(least, (GC.GetAllocatedBytesForCurrentThread() - b0) / 100);
        }
        TestContext.WriteLine($"an NpcControl of {npcs} blocks: {least} B ({least / npcs} B a block)");
        Assert.That(t.Events, Is.Empty);
        Assert.That(least / npcs, Is.LessThan(MaxBlockBytes));
    }

    const long MaxBlockBytes = 192;   // 129 B (the block and its event); 257 B when each block was copied, given a reader and a boss delegate
}
