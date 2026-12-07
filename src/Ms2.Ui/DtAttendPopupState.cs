using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// The part of UIDTAttendPopup (0x4eba, uidtattendpopup.cpp) that outlives its movie: the held events (m_entries, a std::map by
/// event id), the 1 s tick and the 5 s request gate. The C++ dialog is one object the game scene keeps; every attendance event with a
/// popup limit tells it through GameEventAttendGiftCli::OnStart / vfunc_6 (@0x140ce3300 / @0x140ce33c0, gameeventcli.cpp:402-425)
/// right after the attend gift dialog, so this is made after <see cref="AttendGiftState"/> (the order of the two AddEvent calls).
/// The popup shows the current entry (the first by id) while that event still has gifts to give and today is not checked in; the
/// seconds left are the event's popup limit less the seconds counted today (user value 0x6a plus the time since the server's time sync
/// command 3, CMainSystem::FUN_141473560 @0x141473560).
/// </summary>
public sealed class DtAttendPopupState
{
    /// <summary>The ctor's NotifyOpenDialogByScene kind (OnNotify @0x140c04780): the game scene.</summary>
    public const int GameSubScene = 0x620001d;
    /// <summary>The ctor's GameEventUserValueManager listener type (the attended days).</summary>
    public const int AttendedDaysType = 0x66;
    /// <summary>Unk_LtaTable value type 0x6a (FUN_140ce39a0): the seconds the event counted before the last time sync.</summary>
    public const int CountedSecondsType = 0x6a;
    /// <summary>vfunc_72's tick (:Check(1000)) and Request's gate (:Check(5000)), in ms.</summary>
    public const uint TickMs = 1000, RequestMs = 5000;
    /// <summary>OnPacket (@0x140c04640, uidtattendpopup.cpp:85): ResponseTimeSync command 3 refreshes popup visibility.</summary>
    public const byte TimeSyncCommand = 3;

    readonly AttendGiftState attend;
    readonly GameEventUserValues values;
    readonly Func<long> serverTime;
    readonly SortedDictionary<int, AttendGiftEvent> entries = new();     // m_entries
    uint tickLast, requestLast;                                          // the two Unk_IntervalTimers (0: never checked)

    public DtAttendPopupState(AttendEvents events, AttendGiftState attend, GameEventUserValues values, Func<long> serverTime)
    {
        this.attend = attend;
        this.values = values;
        this.serverTime = serverTime ?? (() => 0);
        foreach (var e in events.Events) OnStart(e);
        events.Started += OnStart;
        events.Ended += OnEnd;
        values.RegisterListener(AttendedDaysType, _ => RefreshVisibility());      // OnEvent @0x140c04750
    }

    /// <summary>CMainSystem m_tA0: the time of the last time sync command 3 (CNetworkService::OnTimeSyncResponse); set by the owner.</summary>
    public Func<long> SyncTime = () => 0;
    /// <summary>FUN_141924630: the movie is open.</summary>
    public Func<bool> IsOpen = () => false;
    /// <summary>FUN_141924680: open the movie.</summary>
    public Action Open = () => { };
    /// <summary>vfunc_67: close the movie.</summary>
    public Action Close = () => { };
    /// <summary>UpdateIcon and SetTime of the open movie (OnLoadComplete and the tick).</summary>
    public Action Refresh = () => { };
    /// <summary>SetTime of the open movie (the tick, @0x140c043b0).</summary>
    public Action<uint> SetTime = _ => { };
    /// <summary>The send (FUN_140710590).</summary>
    public Action<Ms2.Net.Wire.IOutPacket> Send = _ => { };
    /// <summary>The attendance dialog's own opener (FUN_141924680 on it, OnClick).</summary>
    public Action OpenAttendDialog = () => { };

    public IReadOnlyCollection<AttendGiftEvent> Entries => entries.Values;

    /// <summary>GetCurrent @0x140c047c0: the first entry by id, null when none.</summary>
    public AttendGiftEvent Current
    {
        get
        {
            foreach (var e in entries.Values) return e;
            return null;
        }
    }

    /// <summary>GameEventAttendGiftCli::OnStart's popup part: only an event with a popup limit; AddEntry @0x140c040c0 only an active one.</summary>
    void OnStart(AttendGiftEvent e)
    {
        if (e.PopupLimit <= 0) return;
        AddEntry(e);
    }

    void OnEnd(AttendGiftEvent e)
    {
        if (e.PopupLimit <= 0) return;
        RemoveEntry(e);
    }

    /// <summary>AddEntry @0x140c040c0 (:75): an inactive event is not kept; a held id stays (std::map insert).</summary>
    public void AddEntry(AttendGiftEvent e)
    {
        if (!attend.IsActive(e)) return;
        entries.TryAdd(e.Id, e);
        RefreshVisibility();
    }

