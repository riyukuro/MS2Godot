using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// The state UICashAttendDialog (0x4eb9, client/ms2/uicashattenddialog.cpp) keeps across opens, and the GameEventCashAttendCli readers it
/// calls (gameeventcli.cpp, not recovered: the readers are used as the dialog's own calls name them). The client's dialog is one
/// persistent object that every started cash attendance event tells (AddEvent @0x140bc3db0, RemoveEvent @0x140bc3eb0), whether the
/// window is open or not, so this lives with the session; the window (<see cref="Hud.CashAttendDialogController"/>) only reads it and is
/// told through <see cref="IsOpen"/>, <see cref="RefreshAll"/>, <see cref="UpdateEventButtons"/> and <see cref="Close"/>.
/// Unlike the attendance gifts (<see cref="AttendGiftState"/>) every cash event is active (FUN_140ce3d90 is always true), the event's name
/// is the name of its icon item, its days are the groups of its AttendGiftData table, and the menu badge sums the points of all events.
/// STILL-OPEN: gameeventcli.cpp's GetAttendedDays, GetUsablePoints and GetEventName bodies are not recovered; the user values 0x66
/// (attended days) and 0x69 (points), the two the dialog listens to, and the icon item's name are used.
/// </summary>
public sealed class CashAttendState
{
    readonly HeldEventContexts<CashAttendEvent> held;
    readonly AttendEvents attend;
    readonly GameEventUserValues values;
    readonly Func<AttendGiftDataTable> table;
    readonly Func<int, string> itemName;
    readonly SortedDictionary<int, CashAttendEvent> events = new();      // m_events, a std::map by event id
    readonly List<CashAttendEvent> activeEvents = new();                 // m_activeEvents

    public CashAttendState(HeldEventContexts<CashAttendEvent> held, AttendEvents attend, GameEventUserValues values,
        Func<AttendGiftDataTable> table, Func<int, string> itemName)
    {
        this.held = held;
        this.attend = attend;
        this.values = values;
        this.table = table ?? (() => null);
        this.itemName = itemName ?? (id => id.ToString());
        Sync();
        held.Changed += Sync;
        // The ctor's listeners (uicashattenddialog.cpp:117): the points (0x69) and the attended days (0x66) of a user value changing.
        values.RegisterListener(0x69, OnPointsChanged);
        values.RegisterListener(0x66, OnAttendedDaysChanged);
    }

    /// <summary>The events the game event manager holds are told to the dialog: one it does not hold yet is added, one it no longer
    /// holds (by reference, as the client's MS2Ptr compares; a replaced event is removed and then added) is removed.</summary>
    void Sync()
    {
        foreach (var e in events.Values.ToArray())
            if (!held.All.Any(h => ReferenceEquals(h, e))) RemoveEvent(e);
        foreach (var e in held.All)
            if (!events.TryGetValue(e.Id, out var mine) || !ReferenceEquals(mine, e)) AddEvent(e);
    }

    /// <summary>FUN_1422dc2d0: the movie is loaded; set by the window.</summary>
    public Func<bool> IsLoaded = () => false;
    public Action UpdateUsePointButton = () => { };
    /// <summary>FUN_141924680: open the window (the select-event packet when it is closed); set by the owner.</summary>
    public Action Open = () => { };
    /// <summary>FUN_140d73ff0 (ShowSystemNotice of a common string key, 1, 1); set by the owner.</summary>
    public Action<string> SystemNotice = _ => { };
    /// <summary>FUN_141924630 (the window is loaded and open); set by the window.</summary>
    public Func<bool> IsOpen = () => false;
    public Action RefreshAll = () => { };
    public Action UpdateEventButtons = () => { };
    /// <summary>vfunc_67: close the window.</summary>
    public Action Close = () => { };

    /// <summary>FUN_140bc4390 (:359): a changed attended-days value refreshes a loaded window.</summary>
    void OnAttendedDaysChanged(GameEventVariable _) { if (IsLoaded()) RefreshAll(); }
    /// <summary>FUN_140bc43d0 (:360): a changed points value updates the use-point button of a loaded window.</summary>
    void OnPointsChanged(GameEventVariable _) { if (IsLoaded()) UpdateUsePointButton(); }

    /// <summary>The character's own time of an event (CMyCharacter::HasTime): the lock of the event's button.</summary>
    public bool HasTime(int id) => attend.TryGetTime(id, out _);

    /// <summary>
    /// UICashAttendDialog::OnPacket (@0x140bc5170, the Attendance packet): kind 5 refreshes (FUN_140bc5220); 6 sets the character's times
    /// (done by the session: FUN_140bc5250); 7 (OnSelectEventPacket @0x140bc5280) ignores an id no held event has, else SetEventId and a
    /// refresh when open, or the open call when not; 9 (OnPayAttendResult @0x140bc5350) shows the system notice of the failure.
    /// </summary>
    public void OnAttendance(AttendanceMessage m)
    {
        switch (m)
        {
            case AttendanceMessage.RefreshAll: RefreshAll(); break;
            case AttendanceMessage.SelectEvent s:
                if (!events.ContainsKey((int)s.EventId)) return;
                SetEventId((int)s.EventId);
                if (IsOpen()) RefreshAll(); else Open();
                break;
            case AttendanceMessage.Error e:
                if (AttendGiftState.ErrorKey(e.Result) is { } key) SystemNotice(key);
                break;
        }
    }

