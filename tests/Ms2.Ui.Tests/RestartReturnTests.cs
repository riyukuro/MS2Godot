using System.Security.Cryptography;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui.Launch;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>An announced restart in the game and the wait for the server after it (docs/planned-restarts.md), on a clock of the test's own.</summary>
[TestFixture]
public class RestartReturnTests
{
    static readonly byte[] Plan = Enumerable.Range(1, 16).Select(i => (byte)i).ToArray(), Other = Enumerable.Range(40, 16).Select(i => (byte)i).ToArray();
    const int Minute = 60_000;

    long now;
    double chance;
    List<string> said;
    List<RestartNoteRequest> asked;

    [SetUp] public void Make() => (now, chance, said, asked) = (1_000_000, 0.5, [], []);

    RestartCount Count()
    {
        RestartCount c = null;
        c = new RestartCount { Now = () => now, Chance = () => chance, Ask = asked.Add, Say = s => said.Add($"{s} {(c.Left + 59) / 60}") };
        return c;
    }

    static RestartPlanned Said(int ms, byte[] plan = null, int down = 600, int spread = 20) => new(plan ?? Plan, ms, down, spread, "New maps");

    /// <summary>A note as the server makes it (the signatures are the server's matter: ServerRestartTests has them).</summary>
    internal static RestartNote Note(RestartNoteRequest to)
    {
        using var server = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var q = server.ExportParameters(false).Q;
        return new RestartNote(to.PlanId, [.. q.X, .. q.Y], [1, .. to.PlanId, .. new byte[8], .. to.ClientKey, .. new byte[64]]);
    }

    void Run(RestartCount c, int ms) { for (long to = now + ms; now < to;) { now = Math.Min(to, now + 250); c.Tick(); } }

    // ---- in the game

    /// <summary>The server sends its players away with a box that leads to the login screen, right behind its word that it goes down:
    /// that one is the wait's. Every other box stays what it is.</summary>
    [Test] public void TheServersLastBoxIsTheWaitsOnlyOnceItIsDown()
    {
        var text = new StringIdText(false, 0, 0, [], "New maps");
        NoticeMessage last = new(5, 0x40, text, 0, 0), plain = new(4, 0, text, 0, 0);
        using var c = Count();
        c.Take(Said(5 * Minute));
        Assert.That(c.Explains(last), Is.False);
        c.Take(new RestartDown(Plan, 300, 30));
        Assert.That((c.Explains(last), c.Explains(plain)), Is.EqualTo((true, false)));
        c.Clear();
        Assert.That(c.Explains(last), Is.False);
    }

    [Test] public void TheChatTellsItAtOnceAndAgainNearTheTime()
    {
        using var c = Count();
        c.Take(Said(12 * Minute));
        Assert.That((c.Planned, c.Left, c.Reason, c.BackAt - c.DueAt), Is.EqualTo((true, 720, "New maps", 600_000L)));
        Run(c, 13 * Minute);
        Assert.That(said, Is.EqualTo(new[] { "Planned 12", "Soon 10", "Soon 5", "Soon 1" }));
        Assert.That(c.Left, Is.Zero);
    }

    [Test] public void AMarkThatIsJustNowIsNotSaidTwice()
    {
        using var c = Count();
        c.Take(Said(5 * Minute));
        Run(c, 30_000);
        Assert.That(said, Is.EqualTo(new[] { "Planned 5" }));
    }

    [Test] public void TheSamePlanAfterAChannelChangeIsNoNews()
    {
        using var c = Count();
        c.Take(Said(12 * Minute));
        now += Minute;
        c.Take(Said(11 * Minute - 800));
        Assert.That(said, Is.EqualTo(new[] { "Planned 12" }));
        Assert.That(c.Left, Is.EqualTo(660));
    }

    static string Words(string key) => key == LaunchText.RestartSaid ? "At {0}, in {1} minutes: {2}" : key;

    [TestCase(0, "0:00")]
    [TestCase(59, "0:59")]
    [TestCase(598, "9:58")]
    [TestCase(3600, "1:00:00")]
    [TestCase(4198, "1:09:58")]
    public void TheTimeLeftReadsAsAClock(int seconds, string shown) => Assert.That(RestartWords.Clock(seconds), Is.EqualTo(shown));

