using Ms2.Net;

namespace Ms2.Ui.Launch;

public enum RestartStep
{
    None,
    /// <summary>The server is not there yet.</summary>
    Waiting,
    /// <summary>It is there; the login waits for its turn among all who come back.</summary>
    Turn,
    Entering,
    /// <summary>The wait is over without a login, and the box says why.</summary>
    Stopped,
}

/// <summary>What one look at the server found.</summary>
public enum RestartLook
{
    /// <summary>It is not there, or not open yet.</summary>
    NotYet,
    Ready,
    /// <summary>It knows nothing of the restart any more.</summary>
    Unknown,
    /// <summary>It is not the server that gave the note.</summary>
    OtherServer,
}

/// <summary>How an attempt to log in again ended.</summary>
public enum RestartTry
{
    /// <summary>The character enters.</summary>
    In,
    /// <summary>Not now: the server is full or not open after all.</summary>
    Later,
    Unknown, OtherServer,
    /// <summary>The login screen says or asks something itself: this box goes.</summary>
    Told,
}

public static class RestartTries
{
    /// <summary>What a login that did not get in means for the wait.</summary>
    /// <param name="stopped">Why the server did not take the note.</param>
    /// <param name="refusal">The state of the login's refusal; null when there was none: no connection, no answer, or no world in the list yet.</param>
    /// <param name="told">The login screen has said or asked it already.</param>
    public static RestartTry Of(ReturnStop? stopped, int? refusal, bool told) => (stopped, told, refusal) switch
    {
        (ReturnStop.Wait, _, _) => RestartTry.Later,
        (ReturnStop.Unknown, _, _) => RestartTry.Unknown,
        (ReturnStop.OtherServer, _, _) => RestartTry.OtherServer,
        (_, true, _) => RestartTry.Told,
        // full, its database not there, no free channel, closed
        (_, _, null or 6 or 8 or 10 or 11 or 12) => RestartTry.Later,
        (_, _, 16) => RestartTry.Unknown,       // the note was not taken
        _ => RestartTry.Told,
    };
}

/// <summary>How the wait ended.</summary>
public enum RestartEnd
{
    In,
    /// <summary>The player is on the login screen.</summary>
    Login,
}

/// <summary>
/// The wait for a server that starts again and the login after it (docs/planned-restarts.md), without its looks: the message box over
/// the login screen shows it (<see cref="RestartBox"/>). It looks for the server at growing, random distances, takes its turn among all who come
/// back, and ends by itself when the server stays away. The player can leave at any time.
/// </summary>
/// <param name="note">What logs in again. One that is not ready only asks when the server is back, and the wait ends with the login screen.</param>
/// <param name="backAt">When the server is expected back, by <see cref="Now"/>.</param>
/// <param name="spreadSeconds">Over how long the server wants the logins spread.</param>
public sealed class RestartWait(ReturnNote note, long backAt, int spreadSeconds)
{
    /// <summary>The first pause between two looks, and the longest: that of a server with many players is longer.</summary>
    public const int FirstPauseMs = 5000, LongPauseMs = 60_000, LongestPauseMs = 120_000;
    /// <summary>So long after the time it should be back the wait ends.</summary>
    public const int GiveUpMs = 30 * 60_000;
    /// <summary>A phone that slept this long looks again soon after it wakes.</summary>
    const int SleptMs = 15_000;

    public Func<string, string> Text = key => LaunchText.Of(key);
    /// <summary>The server as the player's own list calls it.</summary>
    public string Server = "";
    public string Reason = "";
    /// <summary>A moment of <see cref="Now"/> as the player's time of day.</summary>
    public Func<long, string> TimeOfDay = RestartWords.TimeOfDay;
    /// <summary>Looks whether the server takes the note, or for a client without one whether the plan is over. Does not throw.</summary>
    public Func<ReturnNote, CancellationToken, Task<RestartLook>> LookAt = (_, _) => Task.FromResult(RestartLook.NotYet);
    /// <summary>Logs in with the note and enters. Does not throw.</summary>
    public Func<ReturnNote, CancellationToken, Task<RestartTry>> Enter = (_, _) => Task.FromResult(RestartTry.Told);
    /// <summary>Milliseconds of the day's clock: it goes on while a phone sleeps.</summary>
    public Func<long> Now = () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public Func<double> Chance = Random.Shared.NextDouble;
    public Action<RestartEnd> Ended;
    Action changed;

    readonly CancellationTokenSource stop = new();
    ReturnNote note = note;
    long lookAt, lastLook, enterAt;
    double pause = FirstPauseMs;
    bool busy, hadTurn, closed;
    bool unseen;    // the box went in the middle of the login
    string problem = "";
    int shownSecond = int.MinValue;

    public RestartStep Step { get; private set; }
    /// <summary>It can log in by itself. A client that never got its note is told when the server is back.</summary>
    bool Returns => note is { Ready: true };

    /// <summary>What the answer of a login server (<see cref="LoginClient.AskReturnAsync"/>) says to the one who waits. A client without its
    /// note has nothing to show and nothing to check: every server that does not ask it to wait is back.</summary>
    public static RestartLook Seen(ReturnStop? why, bool hasNote) => why switch
    {
        ReturnStop.Wait => RestartLook.NotYet,
        null => RestartLook.Ready,
        _ when !hasNote => RestartLook.Ready,
        ReturnStop.Unknown => RestartLook.Unknown,
        _ => RestartLook.OtherServer,
    };

    // ---- what it shows

    /// <summary>The text of the box, a line for each thing there is to say. It is markup: the server's name and the owner's reason stand in
    /// it as they were typed.</summary>
    public string Message => string.Join("\n", Lines().Where(line => line.Length > 0));

