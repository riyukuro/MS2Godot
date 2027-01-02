using System.Globalization;
using System.Text.Json.Nodes;
using Ms2.Net.Packets;
using Ms2.Ui.Launch;

namespace Ms2.Ui.ServerWindows;

/// <summary>
/// The window of the server's rates (docs/live-rates.md), put together from the parts a server's own window has: what counts now, and for
/// an admin the entries to change it. What is pressed becomes a <see cref="RatesRequest"/>; the server checks the right and the numbers.
/// </summary>
public sealed class RatesWindow
{
    const int Days = 14, FineMost = 1000, Coarse = 10;
    const string AtOnce = "now", Always = "a_", Event = "e_";

    readonly LiveRates rates;
    readonly Func<string, string> text;
    readonly TimeZoneInfo zone;
    readonly long now;
    readonly RatesEvent planned;
    Moment start, end;

    public JsonObject Tree { get; }

    public RatesWindow(LiveRates rates, Func<string, string> text, TimeZoneInfo zone)
    {
        (this.rates, this.text, this.zone) = (rates, text, zone);
        (now, planned) = (rates.ServerNow, rates.Event is { } e && e.End > rates.ServerNow ? e : null);
        Tree = new JsonObject { ["title"] = text(LaunchText.RatesTitle) };
        if (!rates.MayChange)
        {
            Tree["parts"] = Standing();
            return;
        }
        Tree["tabs"] = new JsonArray(Tab("now", LaunchText.RatesNow, Standing()), Tab("always", LaunchText.RatesAlways, Lasting()), Tab("event", LaunchText.RatesEvent, Planning()));
        Tree["tab"] = "now";
    }

    JsonObject Tab(string id, string title, JsonArray parts) => new() { ["id"] = id, ["title"] = text(title), ["parts"] = parts };

    // ---- what counts

    JsonArray Standing()
    {
        var parts = new JsonArray(Table());
        if (planned is { } e)
        {
            bool runs = e.Start <= now;
            parts.Add(Text(RestartWords.Fill(text, LaunchText.RatesFromTo, Time(e.Start), Time(e.End)), null));
            parts.Add(new JsonObject
            {
                ["part"] = "countdown", ["text"] = text(runs ? LaunchText.RatesEndsIn : LaunchText.RatesStartsIn),
                ["over"] = text(runs ? LaunchText.RatesEnding : LaunchText.RatesStarting), ["seconds"] = Math.Max(1, (runs ? e.End : e.Start) - now),
            });
            parts.Add(Text(text(LaunchText.RatesLocal), "small"));
        }
        return parts;
    }

    JsonObject Table()
    {
        var columns = new JsonArray(Column(LaunchText.RatesWhat, "left", 3), Column(LaunchText.RatesNow, "right", 1), Column(LaunchText.RatesAlways, "right", 1));
        if (planned != null) columns.Add(Column(LaunchText.RatesEvent, "right", 1));
        var rows = new JsonArray();
        foreach (var (id, name, of) in Kinds)
        {
            var cells = new JsonArray(text(name), RatesWords.Times(of(rates.Now)), RatesWords.Times(of(rates.Always)));
            if (planned != null) cells.Add(RatesWords.Times(of(planned.Rates)));
            rows.Add(new JsonObject { ["id"] = id, ["cells"] = cells, ["mark"] = of(rates.Now) != ServerRateSet.One });
        }
        return new JsonObject { ["part"] = "table", ["id"] = "rates", ["columns"] = columns, ["rows"] = rows };
    }

    static readonly (string Id, string Name, Func<ServerRateSet, int> Of)[] Kinds =
    [
        ("kill", LaunchText.RatesKill, r => r.KillExp), ("quest", LaunchText.RatesQuest, r => r.QuestExp),
        ("meso", LaunchText.RatesMeso, r => r.Meso), ("drop", LaunchText.RatesDrop, r => r.Drop),
    ];

    JsonObject Column(string title, string side, int wide) => new() { ["title"] = text(title), ["side"] = side, ["wide"] = wide };

    static JsonObject Text(string words, string style)
    {
        var part = new JsonObject { ["part"] = "text", ["text"] = words };
        if (style != null) part["style"] = style;
        return part;
    }

    string Time(long at) => RatesWords.Time(at, now, text, zone);

    // ---- an admin's entries