    [TestCase("New maps", "At noon, in 12 minutes: New maps")]
    [TestCase("", "At noon, in 12 minutes")]
    public void AnAnnouncementWithoutAReasonEndsBeforeIt(string reason, string shown)
    {
        using var c = Count();
        c.Take(new RestartPlanned(Plan, 12 * Minute, 600, 20, reason));
        Assert.That(RestartWords.Of(RestartSay.Planned, c, Words, _ => "noon"), Is.EqualTo(shown));
    }

    /// <summary>The chat reads markup; the line over the field does not, and says the same.</summary>
    [Test] public void AReasonWithMarkupIsSaidAsItWasTyped()
    {
        using var c = Count();
        c.Take(new RestartPlanned(Plan, 12 * Minute, 600, 20, "<a href='event:x'>1 < 2</a>"));
        Assert.That(RestartWords.Of(RestartSay.Planned, c, Words, _ => "noon"), Is.EqualTo("At noon, in 12 minutes: &lt;a href='event:x'&gt;1 &lt; 2&lt;/a&gt;"));
    }

    /// <summary>A plan that comes under the loading screen is said in the field, once, and as it stands by then.</summary>
    [Test] public void WhatComesBeforeTheChatIsSaidThere()
    {
        using var c = Count();
        var say = c.Say;
        c.Say = null;
        c.Take(Said(12 * Minute));
        now += 2 * Minute;
        c.Tick();
        c.SayHeld();
        Assert.That(said, Is.Empty);
        c.Say = say;
        c.SayHeld();
        c.SayHeld();
        Assert.That(said, Is.EqualTo(new[] { "Planned 10" }));
    }

    [TestCase(false, 0)]
    [TestCase(true, 1)]
    public void ARestartThatIsOffBeforeTheChatIsSaidOnlyToWhoHeardOfIt(bool heard, int lines)
    {
        using var c = Count();
        var say = c.Say;
        if (!heard) c.Say = null;
        c.Take(Said(12 * Minute));
        said.Clear();
        c.Say = null;
        c.Take(new RestartEnded());
        c.Say = say;
        c.SayHeld();
        Assert.That(said, Has.Count.EqualTo(lines));
    }

    /// <summary>The session's end empties it: the next server's player hears nothing of this one's restart.</summary>
    [Test] public void NothingIsLeftForTheNextSession()
    {
        using var c = Count();
        var say = c.Say;
        c.Say = null;
        c.Take(Said(12 * Minute));
        c.Clear();
        c.Say = say;
        c.SayHeld();
        Assert.That((said.Count, c.Planned, c.Shown, c.HasNote, c.Near, c.Reason), Is.EqualTo((0, false, false, false, false, "")));
        Assert.That(c.TakeNote(), Is.Null);
    }

    [Test] public void AMovedRestartKeepsItsNoteAndSaysItsMarksAgain()
    {
        using var c = Count();
        c.Take(Said(4 * Minute));
        while (asked.Count == 0) Run(c, 250);
        c.Take(Note(asked[0]));
        Assert.That(c.HasNote);
        c.Take(Said(20 * Minute));
        Run(c, 11 * Minute);
        Assert.That(said, Is.EqualTo(new[] { "Planned 4", "Moved 20", "Soon 10" }));
        Assert.That(c.HasNote);
        Assert.That(asked, Has.Count.EqualTo(1));
    }

    [Test] public void ARestartThatIsCalledOffLeavesNothing()
    {
        using var c = Count();
        c.Take(Said(4 * Minute));
        Run(c, 30_000);
        c.Take(Note(asked[0]));
        c.Take(new RestartEnded());
        Assert.That((c.Planned, c.HasNote, c.Near, c.Left), Is.EqualTo((false, false, false, 0)));
        Run(c, 10 * Minute);
        c.Take(new RestartEnded());
        Assert.That(said, Is.EqualTo(new[] { "Planned 4", "Ended 0" }));
    }

    [Test] public void EachClientAsksForItsNoteAtAMomentOfItsOwn()
    {
        var at = new List<long>();
        foreach (double x in new[] { 0, 0.5, 0.999 })
        {
            chance = x;
            asked.Clear();
            using var c = Count();
            long from = now;
            c.Take(Said(30 * Minute, spread: 200));
            while (asked.Count == 0) { now += 50; c.Tick(); }
            at.Add(now - from);
        }
        Assert.That(at, Is.Ordered.And.Unique);
        Assert.That(at[0], Is.EqualTo(1000));
        Assert.That(at[2], Is.InRange(25_000, 27_000));
    }

