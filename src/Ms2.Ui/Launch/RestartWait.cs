using System.Globalization;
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
    /// <summary>The wait is over without a login, and the window says why.</summary>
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
    /// <summary>The login screen says or asks something itself: the window goes.</summary>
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
/// The wait for a server that starts again and the login after it (docs/planned-restarts.md), without its looks: the window over the
/// login screen shows it (<see cref="IAskForm"/>). It looks for the server at growing, random distances, takes its turn among all who come
/// back, and ends by itself when the server stays away. The player can leave at any time.
/// </summary>
/// <param name="note">What logs in again. One that is not ready only asks when the server is back, and the wait ends with the login screen.</param>
/// <param name="backAt">When the server is expected back, by <see cref="Now"/>.</param>
/// <param name="spreadSeconds">Over how long the server wants the logins spread.</param>
public sealed class RestartWait(ReturnNote note, long backAt, int spreadSeconds) : IAskForm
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
    bool unseen;    // the window went in the middle of the login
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

    public string Title => Text(LaunchText.Restart);
    public string Subject => Server;
    public string Line => Step switch
    {
        RestartStep.Waiting => Now() < backAt ? Filled(LaunchText.RestartWaits, TimeOfDay(backAt)) : Text(LaunchText.RestartLate),
        RestartStep.Turn => Text(LaunchText.RestartTurn),
        RestartStep.Entering => Text(LaunchText.RestartEnters),
        RestartStep.Stopped => problem,
        _ => "",
    };
    public bool Warns => Step == RestartStep.Stopped && !back;
    bool back;      // it ended well, only without a login
    /// <summary>The time until the server should be back, or until the login.</summary>
    public string SizeText => Step switch
    {
        RestartStep.Waiting when Now() < backAt => Clock(backAt - Now()),
        RestartStep.Turn => Clock(enterAt - Now()),
        _ => "",
    };
    public string What => Step == RestartStep.Waiting ? Reason : "";
    public string Note => Step == RestartStep.Waiting ? Text(Returns ? LaunchText.RestartReturns : LaunchText.RestartTells) : "";
    public bool HasBar => false;
    public double Part => 0;
    public string Progress => "";
    public string YesText => Step == RestartStep.Stopped ? Text(LaunchText.Ok) : "";
    public string NoText => Step is RestartStep.Waiting or RestartStep.Turn or RestartStep.Entering ? Text(LaunchText.RestartLeave) : "";
    int IAskForm.StepKey => (int)Step;
    public bool Works => Step is RestartStep.Waiting or RestartStep.Turn or RestartStep.Entering;
    /// <summary>The wait may be long, and a phone that was dark goes on when it is used again.</summary>
    public bool KeepsAwake => false;

    // ---- the ways through it

    public void Start()
    {
        if (closed || Step != RestartStep.None) return;
        Pause();
        lastLook = Now();
        Show(RestartStep.Waiting);
    }

    public void Yes() { if (Step == RestartStep.Stopped) End(RestartEnd.Login); }
    public void No() => End(RestartEnd.Login);
    public void Back() => End(RestartEnd.Login);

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

    /// <summary>Every now and then, by the window.</summary>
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
            case RestartLook.Ready when !Returns: back = true; Stop(LaunchText.RestartIsBack); break;
            case RestartLook.Ready:
                // once: who had a turn and was sent away comes at the time of their own pause
                enterAt = Now() + (hadTurn ? 0 : (long)(Chance() * spreadSeconds * 1000));
                hadTurn = true;
                Show(RestartStep.Turn);
                break;
            case RestartLook.Unknown: Stop(LaunchText.RestartUnknown); break;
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
            case RestartTry.Unknown: Stop(LaunchText.RestartUnknown); break;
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
        problem = Filled(key, Server);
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

    static string Clock(long ms)
    {
        long s = Math.Max(0, (ms + 999) / 1000);
        return s >= 3600 ? string.Create(CultureInfo.InvariantCulture, $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}") : string.Create(CultureInfo.InvariantCulture, $"{s / 60}:{s % 60:00}");
    }

    string Filled(string key, string with) => string.Format(CultureInfo.InvariantCulture, Text(key), with);
}
