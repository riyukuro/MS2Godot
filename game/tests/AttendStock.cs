using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Tests;

/// <summary>The attendance of a server that is the check itself: three events, the first to be attended early for mesos, the second with points
/// to spend, the third with nothing to press. What it is asked it answers when it is told to.</summary>
sealed class AttendStock
{
    const long Day = 86400, Start = 1_798_426_800;
    /// <summary>The server's clock.</summary>
    public long Now = Start + Day / 2;
    public readonly AttendEvents Events = new();
    public readonly GameEventUserValues Values;
    public readonly AttendGiftState State;
    public readonly List<object> Sent = new();
    public readonly int Gifts;
    readonly int[] days = { 9, 3, 0 };
    int early, points = 12;

    /// <param name="longName">The third event has a name of more lines than the original's button holds.</param>
    public AttendStock(GameTables tables, bool longName)
    {
        Values = new GameEventUserValues(() => Now);
        State = new AttendGiftState(Events, Values, () => Now, static name => name);
        var ids = Enumerable.Range(20000001, 1200).Concat(Enumerable.Range(11300002, 900)).Where(i => tables.Items.Get(i) != null && !string.IsNullOrEmpty(tables.ItemName(i))).ToArray();
        Gifts = ids.Length;
        GuildStorageItem Gift(int i) => new(ids[i * 17 % ids.Length], 1 + i % 5, i % 3 == 0 ? 1 : 5 * i, false, false, false, false);
        AttendGiftEvent Event(int id, string name, string page, bool title, byte pay, int gifts, int from) =>
            new(id, Start - 9 * Day, Start + 21 * Day, name, page, false, title, 0, 0, 0, pay, 3, 50_000, 0, Enumerable.Range(from, gifts).Select(Gift).ToArray());
        Events.Apply(new GameEventMessage(0, Array.Empty<ShutdownInteractObjectEvent>(), Array.Empty<int>(), false)
        {
            AttendGiftEvents = new[] { Event(1, "Winter Attendance", "https://example.com/", true, 1, 28, 0), Event(2, "Point Attendance", "", false, 0, 20, 30), Event(3, longName ? "A Very Long Name Of An Attendance" : "Short Attendance", "", true, 2, 14, 60) },
        });
        Tell();
        TakenToday(0);
    }

    void Value(int type, int id, long value) => Values.Apply(new GameEventUserValueMessage(1, 0, new[] { new GameEventVariable(type, id, value.ToString(), Now + 40 * Day) }));

    void Tell()
    {
        for (int i = 0; i < days.Length; i++) Value(0x66, i + 1, days[i]);
        Value(0x67, 1, early);
        Value(0x69, 2, points);
    }

    public void TakenToday(int index) => Value(0x65, index + 1, Now);
    public void Midnight() => Now += Day;
    /// <summary>A day of the first event is made up.</summary>
    public void Pays() { (early, days[0]) = (early + 1, days[0] + 1); Tell(); }
    public void Spends() { points = 0; Tell(); State.OnAttendance(new AttendanceMessage.SelectEvent(2)); }
    public void Refuses() => State.OnAttendance(new AttendanceMessage.Error(1));

    public AttendGiftDialogController Window(Action<string> page) => new(State)
    {
        Send = Sent.Add, FindItemUid = static _ => 0, ActionKeyDown = static _ => false, IsPreviewHudOn = static () => false, ShowDetail = page,
    };
}
