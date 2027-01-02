using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Launch;
using Ms2.Ui.ServerWindows;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>What the client shows of a server's live rates, and what an admin's window asks for (docs/live-rates.md).</summary>
public class LiveRatesTests
{
    internal static readonly ServerRateSet One = ServerRateSet.AllOne, Double = new(200, 200, 200, 200), Mixed = new(300, 150, 100, 1000);
    internal static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(-6), "t", "t");
    /// <summary>Friday 2027-01-01 12:30 on the player's clock.</summary>
    internal const long Noon = 1_798_828_200;
    const long Hour = 3600, Day = 24 * Hour;

    internal static RatesMessage State(ServerRateSet always, RatesEvent planned = null, bool may = false, RatesKind kind = RatesKind.State, string answer = "", bool done = true, long now = Noon) =>
        new(kind, done, answer, may, always, planned, now, planned != null && planned.Start <= now && now < planned.End ? planned.Rates : always);
    static RatesEvent Weekend(long start = Noon - Hour, long end = Noon + 2 * Day) => new(Double, start, end);

    sealed class Rig
    {
        public double Now = 100;
        public readonly List<string> Said = [];
        public readonly List<IOutPacket> Sent = [], ToServer = [];
        public readonly LiveRates Rates;
        public readonly ServerWindowState Windows;
        public readonly RatesPanel Panel;
        public bool Covered;

        public Rig(bool chat = true)
        {
            Rates = new() { Clock = () => Now, Send = Sent.Add };
            if (chat) Chat();
            Windows = new(ToServer.Add, () => "en", () => Now) { Covered = () => Covered };
            Panel = new(Rates, Windows, English, Zone);
        }

        public void Chat() => Rates.Say = what => Said.Add(RatesWords.Of(what, Rates, English, Zone));
        public string[] Took() { var said = Said.ToArray(); Said.Clear(); return said; }
        public void Press(string part, string button) => Windows.Press(part, "", button);
    }

    static string English(string key) => LaunchText.Of(key, k => OwnTexts.English.GetValueOrDefault(k));

    // ---- the chat

    [Test]
    public void TheUsualRatesAreNoNews()
    {
        var r = new Rig();
        r.Rates.Take(State(One));
        Assert.That((r.Took(), r.Rates.Shown, r.Rates.QuestFactors), Is.EqualTo((Array.Empty<string>(), false, (1f, 1f))));
        r.Rates.Take(State(Double));
        Assert.That((r.Took().Length, r.Rates.Shown, r.Rates.QuestFactors), Is.EqualTo((1, true, (2f, 2f))));
        r.Rates.Take(State(Double));
        Assert.That(r.Took(), Is.Empty, "the next channel says the same");
        r.Rates.Take(State(One));
        Assert.That((r.Took(), r.Rates.Shown, r.Rates.QuestFactors), Is.EqualTo((new[] { English(LaunchText.RatesEnded) }, false, (1f, 1f))));
    }

    [Test]
    public void WhatCameBeforeTheChatIsSaidInIt()
    {
        var r = new Rig(chat: false);
        r.Rates.Take(State(One, Weekend()));
        r.Rates.Take(State(Mixed));
        r.Chat();
        r.Rates.SayHeld();
        r.Rates.SayHeld();
        string[] said = r.Took();
        Assert.That(said, Has.Length.EqualTo(1));
        Assert.That(said[0], Does.Contain(RatesWords.List(Mixed, English)));
    }

    [Test]
    public void ARunningEventIsSaidWithItsEndAndAPlannedOneIsNot()
    {
        var r = new Rig();
        r.Rates.Take(State(One, Weekend(start: Noon + Hour)));
        Assert.That((r.Took(), r.Rates.Until), Is.EqualTo((Array.Empty<string>(), (long?) null)));
        r.Rates.Take(State(One, Weekend()));
        Assert.That(r.Rates.Until, Is.EqualTo(Noon + 2 * Day));
        Assert.That(r.Took().Single(), Does.Contain("Sun 12:30"));
    }

    [Test]
    public void AnotherServerStartsAnew()
    {
        var r = new Rig();
        r.Rates.Take(State(Double));
        r.Rates.Clear();
        Assert.That((r.Rates.Known, r.Rates.Now, r.Rates.QuestFactors, r.Rates.Shown), Is.EqualTo((false, One, (1f, 1f), false)));
        r.Took();
        r.Rates.Take(State(One));
        Assert.That(r.Took(), Is.Empty, "not the end of the last server's");
    }

    [Test]
    public void TheLinePutAwayComesWithOtherRates()
    {
        var r = new Rig();
        r.Rates.Take(State(Double));
        r.Rates.Fold();
        r.Rates.Take(State(Double));
        Assert.That(r.Rates.Shown, Is.False);
        r.Rates.Take(State(Mixed));
        Assert.That(r.Rates.Shown, Is.True);
        r.Rates.Take(State(Double));
        Assert.That(r.Rates.Shown, Is.True, "they came anew");
    }

    [Test]
    public void TheQuestsTextsTakeTheirOwnRates()
    {
        var r = new Rig();
        r.Rates.Take(State(new(1000, 150, 250, 300)));
        Assert.That(r.Rates.QuestFactors, Is.EqualTo((1.5f, 2.5f)));
    }

    [Test]
    public void TheServersClockGoesOnWithOurs()
    {
        var r = new Rig();
        r.Rates.Take(State(One));
        r.Now += 90.9;
        Assert.That(r.Rates.ServerNow, Is.EqualTo(Noon + 90));
    }

    // ---- a server that means no good

    [Test]
    public void AFloodOfChangesIsTakenAFewTimesASecondAndTheLastOneCounts()
    {
        var r = new Rig();
        int told = 0;
        r.Rates.Told += _ => told++;
        for (int i = 0; i < 1000; i++)
        {
            r.Now += 0.01;
            r.Rates.Take(State(One with { Drop = 101 + i % 800 }));
            r.Rates.Tick();
        }
        Assert.That(told, Is.EqualTo(LiveRates.AtOnce + 10).Within(1), "in ten seconds");
        Assert.That(r.Took(), Has.Length.EqualTo(told), "the chat says no more than that");
        r.Rates.Take(State(Mixed));
        r.Now += 1;
        r.Rates.Tick();
        Assert.That(r.Rates.Now, Is.EqualTo(Mixed));
        told = 0;
        r.Now += 60;
        r.Rates.Tick();
        Assert.That(told, Is.Zero, "nothing waits");
    }

    [Test]
    public void AChangeThatWaitsKeepsItsClockAndGoesWithItsServer()
    {
        var r = new Rig();
        for (int i = 0; i < 100; i++) r.Rates.Take(State(Double));
        r.Rates.Take(State(Mixed, now: Noon + Hour));
        Assert.That(r.Rates.Now, Is.EqualTo(Double));
        r.Now += 30;
        r.Rates.Tick();
        Assert.That((r.Rates.Now, r.Rates.ServerNow), Is.EqualTo((Mixed, Noon + Hour + 30)));

        for (int i = 0; i < 100; i++) r.Rates.Take(State(Double));
        r.Rates.Clear();
        r.Now += 30;
        r.Rates.Tick();
        Assert.That((r.Rates.Known, r.Rates.Now), Is.EqualTo((false, One)), "nothing of a server that is left");
    }

    [Test]
    public void AnAnswerThatWaitsIsStillOneAfterTheNextState()
    {
        var r = new Rig();
        r.Rates.Take(State(One, may: true));
        r.Panel.Open();
        r.Press("always_go", "set");
        for (int i = 0; i < 100; i++) r.Rates.Take(State(Double, may: true));
        r.Rates.Take(State(Mixed, may: true, kind: RatesKind.Answer, done: false, answer: "No."));
        r.Rates.Take(State(Double, may: true));
        r.Now += 1;
        r.Rates.Tick();
        Assert.That(((r.Windows.Shown.Line?.Text as ServerText.Plain)?.Value, r.Rates.Now), Is.EqualTo(("No.", Double)));
    }

    /// <summary>The last time that is read, at both ends of the world's clocks: the days an admin chooses from go on after it.</summary>
    [TestCase(-12)] [TestCase(14)]
    public void TheLastTimeThatIsReadStillHasAWindow(int hours)
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("z", TimeSpan.FromHours(hours), "z", "z");
        var rates = new LiveRates { Clock = () => 0 };
        foreach (long now in new[] { 0, Noon, RatesMessage.LastSecond })
            foreach (bool may in new[] { false, true })
            {
                rates.Take(State(One, new(Double, 0, RatesMessage.LastSecond), may, now: now));
                Assert.That(() => WindowReader.Window(new RatesWindow(rates, English, zone).Tree, own: true), Throws.Nothing);
                Assert.That(() => RatesWords.Of(RatesSay.Stand, rates, English, zone), Throws.Nothing);
            }
    }

    [Test]
    public void TheServerOpensTheWindowOnlyAfterACommand()
    {
        var r = new Rig();
        r.Rates.Take(State(One, kind: RatesKind.Open));
        Assert.That((r.Panel.IsOpen, r.Rates.Known), Is.EqualTo((false, true)), "nobody asked; the state counts");
        r.Rates.Asked();
        r.Rates.Take(State(Double));
        Assert.That(r.Panel.IsOpen, Is.False);
        r.Now += LiveRates.AskWait - 1;
        r.Rates.Take(State(One, kind: RatesKind.Open));
        Assert.That(r.Panel.IsOpen, Is.True);
        r.Windows.Close();
        r.Rates.Take(State(One, kind: RatesKind.Open));
        Assert.That(r.Panel.IsOpen, Is.False, "once for each command");
        r.Rates.Asked();
        r.Now += LiveRates.AskWait + 1;
        r.Rates.Take(State(One, kind: RatesKind.Open));
        Assert.That(r.Panel.IsOpen, Is.False, "long ago");
    }

    [Test]
    public void OnlyAnAnswerToAPressIsShown()
    {
        var r = new Rig();
        r.Rates.Take(State(One, may: true));
        r.Panel.Open();
        var held = r.Windows.Shown;
        held.Enter("a_kill", 300);
        r.Rates.Take(State(One, may: true, kind: RatesKind.Answer, answer: "Words nobody asked for."));
        Assert.That(held.Line, Is.Null);
        r.Press("always_go", "set");
        Assert.That(((RatesRequest) r.Sent.Single()).Rates.KillExp, Is.EqualTo(300), "what was entered stays");
        r.Now += ServerWindowState.AnswerWait + 1;
        r.Windows.Tick();
        r.Rates.Take(State(One, may: true, kind: RatesKind.Answer, done: false, answer: "No world."));
        Assert.That((held.Line?.Text as ServerText.Plain)?.Value, Is.EqualTo("No world."), "a late one too");
        r.Now += ServerWindowState.LineStands + 1;
        r.Windows.Tick();
        r.Rates.Take(State(One, may: true, kind: RatesKind.Answer, answer: "And another."));
        Assert.That(held.Line, Is.Null);
    }

    // ---- the words

    [TestCase(10, "0.1x")] [TestCase(100, "1x")] [TestCase(150, "1.5x")] [TestCase(125, "1.25x")] [TestCase(10000, "100x")]
    public void APercentIsAFactor(int percent, string shown) => Assert.That(RatesWords.Times(percent), Is.EqualTo(shown));

    [Test]
    public void OnlyWhatIsNotOneIsListed()
    {
        static string Key(string key) => key;
        Assert.That(RatesWords.List(One, Key), Is.Empty);
        Assert.That(RatesWords.List(Double with { Drop = 100 }, Key), Is.EqualTo($"{LaunchText.RatesExp} 2x, {LaunchText.RatesMeso} 2x"));
        Assert.That(RatesWords.List(Mixed, Key), Is.EqualTo($"{LaunchText.RatesKill} 3x, {LaunchText.RatesQuest} 1.5x, {LaunchText.RatesDrop} 10x"));
        Assert.That(RatesWords.List(One with { QuestExp = 50 }, Key), Is.EqualTo($"{LaunchText.RatesQuest} 0.5x"));
    }

    [Test]
    public void ATimeIsOnThePlayersClockWithItsDayWhenItIsAnother()
    {
        string At(long time, long now = Noon) => RatesWords.Time(time, now, English, Zone);
        Assert.That((At(Noon + Hour), At(Noon - 12 * Hour)), Is.EqualTo(("13:30", "00:30")), "today");
        Assert.That((At(Noon + Day), At(Noon + 6 * Day)), Is.EqualTo(("Sat 12:30", "Thu 12:30")), "the weekday says which day");
        Assert.That(At(Noon + 7 * Day), Is.EqualTo("Fri 01-08 12:30"), "today's weekday again is not today");
        Assert.That(At(Noon - Day), Is.EqualTo("Thu 2026-12-31 12:30"), "a day that is past, and another year");
        Assert.That(At(Noon, Noon + Day), Is.EqualTo("Fri 01-01 12:30"), "a day that is past");
        Assert.That(At(Noon + 365 * Day), Is.EqualTo("Sat 2028-01-01 12:30"));
        Assert.That(At(Noon, Noon - Day), Is.EqualTo("Fri 12:30"), "over the new year too");
        Assert.That(RatesWords.Unix(RatesWords.Local(Noon, Zone), Zone), Is.EqualTo(Noon));
    }

    // ---- the window

    static IEnumerable<RatesMessage> Every() =>
    [
        State(One), State(Mixed), State(One, Weekend()), State(Mixed, Weekend(start: Noon + 300 * Day, end: Noon + 365 * Day)),
        State(One, may: true), State(Mixed, may: true), State(new(10000, 10, 2345, 15), Weekend(), may: true), State(One, Weekend(start: Noon + Hour), may: true),
    ];

    static IEnumerable<string> Folders => OwnTexts.Languages.Select(l => l.Folder);

    /// <summary>The window is held to the same limits as a server's: in every state, in every language, on the desktop and on a phone.</summary>
    [TestCaseSource(nameof(Folders))]
    public void TheWindowReadsAndFitsInEveryLanguage(string folder)
    {
        var table = OwnTexts.Of(folder);
        string Words(string key) => LaunchText.Of(key, k => table.GetValueOrDefault(k));
        foreach (var message in Every())
            foreach (bool phone in new[] { false, true })
            {
                var rates = new LiveRates { Clock = () => 0 };
                rates.Take(message);
                var tree = new RatesWindow(rates, Words, Zone).Tree;
                var rig = new ServerWindowLayoutTests.Rig(tree.ToJsonString(), phone ? 560 : 400, phone ? new() { Columns = 3 } : null, own: true);
                Assert.That(rig.View.Tabs, Is.EqualTo(message.MayChange ? 3 : 0));
                for (int t = 0; t < Math.Max(1, rig.View.Tabs); t++)
                {
                    rig.View.ShowTab(t);
                    Assert.That(rig.Blocks, Is.Not.Empty);
                    rig.Fits();
                }
                if (!message.MayChange) continue;
                foreach (string choice in new[] { "start_day", "end_day", "end_hour" })
                {
                    var (block, field) = rig.Blocks.SelectMany(b => b.Pieces.Select(p => (b, p))).First(x => x.p.Kind == ServerPieceKind.Field && (x.p.Part ?? x.b.Part) == choice);
                    rig.View.Press(block, field);
                    Assert.That(rig.Blocks.Any(b => b.Part == choice && b.Pieces.Any(p => p.Kind == ServerPieceKind.Option)), Is.True, choice + " is open");
                    rig.Fits();
                }
            }
    }

    static (ServerPiece Day, ServerPiece Hour) Row(ServerWindowLayoutTests.Rig rig, string day) =>
        rig.Blocks.First(b => b.Part == day && b.Pieces.Any(p => p.Kind == ServerPieceKind.Field)).Pieces.Where(p => p.Kind == ServerPieceKind.Field).ToList() is [var a, var b] ? (a, b) : default;

    /// <summary>A start and an end take a row each: the day and its hour side by side, and no hour while the event is to start now.</summary>
    [Test]
    public void ADayAndItsHourStandInOneRow()
    {
        var rates = new LiveRates { Clock = () => 0 };
        rates.Take(State(One, may: true));
        var rig = new ServerWindowLayoutTests.Rig(new RatesWindow(rates, English, Zone).Tree.ToJsonString(), own: true);
        rig.View.ShowTab(2);
        var (day, hour) = Row(rig, "start_day");
        Assert.That((day.Text, hour.Text, hour.Off, hour.Part, day.Y == hour.Y, day.X + day.W < hour.X), Is.EqualTo(("Now", "--:--", true, "start_hour", true, true)));
        var (end, until) = Row(rig, "end_day");
        Assert.That((end.Text, until.Text, until.Off, end.X, until.X, until.W), Is.EqualTo(("Tomorrow", "13:00", false, day.X, hour.X, hour.W)));
        int closed = rig.Blocks.Count;
        rig.View.Press(rig.Blocks.First(b => b.Part == "start_day"), hour);
        Assert.That(rig.Blocks, Has.Count.EqualTo(closed), "an hour that is off does not open");

        rig.Held.Enter("start_day", 3);
        rig.Column.Place(rig.View, rig.Width);
        Assert.That((Row(rig, "start_day").Day.Text, Row(rig, "start_day").Hour.Text, Row(rig, "start_day").Hour.Off), Is.EqualTo(("Sun 01-03", "13:00", false)));
    }

    [Test]
    public void AServersWindowHasNoneOfThat()
    {
        string Options(int n) => string.Join(",", Enumerable.Range(0, n).Select(i => $$"""{"id":"o{{i}}","text":"{{i}}"}"""));
        string Two(int n) => $$"""{"title":"t","parts":[{"part":"choice","id":"a","options":[{{Options(2)}}]},{"part":"choice","id":"b","beside":true,"rests_at":"o0","rest":"-","options":[{{Options(n)}}]}]}""";
        WindowDescription Read(int n, bool own) => WindowReader.Window(WindowReader.Tree(System.Text.Encoding.UTF8.GetBytes(Two(n))), own);
        Assert.That(Read(3, false).Entries.OfType<ServerPart.Choice>().Any(c => c.Beside), Is.False);
        Assert.That(Read(40, true).Entries.OfType<ServerPart.Choice>().Last(), Has.Property("Beside").True.And.Property("RestsAt").EqualTo(0));
        Assert.That(() => Read(WindowLimits.Options + 1, false), Throws.Exception);
        Assert.That(() => Read(WindowLimits.OwnOptions + 1, true), Throws.Exception);
    }

    [Test]
    public void APlayerHasNothingToPress()
    {
        var r = new Rig();
        r.Rates.Take(State(Double, Weekend()));
        r.Panel.Open();
        Assert.That(r.Panel.IsOpen, Is.True);
        Assert.That(r.Windows.Shown.Now.Entries, Is.Empty);
        r.Press("always_go", "set");
        r.Press("event_go", "end");
        Assert.That((r.Sent.Count, r.ToServer.Count), Is.EqualTo((0, 0)));
    }

    [Test]
    public void AnAdminSetsTheLastingRates()
    {
        var r = new Rig();
        r.Rates.Take(State(Mixed, may: true));
        r.Panel.Open();
        r.Windows.Shown.Enter("a_kill", 250);
        r.Windows.Shown.Enter("a_drop", 200);
        r.Press("always_go", "set");
        Assert.That(r.Sent, Is.EqualTo(new[] { new RatesRequest(RatesAction.Always, new(250, 150, 100, 200)) }));
        r.Press("always_go", "set");
        Assert.That(r.Sent, Has.Count.EqualTo(1), "one at a time");
        Assert.That(r.ToServer, Is.Empty, "nothing of it goes out as a press in a server's window");
    }

    [Test]
    public void BackToOneIsAskedFirst()
    {
        var r = new Rig();
        r.Rates.Take(State(Mixed, may: true));
        r.Panel.Open();
        r.Press("always_go", "one");
        Assert.That((r.Sent.Count, r.Windows.Shown.Question != null), Is.EqualTo((0, true)));
        r.Windows.Answer(false);
        Assert.That(r.Sent, Is.Empty);
        r.Press("always_go", "one");
        r.Windows.Answer(true);
        Assert.That(r.Sent, Is.EqualTo(new[] { new RatesRequest(RatesAction.AllOne) }));
    }

    [Test]
    public void AnEventStartsNowOrAtADayAndHourOfThePlayersClock()
    {
        var r = new Rig();
        r.Rates.Take(State(One, may: true));
        r.Panel.Open();
        foreach (string id in new[] { "e_kill", "e_quest", "e_meso", "e_drop" }) r.Windows.Shown.Enter(id, 200);
        r.Press("event_go", "set");
        Assert.That(r.Sent.Single(), Is.EqualTo(new RatesRequest(RatesAction.Event, Double, 0, Noon + Hour / 2 + Day)), "from now to the next whole hour, tomorrow");

        r.Sent.Clear();
        r.Rates.Take(State(One, may: true, kind: RatesKind.Answer, done: false, answer: "No."));
        r.Windows.Shown.Enter("start_day", 2);          // now, today, tomorrow
        r.Windows.Shown.Enter("start_hour", 18);
        r.Windows.Shown.Enter("end_day", 3);            // today, tomorrow, ...
        r.Windows.Shown.Enter("end_hour", 0);
        r.Press("event_go", "set");
        long midnight = Noon - 12 * Hour - Hour / 2;
        Assert.That(r.Sent.Single(), Is.EqualTo(new RatesRequest(RatesAction.Event, Double, midnight + Day + 18 * Hour, midnight + 3 * Day)), "what was entered stayed after the no");
    }

    [Test]
    public void AnEventThatIsSetKeepsItsTimesUntilOthersAreChosen()
    {
        var r = new Rig();
        var planned = Weekend(start: Noon + Hour + 7);
        r.Rates.Take(State(One, planned, may: true));
        r.Panel.Open();
        r.Windows.Shown.Enter("e_kill", 500);
        r.Press("event_go", "set");
        Assert.That(r.Sent.Single(), Is.EqualTo(new RatesRequest(RatesAction.Event, Double with { KillExp = 500 }, planned.Start, planned.End)), "to the second");
        r.Rates.Take(State(One, planned, may: true, kind: RatesKind.Answer, done: false, answer: "No."));
        r.Sent.Clear();
        var hours = r.Windows.Shown.Now.Entries.OfType<ServerPart.Choice>().First(c => c.Id == "start_hour").Options;
        Assert.That((hours.Count, hours[13].Id, hours[14].Id, hours[15].Id), Is.EqualTo((25, "h1300", "h1330", "h1400")), "its own minute is among the hours");
        r.Windows.Shown.Enter("start_hour", 15);
        r.Press("event_go", "set");
        Assert.That(((RatesRequest) r.Sent.Single()).Start, Is.EqualTo(Noon + Hour + Hour / 2), "the whole hour");
        r.Rates.Take(State(One, planned, may: true, kind: RatesKind.Answer, done: false, answer: "No."));
        r.Sent.Clear();
        r.Press("event_go", "end");
        r.Windows.Answer(true);
        Assert.That(r.Sent, Is.EqualTo(new[] { new RatesRequest(RatesAction.NoEvent) }));
    }

    [Test]
    public void ADayChosenBeforeTheWindowWasRenewedIsStillThatDay()
    {
        var r = new Rig();
        r.Rates.Take(State(One, may: true));
        r.Panel.Open();
        r.Windows.Shown.Enter("end_day", 2);
        r.Windows.Shown.Enter("end_hour", 20);
        r.Rates.Take(State(One, Weekend(start: Noon + Hour), may: true));       // another admin: an hour with minutes stands among the hours now
        r.Press("event_go", "set");
        Assert.That(((RatesRequest) r.Sent.Single()).End, Is.EqualTo(Noon + 2 * Day + 7 * Hour + Hour / 2));
    }

    [Test]
    public void TheWindowFollowsAndTellsTheAnswer()
    {
        var r = new Rig();
        r.Rates.Take(State(One, may: true));
        r.Panel.Open();
        var held = r.Windows.Shown;
        held.Enter("a_kill", 300);
        r.Press("always_go", "set");
        Assert.That(held.IsOut("always_go", "", "set"), Is.True);
        r.Rates.Take(State(new(300, 100, 100, 100), may: true, kind: RatesKind.Answer, answer: "Set."));
        Assert.That((held.IsOut("always_go", "", "set"), (held.Line.Text as ServerText.Plain)?.Value, held.Line.Done), Is.EqualTo((false, "Set.", true)));
        r.Rates.Take(State(Mixed, may: true));
        Assert.That(held.Now.Entries.OfType<ServerPart.Number>().First(n => n.Id == "a_kill").Value, Is.EqualTo(300));
        Assert.That(r.Windows.Shown, Is.SameAs(held));
        r.Rates.Take(State(Mixed));
        Assert.That(held.Now.Entries, Is.Empty, "the right was taken away");
        r.Rates.Clear();
        Assert.That((r.Panel.IsOpen, r.Windows.Shown), Is.EqualTo((false, (HeldWindow) null)));
        Assert.That(r.ToServer, Is.Empty);
    }

    [Test]
    public void TheServerOpensItAndAnAnswerAloneDoesNot()
    {
        var r = new Rig();
        r.Panel.Open();
        Assert.That(r.Panel.IsOpen, Is.False, "no rates are known");
        r.Rates.Take(State(One, kind: RatesKind.Answer, answer: "Set."));
        Assert.That(r.Panel.IsOpen, Is.False);
        r.Covered = true;
        r.Rates.Asked();
        r.Rates.Take(State(One, kind: RatesKind.Open));
        Assert.That(r.Panel.IsOpen, Is.False, "not over a cutscene");
        r.Covered = false;
        r.Rates.Asked();
        r.Rates.Take(State(One, kind: RatesKind.Open));
        Assert.That(r.Panel.IsOpen, Is.True);
        r.Windows.Close();
        Assert.That(r.Panel.IsOpen, Is.False);
        r.Rates.Take(State(Double));
        Assert.That(r.Panel.IsOpen, Is.False, "a change does not bring it back");
    }

    [Test]
    public void AnUnknownButtonAsksNothing()
    {
        var rates = new LiveRates { Clock = () => 0 };
        rates.Take(State(One, may: true));
        Assert.That(new RatesWindow(rates, English, Zone).Request("always_go", "other", []), Is.Null);
    }
}