    [Test] public void AnAskWithoutAnAnswerIsRepeatedAFewTimes()
    {
        using var c = Count();
        c.Take(Said(10 * Minute));
        Run(c, 5 * Minute);
        Assert.That(asked, Has.Count.EqualTo(3));
        c.Take(Said(5 * Minute));       // the next channel sends the plan again
        Run(c, 30_000);
        Assert.That(asked, Has.Count.GreaterThan(3));
        Assert.That(asked.Select(a => Convert.ToHexString(a.ClientKey)).Distinct().Count(), Is.EqualTo(1));
    }

    [Test] public void ANoteForAnotherPlanIsNotTaken()
    {
        using var c = Count();
        c.Take(Said(10 * Minute));
        Run(c, 30_000);
        c.Take(Note(asked[0]) with { PlanId = Other });
        Assert.That(c.HasNote, Is.False);
        c.Take(Note(asked[0]));
        Assert.That(c.HasNote);
        c.Take(Said(10 * Minute, Other));
        Assert.That(c.HasNote, Is.False, "the note was for the other restart");
    }

    [Test] public void AnEndOfTheConnectionIsTheRestartOnlyNearItsTime()
    {
        using var c = Count();
        Assert.That(c.Near, Is.False);
        c.Take(Said(10 * Minute));
        Assert.That(c.Near, Is.False, "ten minutes before it is an ordinary loss");
        now += 9 * Minute;
        Assert.That(c.Near);
        c.Clear();
        c.Take(new RestartDown(Plan, 300, 30));
        Assert.That((c.Near, c.IsDown, c.HasNote, c.BackAt - now, c.SpreadSeconds), Is.EqualTo((true, true, false, 300_000L, 30)), "a login into a server that is stopping");
        using var note = c.TakeNote();
        Assert.That((note.PlanId.SequenceEqual(Plan), note.Ready), Is.EqualTo((true, false)), "the wait can ask for the plan, and not log in");
    }

    [Test] public void DownKeepsTheNoteOfItsPlanAndSaysNothing()
    {
        using var c = Count();
        c.Take(Said(2 * Minute));
        Run(c, 30_000);
        c.Take(Note(asked[0]));
        said.Clear();
        c.Take(new RestartDown(Plan, 900, 40));
        Run(c, 10_000);
        Assert.That(said, Is.Empty);
        using var note = c.TakeNote();
        Assert.That(note?.Ready, Is.True);
        Assert.That(c.TakeNote(), Is.Null, "one owner");
    }

    // ---- the wait

    readonly List<RestartEnd> ends = new();
    readonly List<long> looks = new();
    Func<RestartLook> server;
    Func<RestartTry> login;
    int logins;

    RestartWait Wait(int down = 600, int spread = 20, bool note = true, string reason = "New maps")
    {
        ends.Clear(); looks.Clear(); logins = 0;
        server = () => RestartLook.NotYet;
        login = () => RestartTry.In;
        var mine = new ReturnNote(Plan);
        if (note) Assert.That(mine.Take(Note(mine.Request())));
        var w = new RestartWait(mine, now + down * 1000L, spread)
        {
            Text = k => k, Server = "Garden", Reason = reason, Now = () => now, Chance = () => chance, TimeOfDay = at => $"at {at}",
            LookAt = (_, _) => { looks.Add(now); return Task.FromResult(server()); },
            Enter = (_, _) => { logins++; return Task.FromResult(login()); },
            Ended = ends.Add,
        };
        w.Start();
        return w;
    }

    void Run(RestartWait w, int ms) { for (long to = now + ms; now < to && w.Works && ends.Count == 0;) { now += 200; w.LookAsync().GetAwaiter().GetResult(); } }

    static string WaitWords(string key) => key switch
    {
        LaunchText.RestartWaits => "{0} is away.", LaunchText.RestartBackIn => "back {0} ({1})", LaunchText.RestartTurn => "login {0} s", LaunchText.RestartTurnLong => "login {0}",
        _ => key,
    };

