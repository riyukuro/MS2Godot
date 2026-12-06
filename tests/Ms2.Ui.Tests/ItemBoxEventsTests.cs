using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>CGameEventValueItemBox's table and the item event box's day rule (FUN_140e48050 @0x140e48050).</summary>
public class ItemBoxEventsTests
{
    static GameEventMessage Msg(byte kind, params (int id, int field)[] events)
    {
        var w = new ByteWriter();
        w.WriteByte(kind);
        if (kind == 2)
        {
            w.WriteInt(events.Length);
            foreach (var e in events) w.WriteInt(e.id);
        }
        else
        {
            w.WriteInt(events.Length);
            foreach (var e in events)
            {
                w.WriteUnicodeString("ItemBox");
                w.WriteInt(e.id); w.WriteInt(e.field); w.WriteInt(1);
                w.WriteUnicodeString("t"); w.WriteUnicodeString("d"); w.WriteUnicodeString("b"); w.WriteInt(e.id);
            }
        }
        return GameEventMessage.Read(new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()));
    }

    [Test]
    public void TheFieldsEventIsFoundAndRemoved()
    {
        var t = new ItemBoxEvents();
        t.Apply(Msg(0, (1, 100), (2, 200)));
        Assert.That(t.Get(200)!.Id, Is.EqualTo(2));
        Assert.That(t.Get(300), Is.Null);
        t.Apply(Msg(1, (1, 999)));     // an id already held is not added again
        Assert.That(t.Get(100)!.Id, Is.EqualTo(1));
        t.Apply(Msg(3, (1, 999)));     // a replace is
        Assert.That(t.Get(100), Is.Null);
        Assert.That(t.Get(999)!.Id, Is.EqualTo(1));
        t.Apply(Msg(2, (2, 0)));
        Assert.That(t.Get(200), Is.Null);
        t.Clear();
        Assert.That(t.Count, Is.EqualTo(0));
    }

    [Test]
    public void ASecondEventInTheSameFieldIsRefusedAndTheFirstStays()
    {
        var t = new ItemBoxEvents();
        for (int i = 0; i < 20; i++)
        {
            t.Apply(Msg(0, (10 + i, 500 + i)));
            t.Apply(Msg(0, (100 + i, 500 + i)));     // Add refuses a field it already holds
        }
        for (int i = 0; i < 20; i++) Assert.That(t.Get(500 + i)!.Id, Is.EqualTo(10 + i));
        Assert.That(t.Count, Is.EqualTo(20));
        t.Apply(Msg(2, (105, 0)));                   // the refused event's end removes nothing
        Assert.That(t.Get(505)!.Id, Is.EqualTo(15));
        t.Apply(Msg(2, (15, 0)));                    // the added one's end erases the field
        Assert.That(t.Get(505), Is.Null);
        t.Apply(Msg(1, (106, 505)));                 // still held by the manager: not started again
        Assert.That(t.Get(505), Is.Null);
        t.Apply(Msg(1, (105, 505)));                 // ended above, so it starts and takes the free field
        Assert.That(t.Get(505)!.Id, Is.EqualTo(105));
    }

    [Test]
    public void AReplaceEndsTheOldEventBeforeStartingTheNew()
    {
        var t = new ItemBoxEvents();
        var started = new List<int>();
        t.Started += e => started.Add(e.Id);
        t.Apply(Msg(0, (1, 100), (2, 100)));         // 2 is refused by the table
        t.Apply(Msg(3, (2, 200)));                   // its end removes nothing, its new start adds field 200
        Assert.That(t.Get(100)!.Id, Is.EqualTo(1));
        Assert.That(t.Get(200)!.Id, Is.EqualTo(2));
        t.Apply(Msg(3, (1, 100)));                   // same field: the end frees it, the start takes it again
        Assert.That(t.Get(100)!.Id, Is.EqualTo(1));
        t.Apply(Msg(0, (3, 100)));                   // refused: field 100 is 1's
        t.Apply(Msg(3, (1, 300)));                   // 1 moves away: its end erases field 100, the refused 3 is not in the table
        Assert.That(t.Get(100), Is.Null);
        Assert.That(t.Get(300)!.Id, Is.EqualTo(1));
        t.Apply(Msg(3, (4, 400)));                   // an id not held just starts
        Assert.That(t.Get(400)!.Id, Is.EqualTo(4));
        Assert.That(started, Is.EqualTo(new[] { 1, 2, 2, 1, 3, 1, 4 }));
    }

    [Test]
    public void TheBoxOpensOnlyWhenTheLastDayIsOlder()
    {
        int today = ItemEventOpenBoxController.DayNumber(new DateTime(2026, 12, 5, 13, 0, 0));
        Assert.That(today, Is.EqualTo(20261205));
        Assert.That(ItemEventOpenBoxController.ShouldOpen(0, today), Is.True);
        Assert.That(ItemEventOpenBoxController.ShouldOpen(20261204, today), Is.True);
        Assert.That(ItemEventOpenBoxController.ShouldOpen(today, today), Is.False);
    }
}