    /// <summary>RemoveEntry @0x140c041a0 (:76): an inactive event is ignored; the id is erased.</summary>
    public void RemoveEntry(AttendGiftEvent e)
    {
        if (!attend.IsActive(e)) return;
        entries.Remove(e.Id);
        RefreshVisibility();
    }

    /// <summary>CanShow @0x140c04550 (:84): an entry whose attended days are short of its gifts and which is not checked in today.</summary>
    public bool CanShow()
    {
        var e = Current;
        if (e == null) return false;
        if (attend.GetAttendedDays(e) >= e.Gifts.Count) return false;
        return !attend.IsCheckedInToday(e);
    }

    /// <summary>RefreshVisibility @0x140c04230 (:79): opens the movie when it can show and is closed, closes it when it cannot.</summary>
    public void RefreshVisibility()
    {
        if (CanShow()) { if (!IsOpen()) Open(); }
        else if (IsOpen()) Close();
    }

    /// <summary>UpdateIcon @0x140c04290 (:81): the gift of the next day, null when the day is past the gifts.</summary>
    public GuildStorageItem? NextGift()
    {
        var e = Current;
        if (e == null) return null;
        int day = attend.GetAttendedDays(e);
        return (uint)day < (uint)e.Gifts.Count ? e.Gifts[day] : null;
    }

    /// <summary>FUN_140ce39a0 @0x140ce39a0 (gameeventcli.cpp:530): the counted seconds, the value 0x6a plus FUN_141473560.</summary>
    public int CountedSeconds(AttendGiftEvent e) => values.GetInt(0, CountedSecondsType, e.Id) + SinceSync();

    /// <summary>CMainSystem::FUN_141473560 @0x141473560 (mainsystem.cpp:366): 0 without a sync time or once its day is over, else the seconds from it to now.</summary>
    public int SinceSync()
    {
        long a0 = SyncTime();
        if (a0 == 0) return 0;
        long now = serverTime();
        if (NextDayStart(a0) < now) return 0;
        return now < a0 ? 0 : (int)(now - a0);
    }

    /// <summary>GetNextDayStart @0x14086b330: the next local midnight (the zone offset applied).</summary>
    static long NextDayStart(long t)
    {
        long off = Net.MsTime.CalcZoneOffset;
        long day = (long)Math.Floor((t - off) / 86400.0);
        return (day + 1) * 86400 + off;
    }

    /// <summary>FUN_140ce3a20 @0x140ce3a20 (:542): the popup limit less the counted seconds, 0 when used up.</summary>
    public uint Remaining(AttendGiftEvent e)
    {
        uint used = unchecked((uint)CountedSeconds(e));
        uint max = (uint)e.PopupLimit;
        return used < max ? max - used : 0;
    }

    /// <summary>Unk_IntervalTimer::Check (@0x140268870): due on the first call and then once per interval, re-armed when due.</summary>
    static bool Due(ref uint last, uint now, uint interval)
    {
        if (last != 0 && unchecked(now - last) < interval) return false;
        last = now;
        return true;
    }

    /// <summary>vfunc_72 @0x140c03fd0 (:68): with the movie open, every second: no entry or checked in closes it; used up asks for the check-in, else the countdown shows.</summary>
    public void Tick(uint nowMs)
    {
        if (!IsOpen()) return;
        if (!Due(ref tickLast, nowMs, TickMs)) return;
        var e = Current;
        if (e == null || attend.IsCheckedInToday(e)) { Close(); return; }
        uint remain = Remaining(e);
        if (remain == 0) Request(nowMs);
        else SetTime(remain);
    }

    /// <summary>Request @0x140c04470 (:80): at most every 5 s, with an entry that is not checked in, Attendance mode 0.</summary>
    public void Request(uint nowMs)
    {
        if (!Due(ref requestLast, nowMs, RequestMs)) return;
        if (entries.Count == 0) return;
        if (attend.IsCheckedInToday(Current)) return;
        Send(new AttendanceTimeRequest());
    }

    /// <summary>OnPacket @0x140c04640 (:85): the time sync command 3 re-reads the visibility.</summary>
    public void OnTimeSync(byte command)
    {
        if (command == TimeSyncCommand) RefreshVisibility();
    }

    /// <summary>OnNotify @0x140c04780 (:90): the game scene opening re-reads the visibility.</summary>
    public void OnNotify(int kind)
    {
        if (kind == GameSubScene) RefreshVisibility();
    }

    /// <summary>OnClick @0x140c046a0 (:88): the attendance dialog selects the entry and opens (a closed dialog without the event does nothing).</summary>
    public void OnClick()
    {
        var e = Current;
        if (e == null) return;
        if (attend.SelectRequestedEvent(e.Id)) OpenAttendDialog();
    }
}