    /// <summary>What the box says while the server is away: the server, the owner's reason if there is one, when it is back with the time left, and
    /// what happens then. Nothing is empty, and the time over, no clock stands still at nought.</summary>
    [Test] public void TheWaitSaysWhenWhyAndHowLong([Values("", "New maps")] string reason)
    {
        var w = Wait(down: 600, reason: reason);
        w.Text = WaitWords;
        string[] why = reason == "" ? [] : [reason];
        string back = $"back at {now + 600_000}";
        Assert.That(w.Message.Split('\n'), Is.EqualTo((string[])["Garden is away.", .. why, back + " (10:00)", LaunchText.RestartReturns]));
        now += 125_000;
        Assert.That(w.Message.Split('\n'), Is.EqualTo((string[])["Garden is away.", .. why, back + " (7:55)", LaunchText.RestartReturns]));
        now += 600_000;
        Assert.That(w.Message.Split('\n'), Is.EqualTo((string[])[LaunchText.RestartLate, .. why, LaunchText.RestartReturns]));
    }

    [Test] public void AnHourIsCountedInHours()
    {
        var w = Wait(down: 2 * 3600 + 5);
        w.Text = WaitWords;
        Assert.That(w.Message, Does.Contain("(2:00:05)"));
    }

    [Test] public void TheTurnSaysHowLongUntilTheLogin()
    {
        var w = Wait(spread: 600);
        w.Text = WaitWords;
        server = () => RestartLook.Ready;
        for (int i = 0; i < 1000 && w.Step != RestartStep.Turn; i++) Run(w, 200);
        foreach (string said in new[] { "login 5:00", "login 1:00", "login 59 s", "login 2 s", LaunchText.RestartTurnLast })
        {
            now += said switch { "login 5:00" => 0, "login 1:00" => 240_000, "login 59 s" => 1000, "login 2 s" => 57_000, _ => 1000 };
            Assert.That(w.Message, Is.EqualTo(said));
        }
    }

    /// <summary>The box reads markup: a name or a reason with signs of it is shown as it was typed.</summary>
    [Test] public void TheNameAndTheReasonAreNoMarkup()
    {
        var w = Wait(reason: "<b>1 < 2</b> & more");
        (w.Text, w.Server) = (WaitWords, "A<br>B");
        Assert.That(w.Message, Does.Contain(PlayerText.Escape("A<br>B")).And.Contain(PlayerText.Escape("<b>1 < 2</b> & more")).And.Not.Contain("<b>"));
    }

    [Test] public void ItLooksAtGrowingPausesAndNotAtOnce()
    {
        var w = Wait();
        long from = now;
        Run(w, 10 * Minute);
        var pauses = looks.Prepend(from).Zip(looks, (a, b) => b - a).ToList();
        Assert.That(pauses[0], Is.InRange(5000, 5200));
        Assert.That(pauses.Zip(pauses.Skip(1)).All(p => p.Second >= p.First - 200));
        Assert.That(pauses[^1], Is.InRange(60_000, 60_200));
        Assert.That(looks, Has.Count.LessThan(20));
    }

    [Test] public void ManyClientsLookAndLogInAtMomentsOfTheirOwn()
    {
        var first = new List<long>(); var entered = new List<long>();
        long from = now;
        foreach (double x in new[] { 0, 0.25, 0.5, 0.75, 0.999 })
        {
            (now, chance) = (from, x);
            var w = Wait(spread: 200);
            server = () => RestartLook.Ready;
            Run(w, 10 * Minute);
            first.Add(looks[0] - from); entered.Add(now - looks[0]);
            Assert.That(ends, Is.EqualTo(new[] { RestartEnd.In }));
        }
        Assert.That(first, Is.Ordered.And.Unique);
        Assert.That(entered, Is.Ordered.And.Unique);
        Assert.That(entered[^1], Is.InRange(195_000, 200_400), "over the time the server named");
    }

    [Test] public void AServerThatIsBackEarlyIsEnteredEarly()
    {
        var w = Wait(down: 3600, spread: 0);
        server = () => RestartLook.Ready;
        Run(w, 20_000);
        Assert.That(ends, Is.EqualTo(new[] { RestartEnd.In }));
        Assert.That(logins, Is.EqualTo(1));
    }

