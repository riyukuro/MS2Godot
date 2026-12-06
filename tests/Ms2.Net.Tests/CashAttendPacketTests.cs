using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The cash attendance event (GameEventCashAttend, gameeventcontext.cpp:497) the cash attendance dialog reads: the id, the
/// begin and end times, the AttendGiftData table, the icon item and the description. Before it was read the entry fell into the
/// unknown-event path and the entries after it were lost.</summary>
public class CashAttendPacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    [Test] public void TheEventKeepsItsFieldsAndTheNextEntryIsStillRead() {
        var w = new ByteWriter();
        w.WriteByte(0); w.WriteInt(2);                          // kind 0, two events
        w.WriteUnicodeString("CashAttend");
        w.WriteInt(14); w.WriteLong(1_700_000_000); w.WriteLong(1_700_864_000);
        w.WriteInt(31); w.WriteInt(20300001); w.WriteUnicodeString("a description");
        w.WriteUnicodeString("FinishPayback"); w.WriteInt(77);
        var m = GameEventMessage.Read(Reader(w));
        Assert.That(m.Truncated, Is.False);
        Assert.That(m.EventContexts, Has.Count.EqualTo(2));
        Assert.That(m.EventContexts[0], Is.EqualTo(new CashAttendEvent(14, 1_700_000_000, 1_700_864_000, 31, 20300001, "a description")));
        Assert.That(m.EventContexts[1], Is.EqualTo(new FinishPaybackEvent(77)));
    }
}
