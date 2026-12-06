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
    public void TheBoxOpensOnlyWhenTheLastDayIsOlder()
    {
        int today = ItemEventOpenBoxController.DayNumber(new DateTime(2026, 12, 5, 13, 0, 0));
        Assert.That(today, Is.EqualTo(20261205));
        Assert.That(ItemEventOpenBoxController.ShouldOpen(0, today), Is.True);
        Assert.That(ItemEventOpenBoxController.ShouldOpen(20261204, today), Is.True);
        Assert.That(ItemEventOpenBoxController.ShouldOpen(today, today), Is.False);
    }
}