    IEnumerable<string> Lines()
    {
        switch (Step)
        {
            case RestartStep.Waiting:
                long left = backAt - Now();
                yield return left > 0 ? RestartWords.Fill(Text, LaunchText.RestartWaits, PlayerText.Escape(Server)) : Text(LaunchText.RestartLate);
                yield return PlayerText.Escape(Reason);
                if (left > 0) yield return RestartWords.Fill(Text, LaunchText.RestartBackIn, TimeOfDay(backAt), RestartWords.Clock(Seconds(left)));
                yield return Text(Returns ? LaunchText.RestartReturns : LaunchText.RestartTells);
                break;
            case RestartStep.Turn:
                yield return Seconds(enterAt - Now()) switch
                {
                    <= 1 => Text(LaunchText.RestartTurnLast),
                    < 60 and var s => RestartWords.Fill(Text, LaunchText.RestartTurn, s),
                    var s => RestartWords.Fill(Text, LaunchText.RestartTurnLong, RestartWords.Clock(s)),
                };
                break;
            case RestartStep.Entering: yield return Text(LaunchText.RestartEnters); break;
            case RestartStep.Stopped: yield return problem; break;
        }
    }

    static int Seconds(long ms) => (int)(Math.Max(0, ms + 999) / 1000);

    /// <summary>The label of the one button.</summary>
    public string Button => Text(Step == RestartStep.Stopped ? LaunchText.Ok : LaunchText.RestartLeave);
    public bool Works => Step is RestartStep.Waiting or RestartStep.Turn or RestartStep.Entering;

    // ---- the ways through it

    public void Start()
    {
        if (closed || Step != RestartStep.None) return;
        Pause();
        lastLook = Now();
        Show(RestartStep.Waiting);
    }

    /// <summary>The one button, by whichever input.</summary>
    public void Answer() => End(RestartEnd.Login);

    /// <summary>The login screen goes. That is so when the login got through it too: that one goes on.</summary>
    public void Drop()
    {
        if (Step == RestartStep.Entering) { (changed, Ended, unseen) = (null, null, true); return; }
        End(RestartEnd.Login);
    }

    public void Bind(Action changed, Action ended)
    {
        this.changed = changed;
        Ended += _ => ended();
    }

    /// <summary>Every now and then, by the box.</summary>
    public async void Look() => await LookAsync();

    internal async Task LookAsync()
    {
        if (closed || !Works) return;
        long now = Now(), since = now - lastLook;
        lastLook = now;
        if (since > SleptMs && Step == RestartStep.Waiting && !busy) lookAt = Math.Min(lookAt, now + (long)(Chance() * FirstPauseMs));
        if (!busy)
        {
            if (Step == RestartStep.Waiting && now >= lookAt) { await FindAsync(); return; }
            if (Step == RestartStep.Turn && now >= enterAt) { await EnterAsync(); return; }
        }
        int second = (int)((Step == RestartStep.Turn ? enterAt : backAt) / 1000 - now / 1000);
        if (second == shownSecond) return;
        shownSecond = second;
        changed?.Invoke();
    }

    async Task FindAsync()
    {
        busy = true;
        var found = await LookAt(note, stop.Token);
        busy = false;
        if (closed) return;
        switch (found)
        {
            case RestartLook.Ready when !Returns: Stop(LaunchText.RestartIsBack); break;
            case RestartLook.Ready:
                // once: who had a turn and was sent away comes at the time of their own pause
                enterAt = Now() + (hadTurn ? 0 : (long)(Chance() * spreadSeconds * 1000));
                hadTurn = true;
                Show(RestartStep.Turn);
                break;
            case RestartLook.Unknown: Stop(LaunchText.RestartIsBack); break;
            case RestartLook.OtherServer: Stop(LaunchText.RestartOther); break;
            default: NotYet(); break;
        }
    }

    async Task EnterAsync()
    {
        busy = true;
        Show(RestartStep.Entering);
        var how = await Enter(note, stop.Token);
        busy = false;
        if (closed) return;
        if (unseen) { End(how == RestartTry.In ? RestartEnd.In : RestartEnd.Login); return; }
        switch (how)
        {
            case RestartTry.In: End(RestartEnd.In); break;
            case RestartTry.Later: Show(RestartStep.Waiting); NotYet(); break;
            case RestartTry.Unknown: Stop(LaunchText.RestartIsBack); break;
            case RestartTry.OtherServer: Stop(LaunchText.RestartOther); break;
            default: End(RestartEnd.Login); break;
        }
    }

    void NotYet()
    {
        if (Now() >= backAt + GiveUpMs) { Stop(LaunchText.RestartGone); return; }
        Pause();
        changed?.Invoke();
    }

    /// <summary>The next look: half to one and a half of a pause that grows by half each time.</summary>
    void Pause()
    {
        lookAt = Now() + (long)(pause * (0.5 + Chance()));
        pause = Math.Min(pause * 1.5, Math.Clamp(spreadSeconds * 1000L, LongPauseMs, LongestPauseMs));
    }

    void Stop(string key)
    {
        problem = Text(key);
        DropNote();
        Show(RestartStep.Stopped);
    }

    void Show(RestartStep step)
    {
        Step = step;
        shownSecond = int.MinValue;
        changed?.Invoke();
    }

    void End(RestartEnd how)
    {
        if (closed) return;
        closed = true;
        stop.Cancel();
        DropNote();
        var tell = Ended;
        (changed, Ended) = (null, null);
        tell?.Invoke(how);
    }

    void DropNote()
    {
        note?.Dispose();
        note = null;
    }
}
