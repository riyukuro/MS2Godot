using Ms2.Formats.World;
using Ms2.Net;
using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// What UILongTermAttendGiftDialog (0x4f98, client/ms2/uilongtermattendgiftdialog.cpp) reads of the running long term attendance event
/// (LongTermAttendGiftContext, CGameRule::GetLongTermAttendGift) and of the character's user values: the points (0xa8d), the attended day
/// count (0xa8e) and the claimed days (0xa8c, "1,2,3"), all of the event's id (global list 0). Every function is the client's own: GetDayState
/// (@0x140c6d040), GetMissedDayCount (@0x140c6d130), GetDayStateFrame (@0x140c6d200), GetItemIconPath (@0x140c6d390).
/// </summary>
public sealed class LongTermAttendState
{
    /// <summary>The most days the catch up counts (GetMissedDayCount's 0x50).</summary>
    public const int MaxCatchUpDays = 0x50;
    /// <summary>The user value types: points, attended day count, claimed days (GetAttendPoint, FUN_140c6d570, GetClaimedDays).</summary>
    public const int PointsType = 0xa8d, AttendedType = 0xa8e, ClaimedType = 0xa8c;

    readonly Func<LongTermAttendEvent> current;
    readonly GameEventUserValues values;
    readonly Func<long> serverNow;
    readonly Func<int, string> iconOf;

    public LongTermAttendState(Func<LongTermAttendEvent> current, GameEventUserValues values, Func<long> serverNow, Func<int, string> iconOf)
    {
        this.current = current;
        this.values = values;
        this.serverNow = serverNow ?? (() => 0);
        this.iconOf = iconOf ?? (_ => "");
    }

    /// <summary>LoadEvent (@0x140c6cbf0): the held event, null without one.</summary>
    public LongTermAttendEvent Event => current();

    /// <summary>GetAttendPoint (@0x140c6d520): the user value 0xa8d of the event.</summary>
    public int AttendPoint => Event is { } e ? values.GetInt(0, PointsType, e.Id) : 0;

    /// <summary>FUN_140c6d570: the attended day count, the user value 0xa8e of the event.</summary>
    public int Attended => Event is { } e ? values.GetInt(0, AttendedType, e.Id) : 0;

    /// <summary>GetClaimedDays: the user value 0xa8c, a comma separated list of days.</summary>
    public string ClaimedDays => Event is { } e ? values.GetString(0, ClaimedType, e.Id) ?? "" : "";

    /// <summary>GetEventTag.</summary>
    public string Tag => Event?.Tag ?? "";

    /// <summary>GetDayState (@0x140c6d040): 2 for a claimed day, 1 for an attended day not claimed, else 0.</summary>
    public int GetDayState(int day)
    {
        foreach (var part in ClaimedDays.Split(','))
            if (part.Length != 0 && ReservedWords.Atoi(part) == day) return 2;
        return (uint)day <= (uint)Attended ? 1 : 0;
    }

    /// <summary>GetMissedDayCount (@0x140c6d130): the days since the event began (the begin day counts, GetDaysBetweenDays + 1), at most
    /// <see cref="MaxCatchUpDays"/>, less the attended days; 0 when those are as many.</summary>
    public int GetMissedDayCount()
    {
        if (Event is not { } e) return 0;
        int days = DaysBetweenDays(e.Begin, serverNow()) + 1;
        uint limit = (uint)Math.Min(MaxCatchUpDays, days);
        uint cur = (uint)Attended;
        return (int)(cur < limit ? limit - cur : 0);
    }

    /// <summary>GetDaysBetweenDays (timeutil.cpp:548): both times cut to their calendar day (the client's zone), the whole days between.</summary>
    public static int DaysBetweenDays(long from, long to) => (int)(MsTime.LocalTm(to).Date - MsTime.LocalTm(from).Date).TotalDays;

    /// <summary>GetDayStateFrame (@0x140c6d200): "complete" up to the attended days, "release" for the catch up days after them, else
    /// "disable"; "_reward" is added when a reward row is for that day.</summary>
    public string GetDayStateFrame(int day, int cur, int catchUp)
    {
        string state = (uint)day <= (uint)cur ? "complete" : (uint)day <= (uint)(cur + catchUp) ? "release" : "disable";
        if (Event is { } e)
            foreach (var r in e.Rewards)
                if (r.Count == day) return state + "_reward";
        return state;
    }

    /// <summary>GetItemIconPath (@0x140c6d390): "" for item 0 or an unknown item.</summary>
    public string ItemIconPath(int itemId) => itemId == 0 ? "" : iconOf(itemId) ?? "";
}