    [Test] public void AFullServerIsAskedAgainLater()
    {
        var w = Wait(down: 10);
        server = () => RestartLook.Ready;
        login = () => logins < 4 ? RestartTry.Later : RestartTry.In;
        Run(w, 20 * Minute);
        Assert.That(logins, Is.EqualTo(4));
        Assert.That(ends, Is.EqualTo(new[] { RestartEnd.In }));
        Assert.That(looks[3] - looks[2], Is.GreaterThan(looks[2] - looks[1]));
    }

    [Test] public void AServerThatStaysAwayEndsTheWait()
    {
        var w = Wait(down: 60);
        long back = now + Minute;
        Run(w, 120 * Minute);
        Assert.That((w.Step, w.Message, w.Button), Is.EqualTo((RestartStep.Stopped, LaunchText.RestartGone, LaunchText.Ok)));
        Assert.That(now - back, Is.InRange(30 * Minute, 32 * Minute));
        Assert.That(ends, Is.Empty, "the player reads it first");
        w.Answer();
        Assert.That(ends, Is.EqualTo(new[] { RestartEnd.Login }));
    }

    // a phone that slept through it all: one more look before the wait gives up, and that one finds the server
    [Test] public void APhoneThatWakesLateLooksOnceMore()
    {
        var w = Wait(down: 60);
        Run(w, 10_000);
        int before = looks.Count;
        now += 5 * 60 * Minute;
        server = () => RestartLook.Ready;
        Run(w, Minute);
        Assert.That(looks, Has.Count.EqualTo(before + 1));
        Assert.That(ends, Is.EqualTo(new[] { RestartEnd.In }));
    }

    [Test] public void APhoneThatWakesDoesNotWaitOutALongPause()
    {
        var w = Wait(down: 3600);
        Run(w, 8 * Minute);
        now += 20_000;
        long woke = now;
        int before = looks.Count;
        Run(w, 10_000);
        Assert.That(looks, Has.Count.GreaterThan(before));
        Assert.That(looks[before] - woke, Is.LessThan(5000));
    }

    [TestCase(RestartLook.Unknown, LaunchText.RestartIsBack)] [TestCase(RestartLook.OtherServer, LaunchText.RestartOther)]
    public void AServerThatIsNotTheSameIsNotLoggedInto(RestartLook found, string line)
    {
        var w = Wait();
        server = () => found;
        Run(w, 10 * Minute);
        Assert.That((w.Step, w.Message, logins, looks.Count), Is.EqualTo((RestartStep.Stopped, line, 0, 1)));
    }

    [TestCase(RestartTry.Unknown, LaunchText.RestartIsBack)] [TestCase(RestartTry.OtherServer, LaunchText.RestartOther)]
    public void ALoginThatFindsAnotherServerStops(RestartTry how, string line)
    {
        var w = Wait();
        (server, login) = (() => RestartLook.Ready, () => how);
        Run(w, 10 * Minute);
        Assert.That((w.Step, w.Message, logins), Is.EqualTo((RestartStep.Stopped, line, 1)));
    }

    [Test] public void ARefusalTheLoginScreenTellsEndsTheWait()
    {
        var w = Wait();
        (server, login) = (() => RestartLook.Ready, () => RestartTry.Told);
        Run(w, 10 * Minute);
        Assert.That(ends, Is.EqualTo(new[] { RestartEnd.Login }));
    }

    [Test] public void WithoutANoteTheWaitOnlyTells()
    {
        var w = Wait(note: false);
        Assert.That(w.Message, Does.EndWith("\n" + LaunchText.RestartTells));
        server = () => RestartLook.Ready;
        Run(w, 10 * Minute);
        Assert.That((w.Step, w.Message, w.Button, logins), Is.EqualTo((RestartStep.Stopped, LaunchText.RestartIsBack, LaunchText.Ok, 0)));
    }

    [TestCase(null, RestartLook.Ready, RestartLook.Ready)]
    [TestCase(ReturnStop.Wait, RestartLook.NotYet, RestartLook.NotYet)]
    [TestCase(ReturnStop.Unknown, RestartLook.Unknown, RestartLook.Ready)]
    [TestCase(ReturnStop.OtherServer, RestartLook.OtherServer, RestartLook.Ready)]
    public void WhatALoginServerSays(ReturnStop? why, RestartLook withNote, RestartLook without)
        => Assert.That((RestartWait.Seen(why, true), RestartWait.Seen(why, false)), Is.EqualTo((withNote, without)));