    JsonArray Lasting()
    {
        var parts = new JsonArray(Text(text(LaunchText.RatesPercent), "small"));
        Numbers(parts, Always, rates.Always);
        parts.Add(Buttons("always_go", Button("set", LaunchText.RatesApply, null), Button("one", LaunchText.RatesAllOne, LaunchText.RatesAskAllOne)));
        return parts;
    }

    JsonArray Planning()
    {
        var parts = new JsonArray(Text(text(LaunchText.RatesPercent), "small"));
        Numbers(parts, Event, planned?.Rates ?? rates.Always);
        (start, end) = (new(this, planned?.Start, true), new(this, planned?.End, false));
        parts.Add(Choice("start_day", LaunchText.RatesStartDay, start.Days, start.Day));
        parts.Add(HourOf("start_hour", start));
        parts.Add(Choice("end_day", LaunchText.RatesEndDay, end.Days, end.Day));
        parts.Add(HourOf("end_hour", end));
        parts.Add(Text(text(LaunchText.RatesLocal), "small"));
        var go = Button("set", planned != null ? LaunchText.RatesChangeEvent : LaunchText.RatesStartEvent, null);
        parts.Add(planned != null ? Buttons("event_go", go, Button("end", LaunchText.RatesEndEvent, LaunchText.RatesAskEnd)) : Buttons("event_go", go));
        return parts;
    }

    void Numbers(JsonArray parts, string of, ServerRateSet set)
    {
        foreach (var (id, name, rate) in Kinds)
        {
            int value = rate(set);
            parts.Add(Number(of + id, text(name) + " (%)", ServerRateSet.Min, value > FineMost ? ServerRateSet.Max : FineMost, value % Coarse == 0 ? Coarse : 1, value));
        }
    }

    static JsonObject Number(string id, string name, int min, int max, int step, int value) =>
        new() { ["part"] = "number", ["id"] = id, ["text"] = name, ["min"] = min, ["max"] = max, ["step"] = step, ["value"] = value };

    JsonObject Choice<T>(string id, string name, List<(string Id, string Text, T)> options, string value)
    {
        var choice = new JsonObject
        {
            ["part"] = "choice", ["id"] = id, ["value"] = value,
            ["options"] = new JsonArray([.. options.Select(o => (JsonNode) new JsonObject { ["id"] = o.Id, ["text"] = o.Text })]),
        };
        if (name != null) choice["text"] = text(name);
        return choice;
    }

    // the hour stands right of its day, and is off while the event is to start now
    JsonObject HourOf(string id, Moment of)
    {
        var hour = Choice(id, null, of.Hours, of.Hour);
        hour["beside"] = true;
        if (of.Days[0].Id == AtOnce) (hour["rests_at"], hour["rest"]) = (AtOnce, "--:--");
        return hour;
    }

    /// <summary>What an admin chooses a time from: the day, and the hour of it on the player's own clock. A time that is set already is among
    /// them to the minute, and stays as it is to the second while it is the one chosen.</summary>
    sealed class Moment
    {
        readonly long? set;
        readonly TimeZoneInfo zone;
        public readonly List<(string Id, string Text, DateTime? Day)> Days = [];
        public readonly List<(string Id, string Text, TimeSpan Hour)> Hours = [];
        /// <summary>The options chosen at first.</summary>
        public readonly string Day, Hour;

        public Moment(RatesWindow of, long? set, bool mayBeNow)
        {
            (this.set, zone) = (set, of.zone);
            DateTime local = RatesWords.Local(of.now, zone), today = local.Date;
            DateTime? own = set is { } at ? RatesWords.Local(at, zone) : null;
            if (mayBeNow) Days.Add((AtOnce, of.text(LaunchText.RatesAtOnce), null));
            if (own?.Date < today) Add(own.Value.Date);
            for (int i = 0; i <= RatesWindow.Days; i++) Add(today.AddDays(i));
            if (own?.Date > today.AddDays(RatesWindow.Days)) Add(own.Value.Date);
            for (int i = 0; i < 24; i++) Hours.Add(At(TimeSpan.FromHours(i)));
            if (own is { Minute: > 0 } odd) Hours.Insert(odd.Hour + 1, At(new(odd.Hour, odd.Minute, 0)));
            Day = own is { } day ? IdOf(day) : mayBeNow ? AtOnce : IdOf(today.AddDays(1));
            Hour = At(own is { } hour ? new(hour.Hour, hour.Minute, 0) : TimeSpan.FromHours(Math.Min(23, local.Hour + 1))).Id;

            void Add(DateTime day) => Days.Add((IdOf(day), day == today ? of.text(LaunchText.RatesToday) : day == today.AddDays(1) ? of.text(LaunchText.RatesTomorrow) : RatesWords.Day(day, today, of.text), day));
            static string IdOf(DateTime day) => day.ToString("'d'yyyyMMdd", CultureInfo.InvariantCulture);
            static (string Id, string Text, TimeSpan Hour) At(TimeSpan hour) => (hour.ToString("'h'hhmm", CultureInfo.InvariantCulture), hour.ToString("hh':'mm", CultureInfo.InvariantCulture), hour);
        }

