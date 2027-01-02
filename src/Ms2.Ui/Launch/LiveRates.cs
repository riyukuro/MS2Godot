using System.Globalization;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.ServerWindows;

namespace Ms2.Ui.Launch;

/// <summary>What the rates have to say in the chat.</summary>
public enum RatesSay
{
    /// <summary>The player came to a server whose rates are not 1x.</summary>
    Stand,
    /// <summary>They are others than was said.</summary>
    Changed,
    /// <summary>They are 1x again.</summary>
    Ended,
}

/// <summary>
/// The rates of the server the player is on, as the server told them last (docs/live-rates.md). Nothing here changes an amount the server
/// gives; it is what the client shows. It has no looks and no connection of its own.
/// </summary>
public sealed class LiveRates
{
    /// <summary>Seconds that only go forward.</summary>
    public Func<double> Clock = () => Environment.TickCount64 / 1000.0;
    /// <summary>Sends to the game server.</summary>
    public Action<IOutPacket> Send = _ => { };
    /// <summary>Null while there is no chat to say it in: <see cref="SayHeld"/> says it once there is.</summary>
    public Action<RatesSay> Say;
    /// <summary>The server told its rates; null when they are gone with the connection.</summary>
    public event Action<RatesMessage> Told;

    /// <summary>So many changes are taken at once, and then one a second.</summary>
    public const int AtOnce = 8;
    /// <summary>Seconds in which a window may follow a command.</summary>
    public const double AskWait = 10;

    RatesMessage last;
    double takenAt;
    ServerRateSet? said;        // what the player knows of
    ServerRateSet? folded;
    RatesMessage waiting;       // more came at once than is taken: the newest of it
    double waitingAt;
    double room = AtOnce, roomAt = double.NegativeInfinity, askedAt = double.NegativeInfinity;

    /// <summary>What did not read, for the log.</summary>
    public readonly ServerTrouble Trouble;

    public LiveRates() => Trouble = new(() => Clock());

    /// <summary>The server has told its rates.</summary>
    public bool Known => last != null;
    /// <summary>The rates that count now; 1x as long as no server says otherwise.</summary>
    public ServerRateSet Now => last?.Now ?? ServerRateSet.AllOne;
    public ServerRateSet Always => last?.Always ?? ServerRateSet.AllOne;
    public RatesEvent Event => last?.Event;
    /// <summary>The window has entries: the player is an admin, by the server's word.</summary>
    public bool MayChange => last is { MayChange: true };
    /// <summary>Unix seconds of the server's clock.</summary>
    public long ServerNow => last == null ? 0 : last.ServerNow + (long) Math.Max(0, Clock() - takenAt);
    /// <summary>When the rates of now end; null when they last.</summary>
    public long? Until => last is { Event: { } e } m && e.Start <= m.ServerNow && m.ServerNow < e.End ? e.End : null;
    /// <summary>The factors for the amounts in the quests' texts, which the client counts itself.</summary>
    public (float Exp, float Meso) QuestFactors => (Now.QuestExp / 100f, Now.Meso / 100f);
    /// <summary>The line on the screen stands: rates that are not 1x, which the player has not put away.</summary>
    public bool Shown => !Now.IsOne && folded != Now;

    /// <summary>The player sent a command: its answer may open the window.</summary>
    public void Asked() => askedAt = Clock();

    public void Take(RatesMessage message)
    {
        double now = Clock();
        if (message.Kind == RatesKind.Open)
        {
            if (now - askedAt > AskWait) message = message with { Kind = RatesKind.State };
            askedAt = double.NegativeInfinity;
        }
        // the window still has to open, or to hear the answer
        if (waiting != null && message.Kind == RatesKind.State) message = message with { Kind = waiting.Kind, Done = waiting.Done, Message = waiting.Message };
        (waiting, waitingAt) = (message, now);
        Tick();
    }

    /// <summary>Each frame: what came faster than it is taken gets its turn.</summary>
    public void Tick()
    {
        if (waiting == null) return;
        double now = Clock();
        (room, roomAt) = (Math.Min(AtOnce, room + Math.Max(0, now - roomAt)), now);
        if (room < 1) return;
        room--;
        var message = waiting;
        waiting = null;
        Count(message, waitingAt);
    }