    /// <summary>m_requested: the event an opener asked for; the window shows only it while set.</summary>
    public CashAttendEvent Requested { get; private set; }
    /// <summary>m_selected: the event the window shows.</summary>
    public CashAttendEvent Selected { get; private set; }
    /// <summary>m_eventId: the id SetEventId chose (0: none).</summary>
    public int EventId { get; private set; }

    public IReadOnlyCollection<CashAttendEvent> Events => events.Values;
    public IReadOnlyList<CashAttendEvent> ActiveEvents => activeEvents;

    // ---- the dialog's own functions ----

    /// <summary>AddEvent @0x140bc3db0 (:106): a std::map insert (an id held stays), every event joins the active list, an open window refreshes.</summary>
    public void AddEvent(CashAttendEvent e)
    {
        events.TryAdd(e.Id, e);
        activeEvents.Add(e);
        if (IsOpen()) RefreshAll();
    }

    /// <summary>RemoveEvent @0x140bc3eb0 (:114).</summary>
    public void RemoveEvent(CashAttendEvent e)
    {
        events.Remove(e.Id);
        if (ReferenceEquals(Requested, e)) { Requested = null; Close(); return; }
        RebuildActiveEvents();
        if (!IsOpen()) return;
        if (activeEvents.Count == 0) { Close(); return; }
        if (ReferenceEquals(Selected, e)) { Selected = activeEvents[0]; RefreshAll(); }
        else UpdateEventButtons();
    }

    /// <summary>HasActiveEvents @0x140bc4030 (:127).</summary>
    public bool HasActiveEvents => activeEvents.Count > 0;

    /// <summary>GetTotalUsablePoints @0x140bc4080 (:131): the points of every event (the game menu's badge).</summary>
    public int GetTotalUsablePoints()
    {
        int total = 0;
        foreach (var e in events.Values) total += UsablePoints(e);
        return total;
    }

    /// <summary>SetEventId @0x140bc4340 (:162).</summary>
    public void SetEventId(int id)
    {
        EventId = id;
        if (IsOpen()) { ResolveSelectedEvent(); RefreshAll(); }
    }

    /// <summary>RebuildActiveEvents @0x140bc4f00 (:221).</summary>
    public void RebuildActiveEvents()
    {
        activeEvents.Clear();
        foreach (var e in events.Values) activeEvents.Add(e);
    }

    /// <summary>ResolveSelectedEvent @0x140bc4ff0 (:229).</summary>
    public void ResolveSelectedEvent()
    {
        Selected = null;
        if (Requested != null) { Selected = Requested; return; }
        if (activeEvents.Count == 0) return;
        if (EventId != 0)
            foreach (var e in activeEvents)
                if (e.Id == EventId) { Selected = e; return; }
        Selected = activeEvents[0];
    }

    /// <summary>OnEventTabClick @0x140bc4150 (:150): the button's index into the active list; ignored while one event was requested,
    /// past the list, or the one already shown. True when the selection changed (the caller refreshes).</summary>
    public bool SelectEventByIndex(int index)
    {
        if (Requested != null) return false;
        if ((uint)index >= (uint)activeEvents.Count) return false;
        var e = activeEvents[index];
        if (ReferenceEquals(Selected, e)) return false;
        Selected = e;
        return true;
    }

    /// <summary>vfunc_26 @0x140bc3cf0 (:94): the window unloads and forgets its request, id and selection; the events stay.</summary>
    public void Unload()
    {
        Requested = null;
        EventId = 0;
        Selected = null;
    }

    // ---- GameEventCashAttendCli ----

    /// <summary>The event's name (GetEventName): the name of the icon item.</summary>
    public string NameOf(CashAttendEvent e) => itemName(e.IconItem);

    /// <summary>GetAttendedDays: user value 0x66 (the value the dialog's own listener refreshes on).</summary>
    public int GetAttendedDays(CashAttendEvent e) => values.GetInt(0, 0x66, e.Id);

    /// <summary>GetUsablePoints (and the use-point button's table read, :190): user value 0x69.</summary>
    public int UsablePoints(CashAttendEvent e) => values.GetInt(0, 0x69, e.Id);

    /// <summary>GetGroupCount: the days of the event's table.</summary>
    public int GroupCount(CashAttendEvent e) => table()?.GroupCount(e.TableId) ?? 0;

    /// <summary>GetDayGroup @0x140ce3fc0: the gifts of a zero based day, null at or past the count.</summary>
    public IReadOnlyList<AttendGiftDataTable.Gift> DayGroup(CashAttendEvent e, int day) => table()?.DayGroup(e.TableId, day);
}