        /// <summary>The time of two options; 0 is now.</summary>
        public long Of(int day, int hour)
        {
            if (day < 0 || day >= Days.Count || hour < 0 || hour >= Hours.Count || Days[day].Day is not { } date) return 0;
            return set is { } at && Days[day].Id == Day && Hours[hour].Id == Hour ? at : RatesWords.Unix(date + Hours[hour].Hour, zone);
        }
    }

    static JsonObject Buttons(string id, params JsonNode[] buttons) => new() { ["part"] = "buttons", ["id"] = id, ["buttons"] = new JsonArray(buttons) };

    JsonObject Button(string id, string name, string ask)
    {
        var button = new JsonObject { ["id"] = id, ["text"] = text(name) };
        if (ask != null) button["ask"] = text(ask);
        return button;
    }

    /// <summary>What a press in this window asks of the server; null for a button it does not have.</summary>
    public RatesRequest Request(string part, string button, IReadOnlyList<(string Part, int Value)> values)
    {
        int Value(string id)
        {
            foreach (var (entry, value) in values) if (entry == id) return value;
            return 0;
        }
        ServerRateSet Set(string of) => new(Value(of + "kill"), Value(of + "quest"), Value(of + "meso"), Value(of + "drop"));
        return (part, button) switch
        {
            ("always_go", "set") => new(RatesAction.Always, Set(Always)),
            ("always_go", "one") => new(RatesAction.AllOne),
            ("event_go", "set") => new(RatesAction.Event, Set(Event), start.Of(Value("start_day"), Value("start_hour")), end.Of(Value("end_day"), Value("end_hour"))),
            ("event_go", "end") => new(RatesAction.NoEvent),
            _ => null,
        };
    }
}

/// <summary>Opens the window of the rates, keeps it as the server tells them, and sends what an admin presses.</summary>
public sealed class RatesPanel
{
    readonly LiveRates rates;
    readonly ServerWindowState windows;
    readonly Func<string, string> text;
    readonly TimeZoneInfo zone;
    RatesWindow window;
    HeldWindow held;
    int unanswered;     // presses the server has yet to answer

    public RatesPanel(LiveRates rates, ServerWindowState windows, Func<string, string> text, TimeZoneInfo zone)
    {
        (this.rates, this.windows, this.text, this.zone) = (rates, windows, text, zone);
        rates.Told += Told;
    }

    public bool IsOpen => held != null && windows.Shown == held;

    public void Open()
    {
        if (IsOpen || !rates.Known) return;
        window = new RatesWindow(rates, text, zone);
        held = windows.ShowOwn(window.Tree, (part, _, button, values) =>
        {
            if (window.Request(part, button, values) is not { } request) return;
            unanswered++;
            rates.Send(request);
        });
    }

    void Told(RatesMessage message)
    {
        // words nobody asked for are not shown: this window is the client's own, and does not say that a server speaks in it
        bool answered = message is { Kind: RatesKind.Answer } && unanswered > 0;
        unanswered = message == null ? 0 : answered ? unanswered - 1 : unanswered;
        if (!IsOpen)
        {
            held = null;
            if (message is { Kind: RatesKind.Open }) Open();
            return;
        }
        if (message == null) { windows.Close(); held = null; return; }
        window = new RatesWindow(rates, text, zone);
        windows.RenewOwn(held, window.Tree, afresh: answered && message.Done);
        if (answered) windows.AnswerOwn(held, message.Message, message.Done);
    }
}