    [Test] public void ThePlayerLeavesAtAnyStepAndTheNoteIsGone([Values(RestartStep.Waiting, RestartStep.Turn, RestartStep.Entering)] RestartStep at)
    {
        var mine = new ReturnNote(Plan);
        Assert.That(mine.Take(Note(mine.Request())));
        var open = new TaskCompletionSource<RestartTry>();
        CancellationToken token = default;
        var over = new List<RestartEnd>();
        var w = new RestartWait(mine, now + Minute, at == RestartStep.Turn ? 600 : 0)
        {
            Text = k => k, Now = () => now, Chance = () => chance, LookAt = (_, _) => Task.FromResult(at == RestartStep.Waiting ? RestartLook.NotYet : RestartLook.Ready),
            Enter = (_, t) => { token = t; return open.Task; }, Ended = over.Add,
        };
        w.Start();
        for (int i = 0; i < 100 && w.Step != at || i < 1; i++) { now += 200; _ = w.LookAsync(); }
        Assert.That((w.Step, w.Button), Is.EqualTo((at, LaunchText.RestartLeave)));
        w.Answer();
        Assert.That(over, Is.EqualTo(new[] { RestartEnd.Login }));
        Assert.That(() => mine.Show(1, new byte[32], new byte[32]), Throws.InstanceOf<ObjectDisposedException>());
        if (at == RestartStep.Entering) Assert.That(token.IsCancellationRequested);
        open.SetResult(RestartTry.In);      // a login that came through in the same moment changes nothing
        Assert.That(over, Has.Count.EqualTo(1));
        w.Answer(); w.Drop();
        Assert.That(over, Has.Count.EqualTo(1));
    }

    // the login that got through takes the login screen and the box away: that is not the player leaving
    [Test] public void TheBoxGoesInTheMiddleOfTheLoginAndTheLoginGoesOn()
    {
        var open = new TaskCompletionSource<RestartTry>();
        CancellationToken token = default;
        var w = Wait(spread: 0);
        server = () => RestartLook.Ready;
        w.Enter = (_, t) => { token = t; return open.Task; };
        for (int i = 0; i < 100 && w.Step != RestartStep.Entering; i++) { now += 200; _ = w.LookAsync(); }
        w.Drop();
        Assert.That(token.IsCancellationRequested, Is.False);
        open.SetResult(RestartTry.Later);
        Assert.That(w.Works && !token.IsCancellationRequested, Is.False, "nobody looks any more: it ends whatever the login brought");
    }

    [Test] public void TheBoxIsToldOnceASecond()
    {
        var w = Wait(down: 600);
        int told = 0;
        w.Bind(() => told++, () => { });
        Run(w, 4000);
        Assert.That(told, Is.InRange(4, 5));
    }

    /// <summary>What the login's answer means: a server that is full or closed is asked again, a note that was not taken ends the wait, and what the login screen has said itself is not said twice.</summary>
    [TestCase(ReturnStop.Wait, null, false, RestartTry.Later)]
    [TestCase(ReturnStop.Wait, 12, true, RestartTry.Later)]
    [TestCase(ReturnStop.Unknown, null, false, RestartTry.Unknown)]
    [TestCase(ReturnStop.OtherServer, 6, true, RestartTry.OtherServer)]
    [TestCase(null, null, false, RestartTry.Later)]
    [TestCase(null, null, true, RestartTry.Told)]
    [TestCase(null, 6, false, RestartTry.Later)]
    [TestCase(null, 8, false, RestartTry.Later)]
    [TestCase(null, 10, false, RestartTry.Later)]
    [TestCase(null, 11, false, RestartTry.Later)]
    [TestCase(null, 12, false, RestartTry.Later)]
    [TestCase(null, 16, false, RestartTry.Unknown)]
    [TestCase(null, 7, false, RestartTry.Told)]
    [TestCase(null, 1, false, RestartTry.Told)]
    public void ALoginThatDidNotGetIn(ReturnStop? stopped, int? refusal, bool told, RestartTry means) =>
        Assert.That(RestartTries.Of(stopped, refusal, told), Is.EqualTo(means));
}
