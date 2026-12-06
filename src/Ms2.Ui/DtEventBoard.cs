using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// What UIDTEventDialog (0x4f01, client/ms2/uidteventdialog.cpp) reads outside its movie: the held DTReward events (CUserEventManager's
/// DTReward map), the character's user values of each event (type 0x2be the step, 700 the step's start time, 0x2bd the seconds already
/// done; list 1 for an event with the "last" flag m_b33, else list 0) and the local player's level.
/// </summary>
public sealed class DtEventBoard
{
    /// <summary>The user value types (vfunc_84 @0x140f36620): the step index, the step's start time (int64), the seconds already done.</summary>
    public const int StepType = 0x2be, StartType = 700, ElapsedType = 0x2bd;
    /// <summary>vfunc_84's vibrate limit (remaining seconds) for a new item, vfunc_85/87's for an update.</summary>
    public const int NewVibrateLimit = 10, UpdateVibrateLimit = 1;

    public Func<IReadOnlyList<DtRewardEvent>> Events = () => Array.Empty<DtRewardEvent>();
    public GameEventUserValues Values;
    public Func<long> ServerNow = () => 0;
    public Func<int> Level = () => 1;

    /// <summary>CUserEventManager::HasDTReward (@0x1408d7e60): an event whose level the player has reached.</summary>
    public bool HasReward(int level)
    {
        foreach (var e in Events()) if (e.Level <= level) return true;
        return false;
    }

    /// <summary>The user value list of an event: DAT_143ab3010 (list 1) with m_b33, else DAT_143ab2fc0 (list 0).</summary>
    public static int ListOf(DtRewardEvent e) => e.B33 ? 1 : 0;

    /// <summary>The event's current step index (user value 0x2be).</summary>
    public uint StepOf(DtRewardEvent e) => (uint)Values.GetInt(ListOf(e), StepType, e.Id);

    /// <summary>The step's state as vfunc_84/85/87 compute it: the start (the value 700, now when 0), the seconds done (0x2bd plus the time since
    /// the start, wrapped as the client's unsigned add, at most the step's seconds), the time left, the gauge percent and the vibrate flag.</summary>
    public readonly record struct Progress(long Start, uint Elapsed, uint Remain, int Gauge, bool Vibrate);

    public Progress ProgressOf(DtRewardEvent e, DtRewardStep step, int vibrateLimit)
    {
        int list = ListOf(e);
        long start = Values.GetInt64(list, StartType, e.Id);
        uint elapsed = (uint)Values.GetInt(list, ElapsedType, e.Id);
        long now = ServerNow();
        if (start == 0) start = now;
        elapsed = unchecked(elapsed + (uint)(now - start));
        if (elapsed > step.B) elapsed = step.B;
        uint remain = step.B > elapsed ? step.B - elapsed : 0;
        float g = (float)elapsed * (100.0f / (float)step.B);
        int gauge = float.IsFinite(g) && g < 2147483648.0f && g >= -2147483648.0f ? (int)g : int.MinValue;
        return new Progress(start, elapsed, remain, gauge, remain <= vibrateLimit);
    }

    /// <summary>FormatTimeSpan (@0x140f388c0): "{hours:02}:{minutes:02}:{seconds:02}" of a CTimeSpan (the hours are the part of the day).</summary>
    public static string FormatTimeSpan(uint seconds) => $"{seconds / 3600 % 24:00}:{seconds / 60 % 60:00}:{seconds % 60:00}";

    /// <summary>IsEarlierDay (the calendar day changed between the two times): CMsTime days, the zone the server gave, not the PC's.</summary>
    public static bool IsEarlierDay(long earlier, long later) =>
        Ms2.Net.MsTime.LocalTm(earlier).Date < Ms2.Net.MsTime.LocalTm(later).Date;
}
