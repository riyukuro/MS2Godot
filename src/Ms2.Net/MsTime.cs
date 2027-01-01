namespace Ms2.Net;

/// <summary>
/// CMsTime's time zone (commonfiles/mstime.cpp): the zone the server gives the client (CMsTime::SetTimeZone, from
/// CNetworkService::OnTimeSyncResponse kinds 0 and 1, or a result-7 LoginResult). Dates the client shows come from
/// CMsTime::GetLocalTm: gmtime of the time minus CalcZoneOffset (the zone seconds minus the daylight hours). The zone is
/// the seconds west of UTC (KST -32400); until the server sends one it is 0, so dates are UTC.
/// </summary>
public static class MsTime {
    public static bool ZoneSet { get; private set; }
    public static int ZoneSeconds { get; private set; }
    public static int DstHours { get; private set; }

    /// <summary>CMsTime::SetTimeZone(zoneSeconds, dstHours).</summary>
    public static void SetTimeZone(int zoneSeconds, int dstHours) {
        ZoneSet = true;
        ZoneSeconds = zoneSeconds;
        DstHours = dstHours;
    }

    /// <summary>The zone state: whether a zone was set, its seconds and the daylight hours.</summary>
    public readonly record struct State(bool Set, int Seconds, int Dst);

    /// <summary>The zone state now, to put back with <see cref="Restore"/> (the zone is process-wide).</summary>
    public static State Save() => new(ZoneSet, ZoneSeconds, DstHours);

    /// <summary>Puts back a zone state from <see cref="Save"/>, including "no zone set yet".</summary>
    public static void Restore(State s) {
        ZoneSet = s.Set;
        ZoneSeconds = s.Seconds;
        DstHours = s.Dst;
    }

    /// <summary>CMsTime::CalcZoneOffset: zone seconds - dst hours * 3600.</summary>
    public static long CalcZoneOffset => ZoneSeconds - DstHours * 3600L;

    /// <summary>CMsTime::GetLocalTm of a Unix time: the calendar time the client shows for it.</summary>
    public static DateTime LocalTm(long unixSeconds) => DateTimeOffset.FromUnixTimeSeconds(unixSeconds - CalcZoneOffset).UtcDateTime;

    const long LastSecond = 32535215999;   // 3000-12-31 23:59:59, the last _gmtime64_s knows; the first is 0

    /// <summary>CMsTime::GetYear, GetMonth, GetDay, GetHour, GetMinute and GetSecond (@0x1406c4dc0-, mstime.cpp:161-223) of a time the
    /// server sent: one outside the calendar has the date 0, 0, 0 and the clock -1, -1, -1.</summary>
    public static (int Year, int Month, int Day, int Hour, int Minute, int Second) Parts(long unixSeconds) {
        if (unchecked(unixSeconds - CalcZoneOffset) is < 0 or > LastSecond) return (0, 0, 0, -1, -1, -1);
        DateTime t = LocalTm(unixSeconds);
        return (t.Year, t.Month, t.Day, t.Hour, t.Minute, t.Second);
    }

    /// <summary>IsNotRecentDayChange (@0x14086ace0, timeutil.cpp:344): 1 for no time; 0 for a time not before now; 0 for one
    /// at most a day before now on the same calendar day (CMsTime, the server's zone); else 1.</summary>
    public static int IsNotRecentDayChange(long time, long now) {
        if (time != 0) {
            long diff = now - time;
            if (diff <= 0) return 0;
            if (diff <= 86400) {
                DateTime a = LocalTm(time), b = LocalTm(now);
                int dayA = a.Year * 10000 + a.Month * 100 + a.Day, dayB = b.Year * 10000 + b.Month * 100 + b.Day;
                if (dayA == 0 || dayB == 0) return 0;
                if (dayA == dayB) return 0;
            }
        }
        return 1;
    }
}