    void Count(RatesMessage message, double at)
    {
        last = message;
        takenAt = at;
        if (folded != Now) folded = null;
        SayHeld();
        Told?.Invoke(message);
    }

    /// <summary>A server without the extension, or none.</summary>
    public void Clear()
    {
        waiting = null;
        if (last == null) return;
        (last, said, folded) = (null, null, null);
        Told?.Invoke(null);
    }

    /// <summary>The player puts the line away: it comes again when the rates change.</summary>
    public void Fold() => folded = Now;

    /// <summary>Says what the player does not know yet.</summary>
    public void SayHeld()
    {
        if (Say == null || !Known || said == Now) return;
        RatesSay what = Now.IsOne ? RatesSay.Ended : said == null ? RatesSay.Stand : RatesSay.Changed;
        bool news = said != null || !Now.IsOne;     // that a server has the usual rates is none
        said = Now;
        if (news) Say(what);
    }
}

/// <summary>The words of the rates.</summary>
public static class RatesWords
{
    /// <summary>150 percent as 1.5x.</summary>
    public static string Times(int percent) => (percent / 100m).ToString("0.##", CultureInfo.InvariantCulture) + "x";

    /// <summary>Those that are not 1x, one row each: "Experience" and "2x". Both kinds of experience stand in one row when they are the same.</summary>
    public static List<(string Name, string Value)> Rows(ServerRateSet rates, Func<string, string> text)
    {
        var rows = new List<(string, string)>(4);
        void Add(string key, int percent) { if (percent != ServerRateSet.One) rows.Add((text(key), Times(percent))); }
        if (rates.KillExp == rates.QuestExp) Add(LaunchText.RatesExp, rates.KillExp);
        else
        {
            Add(LaunchText.RatesKill, rates.KillExp);
            Add(LaunchText.RatesQuest, rates.QuestExp);
        }
        Add(LaunchText.RatesMeso, rates.Meso);
        Add(LaunchText.RatesDrop, rates.Drop);
        return rows;
    }

    /// <summary>The same in one line: "Experience 2x, Mesos 1.5x".</summary>
    public static string List(ServerRateSet rates, Func<string, string> text) => string.Join(", ", Rows(rates, text).Select(r => r.Name + " " + r.Value));

    /// <summary>The line of the chat.</summary>
    public static string Of(RatesSay what, LiveRates rates, Func<string, string> text, TimeZoneInfo zone)
    {
        if (what == RatesSay.Ended) return text(LaunchText.RatesEnded);
        string list = List(rates.Now, text);
        return rates.Until is { } until
            ? RestartWords.Fill(text, what == RatesSay.Stand ? LaunchText.RatesStandUntil : LaunchText.RatesChangedUntil, list, Time(until, rates.ServerNow, text, zone))
            : RestartWords.Fill(text, what == RatesSay.Stand ? LaunchText.RatesStand : LaunchText.RatesChanged, list);
    }

    /// <summary>A time on the player's own clock: 18:00 today, Sat 18:00 in the days up to the same weekday again, and with its date else.</summary>
    public static string Time(long at, long now, Func<string, string> text, TimeZoneInfo zone)
    {
        DateTime time = Local(at, zone), today = Local(now, zone).Date;
        string hour = time.ToString("HH:mm", CultureInfo.InvariantCulture);
        int days = (time.Date - today).Days;
        return days == 0 ? hour : (days is > 0 and < 7 && Weekday(time, text) is { } name ? name : Day(time, today, text)) + " " + hour;
    }

    /// <summary>Sat 01-02, and in another year than today's Sat 2028-01-01.</summary>
    public static string Day(DateTime day, DateTime today, Func<string, string> text)
    {
        string date = day.ToString(day.Year == today.Year ? "MM-dd" : "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return Weekday(day, text) is { } name ? name + " " + date : date;
    }

    static string Weekday(DateTime day, Func<string, string> text) => text(LaunchText.RatesDays).Split(' ') is { Length: 7 } names ? names[(int) day.DayOfWeek] : null;

    public static DateTime Local(long at, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(at), zone).DateTime;
    public static long Unix(DateTime local, TimeZoneInfo zone) => new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), zone.GetUtcOffset(local)).ToUnixTimeSeconds();
}
