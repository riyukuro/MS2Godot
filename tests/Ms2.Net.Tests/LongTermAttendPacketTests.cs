using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The long term attendance event (GameEventLongTermAttendGift, LongTermAttendGiftContext::Read @0x140407580,
/// gameeventcontext.cpp:2486-2560) the long term attend dialog reads, its three EventReward requests (uilongtermattendgiftdialog.cpp:
/// SendEventRewardMode25/26/27) and the server's payload-free modes 0x19-0x1b (FUN_140c6bac0).</summary>
public class LongTermAttendPacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    static void Item(ByteWriter w, int id, short rank, int count) {
        w.WriteInt(id); w.WriteShort(rank); w.WriteInt(count);
        w.WriteByte(0); w.WriteByte(1); w.WriteByte(0); w.WriteByte(0);
    }

    [Test] public void TheEventKeepsItsFieldsAndTheNextEntryIsStillRead() {
        var w = new ByteWriter();
        w.WriteByte(0); w.WriteInt(2);                          // kind 0, two events
        w.WriteUnicodeString("LongTermAttendGift");
        w.WriteInt(9); w.WriteUnicodeString("lta");
        w.WriteLong(1); w.WriteInt(2); w.WriteByte(3);           // m_40, m_48, m_4c
        w.WriteInt(2);                                           // two rewards
        w.WriteInt(3); w.WriteByte(0); Item(w, 20300001, 1, 5); Item(w, 0, 0, 0);
        w.WriteInt(10); w.WriteByte(1); Item(w, 20300002, 2, 1); Item(w, 20300003, 3, 7);
        w.WriteLong(1_700_000_000); w.WriteLong(1_700_864_000);
        w.WriteUnicodeString("Attend {0} to {1}"); w.WriteInt(300); w.WriteInt(28);
        w.WriteUnicodeString("FinishPayback"); w.WriteInt(77);
        var m = GameEventMessage.Read(Reader(w));
        Assert.That(m.Truncated, Is.False);
        Assert.That(m.EventContexts, Has.Count.EqualTo(2));
        var e = (LongTermAttendEvent) m.EventContexts[0];
        Assert.That((e.Id, e.Tag, e.Begin, e.End, e.Title, e.Merat, e.MaxAttendance),
            Is.EqualTo((9, "lta", 1_700_000_000L, 1_700_864_000L, "Attend {0} to {1}", 300, 28)));
        Assert.That(e.Rewards, Has.Count.EqualTo(2));
        Assert.That(e.Rewards[0].Count, Is.EqualTo(3));
        Assert.That((e.Rewards[0].Item1.ItemId, e.Rewards[0].Item1.Rank, e.Rewards[0].Item1.Count), Is.EqualTo((20300001, 1, 5)));
        Assert.That(e.Rewards[1].Item2.ItemId, Is.EqualTo(20300003));
        Assert.That(m.EventContexts[1], Is.EqualTo(new FinishPaybackEvent(77)));
    }

    [Test] public void TheDayRewardRequestIsModeNineteenAndTheDay() {
        var w = new ByteWriter(); new LongTermAttendRewardRequest(12).Write(w);
        Assert.That(new LongTermAttendRewardRequest(12).Op, Is.EqualTo(Outbound.EventReward));
        Assert.That(w.Buffer.AsSpan(0, w.Length).ToArray(), Is.EqualTo(new byte[] { 0x19, 12, 0, 0, 0 }));
    }

    [Test] public void TheAttendanceRequestCarriesWhetherMeratPays() {
        var a = new ByteWriter(); new LongTermAttendRequest(false).Write(a);
        var b = new ByteWriter(); new LongTermAttendRequest(true).Write(b);
        Assert.That(a.Buffer.AsSpan(0, a.Length).ToArray(), Is.EqualTo(new byte[] { 0x1a, 0 }));
        Assert.That(b.Buffer.AsSpan(0, b.Length).ToArray(), Is.EqualTo(new byte[] { 0x1a, 1 }));
    }

    [Test] public void TheGameStartRequestIsModeTwentySevenAlone() {
        var w = new ByteWriter(); new LongTermAttendSyncRequest().Write(w);
        Assert.That(w.Buffer.AsSpan(0, w.Length).ToArray(), Is.EqualTo(new byte[] { 0x1b }));
    }

    [Test] public void TheThreeServerModesAreGrantsWithoutItems() {
        foreach (byte mode in new byte[] { 0x19, 0x1a, 0x1b }) {
            var w = new ByteWriter(); w.WriteByte(mode);
            var r = Reader(w);
            var g = EventRewardGrant.Read(r);
            Assert.That(g, Is.Not.Null, $"mode {mode}");
            Assert.That(g.Mode, Is.EqualTo(mode));
            Assert.That(g.Items, Is.Empty);
            r.ExpectEnd("grant");
        }
    }
}
