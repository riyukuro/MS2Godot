namespace Ms2.Ui.Hud;

/// <summary>Who wants the address opened. The caller's place in the code decides it, never the data: a packet or a movie
/// has no way to name one.</summary>
public enum WebReason
{
    /// <summary>The server: a packet, a table, a movie or a page. After a "no" its further addresses are dropped for a while.</summary>
    Server,
    /// <summary>Another player's link the server handed on (a cube in a house). As <see cref="Server"/>, and its site is
    /// never opened unasked.</summary>
    Player,
    /// <summary>The player pressed something in one of our own windows. Always answered, also in the pause.</summary>
    Press,
    /// <summary>The player pressed a button for a server's own page in the server list. As <see cref="Press"/>.</summary>
    ServerPage,
    /// <summary>The player pressed a link another player wrote in the chat: a press, and its site is never opened unasked.</summary>
    ChatLink,
}

/// <summary>One open question. <see cref="Answer"/> takes the first answer only.</summary>
public sealed class WebAsk
{
    readonly Action<bool, bool> answered;
    bool done;

    internal WebAsk(WebAddress address, WebReason reason, bool canRemember, Action<bool, bool> answered)
    {
        Address = address; Reason = reason; CanRemember = canRemember; this.answered = answered;
    }

    public WebAddress Address { get; }
    public WebReason Reason { get; }
    /// <summary>"Always open this site" may be offered.</summary>
    public bool CanRemember { get; }
    public bool Done => done;

    public void Answer(bool yes, bool always)
    {
        if (done) return;
        done = true;
        answered(yes, yes && always && CanRemember);
    }
}

/// <summary>
/// "May this address open, for this reason?" Our own addition on purpose: the client hands every address a server names
/// straight to the system browser (ShellExecute, no question). One question at a time, and nothing waits behind it: an
/// address that comes while one is open is dropped. A "no" to the server starts a pause (<see cref="FirstPauseMs"/>, then
/// <see cref="LongPauseMs"/> from the second "no" in a row on) in which that server's addresses are dropped; each open
/// question and each pause writes one log line about it, however many addresses come.
/// </summary>
public sealed class WebQuestions
{
    public const long FirstPauseMs = 60_000, LongPauseMs = 300_000;
    /// <summary>A remembered site opens unasked once in this time; the next address asks again.</summary>
    public const long RememberedEveryMs = 30_000;

    /// <summary>A clock in milliseconds that never goes back.</summary>
    public Func<long> Clock = () => Environment.TickCount64;
    /// <summary>The server the client is on (its login address), "" for none.</summary>
    public Func<string> Server = () => "";
    /// <summary>Shows the question; false when it cannot, and then nothing opens.</summary>
    public Func<WebAsk, bool> Show = _ => false;
    public Action<string> Log = _ => { };
    /// <summary>The sites the player always opens.</summary>
    public readonly WebSites Sites = new();

    sealed class Pause { public int Refusals; public long Until; public bool Logged; }

    readonly Dictionary<string, Pause> pauses = new(StringComparer.Ordinal);
    readonly Dictionary<string, long> opened = new(StringComparer.Ordinal);
    WebAsk open;
    bool dropLogged;

    /// <summary>The question on the screen, or null.</summary>
    public WebAsk Open => open is { Done: false } ? open : null;

    /// <summary>Asks, and calls <paramref name="go"/> with the address in its checked form on a "yes" (at once for a
    /// remembered site). <paramref name="refused"/> runs when it will not open: a "no", a pause, another open question, or an
    /// address that is none.</summary>
    public void May(string url, WebReason reason, Action<string> go, Action refused = null)
    {
        var address = WebAddress.Read(url);
        if (address == null) { Log("web: an address that does not open"); refused?.Invoke(); return; }
        string server = Server() ?? "";
        bool press = reason is WebReason.Press or WebReason.ServerPage or WebReason.ChatLink;
        long now = Clock();
        if (Open != null)
        {
            if (!dropLogged) { dropLogged = true; Log("web: a question is open, further addresses are dropped"); }
            refused?.Invoke();
            return;
        }
        if (!press && pauses.TryGetValue(server, out var pause) && now < pause.Until)
        {
            if (!pause.Logged) { pause.Logged = true; Log("web: the player said no, the server's addresses are dropped for a while"); }
            refused?.Invoke();
            return;
        }
        bool canRemember = address.Https && !address.HasUser && reason is (WebReason.Server or WebReason.Press or WebReason.ServerPage);
        string site = WebSites.Entry(server, address.Key);
        if (canRemember && Sites.Has(server, address.Key) && (!opened.TryGetValue(site, out long last) || now - last >= RememberedEveryMs))
        {
            opened[site] = now;
            go(address.Target);
            return;
        }
        dropLogged = false;
        var ask = new WebAsk(address, reason, canRemember, (yes, always) => Answered(server, site, address, press, yes, always, go, refused));
        open = ask;
        bool shown = false;
        try { shown = Show(ask); }
        finally { if (!shown && open == ask) open = null; }
        if (shown || ask.Done) return;
        Log("web: the question could not be shown, nothing opens");
        refused?.Invoke();
    }

    void Answered(string server, string site, WebAddress address, bool press, bool yes, bool always, Action<string> go, Action refused)
    {
        open = null;
        if (yes)
        {
            if (!press) pauses.Remove(server);
            if (always) Sites.Add(server, address.Key);
            opened[site] = Clock();
            go(address.Target);
            return;
        }
        if (!press)
        {
            if (!pauses.TryGetValue(server, out var pause)) pauses[server] = pause = new Pause();
            pause.Refusals++;
            pause.Until = Clock() + (pause.Refusals == 1 ? FirstPauseMs : LongPauseMs);
            pause.Logged = false;
        }
        refused?.Invoke();
    }
}

/// <summary>The sites that open without a question, each for one server: "server host:port", kept in our settings.</summary>
public sealed class WebSites
{
    public const int Max = 200;

    public Func<string[]> Load = () => [];
    public Action<string[]> Save = _ => { };
    List<string> entries;

    List<string> Entries => entries ??= [.. (Load() ?? []).Where(Valid).Distinct(StringComparer.Ordinal).Take(Max)];

    // the server is a name the player typed or a file gave: no white space may look like the gap before the site
    internal static string Entry(string server, string site) =>
        string.Concat((server ?? "").Where(c => !char.IsWhiteSpace(c))).ToLowerInvariant() + " " + site;

    static bool Valid(string entry) => entry != null && entry.IndexOf(' ') is >= 0 and var gap && gap < entry.Length - 1 && entry.IndexOf(' ', gap + 1) < 0;

    public int Count => Entries.Count;
    public bool Has(string server, string site) => Entries.Contains(Entry(server, site));
    /// <summary>The remembered sites in the order they were added: the server and the site.</summary>
    public IReadOnlyList<(string Server, string Site)> All => [.. Entries.Select(e => (e[..e.IndexOf(' ')], e[(e.IndexOf(' ') + 1)..]))];

    public void Add(string server, string site)
    {
        string entry = Entry(server, site);
        if (Entries.Contains(entry)) return;
        while (Entries.Count >= Max) Entries.RemoveAt(0);
        Entries.Add(entry);
        Save([.. Entries]);
    }

    public void Remove(string server, string site)
    {
        if (Entries.Remove(Entry(server, site))) Save([.. Entries]);
    }

    public void Clear()
    {
        if (Entries.Count == 0) return;
        Entries.Clear();
        Save([]);
    }
}
