using System.Globalization;
using Ms2.Formats.Pack;
using Ms2.Net;
using Ms2.Net.Packets;

namespace Ms2.Ui.Launch;

public enum ServerDataStep
{
    /// <summary>Nothing is asked and nothing runs: before the start and after the end.</summary>
    None,
    /// <summary>The player says whether to load it.</summary>
    Ask,
    /// <summary>And once more on a line that is paid by the byte.</summary>
    Mobile,
    /// <summary>The list is fetched: which files there are to load.</summary>
    Looking,
    Loading,
    /// <summary>All is there and is checked.</summary>
    Testing,
    Failed,
    /// <summary>The game starts again.</summary>
    Restarting,
    /// <summary>It cannot by itself: the player ends it, and the next start goes on.</summary>
    Close,
}

/// <summary>What the login does after the question about a server's data.</summary>
public enum ServerDataEnd
{
    /// <summary>No login: the player went back.</summary>
    Back,
    /// <summary>The login goes on without the optional pack.</summary>
    Without,
    /// <summary>The game ends and starts again with the server's data, or without.</summary>
    Restart,
}

/// <summary>What one server's word on its data means for this run.</summary>
/// <param name="Rule">The pack this run has.</param>
/// <param name="Kept">What the server list keeps of the server's data; null: nothing.</param>
/// <param name="Asked">The run comes from this question (<see cref="ServerStart.Asked"/>).</param>
/// <param name="Passed">The optional pack this run plays without after a load that failed; asked again in the next run.</param>
public readonly record struct ServerDataState(ServerDataRule Rule, KeptPack Kept, bool Asked = false, string Passed = null)
{
    /// <summary>Whether a login goes on without this optional pack: the player has said no to it, or tries one of their own.</summary>
    public bool GoesOn(ServerDataOffer offer) => Rule.Own || offer.List == Passed || offer.List == Kept?.Refused;

    /// <summary>Whether to ask before the login. What this leaves out the login itself still holds up (<see cref="ServerDataHeldException"/>).</summary>
    public bool Opens(ServerDataOffer offer) => offer?.List != Rule.Laid && !Rule.Own
        && (offer == null ? !Asked : offer.Needed || Rule.Laid != null || !GoesOn(offer));
}

/// <summary>
/// The question about a server's own data and its download, without its looks (docs/server-data.md, "The question"): what is asked, the load and the
/// start that follows. The window on a PC and the page on a phone both show this one. All of it runs on the game's thread but the
/// load itself.
/// </summary>
public sealed class ServerDataForm(ServerDataOffer offer, KeptPack kept, ServerDataRule rule) : IAskForm
{
    /// <summary>A change of a pack the player has said yes to is loaded without a question up to this many bytes.</summary>
    public const long QuietChange = 50L << 20;
    /// <summary>A press this soon after a step came up was meant for the one before it.</summary>
    public const int PressMs = 350;
    /// <summary>So often a load looks whether the line has become one that is paid by the byte.</summary>
    const int LineMs = 2000;

    // ---- what it is told and what it tells

    /// <summary>A text by its key (<see cref="LaunchText"/>).</summary>
    public Func<string, string> Text = key => LaunchText.Of(key);
    /// <summary>The server as the player's own list calls it.</summary>
    public string Server = "";
    /// <summary>The question comes before the login, in a run that comes from this question: nothing starts by itself then.</summary>
    public bool Asked;
    /// <summary>The load of an offer.</summary>
    public Func<ServerDataOffer, PackDownload> Download;
    /// <summary>Asks the server for its offer again, after files that were not those of the offer; null when it does not answer.</summary>
    public Func<CancellationToken, Task<ServerDataWord>> Again;
    /// <summary>What is wrong with a pack for the player's game files, or null; on a worker.</summary>
    public Func<ServerPack, string> Fits;
    public Func<string> NifXml;
    /// <summary>The line is paid by the byte.</summary>
    public Func<bool> Metered = () => false;
    /// <summary>Writes what is kept of the server's data into the server list; false when that did not work.</summary>
    public Func<KeptPack, bool> Keep = _ => true;
    /// <summary>The game is to start again with this pack (null: none) and to go on to the server.</summary>
    public Func<string, RestartAnswer> Restart = _ => RestartAnswer.Cannot;
    /// <summary>The game ends, and its next start goes on; false when that cannot be kept.</summary>
    public Func<string, bool> EndFor = _ => false;
    /// <summary><see cref="QuietChange"/>.</summary>
    public long Quiet = QuietChange;
    public Func<long> Clock = () => Environment.TickCount64;
    /// <summary>Something that shows is different now.</summary>
    public Action Changed;
    /// <summary>The question is over, once. The second word: the optional pack was not refused, only not to be had.</summary>
    public Action<ServerDataEnd, bool> Ended;
    /// <summary>For the log: no name of a server and no address.</summary>
    public Action<string> Log;

    public ServerDataOffer Offer { get; private set; } = offer;
    public ServerDataStep Step { get; private set; }

    // ---- what it shows

    public string Title => Text(LaunchText.Pack);
    /// <summary>The pack's own name, "" when the server has none any more.</summary>
    public string PackName => Offer?.Name ?? "";
    /// <summary>The question or what happens.</summary>
    public string Line => Step switch
    {
        ServerDataStep.Ask => Filled(update ? LaunchText.PackChanged : Offer.Needed ? LaunchText.PackNeeded : LaunchText.PackOffered, Server),
        ServerDataStep.Mobile => Filled(LaunchText.PackMobile, ByteText.Of(size)),
        ServerDataStep.Looking => Text(LaunchText.PackLooking),
        ServerDataStep.Loading => Text(LaunchText.PackLoading),
        ServerDataStep.Testing => Text(LaunchText.PackTesting),
        ServerDataStep.Failed => problem,
        ServerDataStep.Restarting => Filled(LaunchText.Restarting, Server),
        ServerDataStep.Close => Filled(LaunchText.AskClose, Server),
        _ => "",
    };
    /// <summary>What the data does, under the question.</summary>
    public string What => Step == ServerDataStep.Ask ? Text(LaunchText.PackWhat) : "";
    public string SizeText => Step == ServerDataStep.Ask ? Filled(LaunchText.PackSize, ByteText.Of(size)) : "";
    /// <summary>That a stopped load goes on where it was.</summary>
    public string Note => Step == ServerDataStep.Loading || (Step is ServerDataStep.Ask or ServerDataStep.Failed && stopped) ? Text(LaunchText.PackStays) : "";
    public bool HasBar => Step is ServerDataStep.Loading or ServerDataStep.Testing;
    /// <summary>How far the load is, 0 to 1, and then the check.</summary>
    public double Part => Step == ServerDataStep.Testing ? tested : of > 0 ? Math.Clamp((double)got / of, 0, 1) : 0;
    public string Progress => Step == ServerDataStep.Loading && of > 0
        ? string.Format(CultureInfo.InvariantCulture, Text(LaunchText.PhoneProgress), ByteText.Of(got), ByteText.Of(of)) : "";

    /// <summary>The two buttons, "" for one that is not there.</summary>
    public string YesText => Step switch
    {
        ServerDataStep.Ask or ServerDataStep.Mobile => Text(LaunchText.PackLoad),
        ServerDataStep.Failed => again ? Text(LaunchText.PackTry) : "",
        ServerDataStep.Close => Text(LaunchText.Ok),
        _ => "",
    };
    public string NoText => Step switch
    {
        ServerDataStep.None or ServerDataStep.Restarting => "",
        ServerDataStep.Ask or ServerDataStep.Failed when Optional => Text(LaunchText.PackWithout),
        _ => Text(LaunchText.Cancel),
    };
    /// <summary>Work is under way: the window counts its progress and a phone keeps its screen on.</summary>
    public bool Works => Step is ServerDataStep.Looking or ServerDataStep.Loading or ServerDataStep.Testing;

    string IAskForm.Subject => PackName;
    bool IAskForm.Warns => Step == ServerDataStep.Failed;
    int IAskForm.StepKey => (int)Step;
    bool IAskForm.KeepsAwake => Works;
    void IAskForm.Bind(Action changed, Action ended)
    {
        Changed = changed;
        Ended += (_, _) => ended();
    }

    bool Optional => Offer is { Needed: false };

    KeptPack kept = kept;
    bool update;            // the player has said yes to an earlier state of the pack
    long size;              // what the question names
    long got, of;
    double tested;
    string problem = "";
    bool again;             // the failure may be over at the next try
    bool startFailed;       // all is loaded, only the start did not work
    string next;            // the pack the next run is with
    bool stopped;
    bool stale;             // the files were not those of the offer: it is asked for again
    bool closed;
    bool paidYes;           // the player has said yes to a line that is paid by the byte, for this load
    bool toMobile;          // the load is stopped to ask that
    long lineSeen;
    long shown;
    PackDownload load;
    CancellationTokenSource work;

    // ---- the ways through it

    /// <summary>Asks, or goes on by itself where nothing is to be asked. Once, after everything above is set.</summary>
    public async void Start() => await StartAsync();

    internal Task StartAsync()
    {
        if (closed || Step != ServerDataStep.None) return Task.CompletedTask;
        return DecideAsync();
    }

    Task DecideAsync()
    {
        if (Offer == null || (Optional && Offer.List == kept?.Refused && rule.Laid != null))
        {
            // the server has none any more, or the player said no to the new one: this run's comes off
            if (Offer == null && kept?.List != null && !Store(kept with { List = null, Loading = kept.List })) return Task.CompletedTask;
            Go(null);
            return Task.CompletedTask;
        }
        update = kept?.List != null && kept.List != Offer.List;
        size = Offer.Size;
        if (kept?.List != null && !Asked) return LoadAsync(false, false);
        Show(ServerDataStep.Ask);
        return Task.CompletedTask;
    }

    public async void Yes() => await YesAsync();

    internal Task YesAsync()
    {
        if (closed || TooSoon) return Task.CompletedTask;
        switch (Step)
        {
            case ServerDataStep.Ask:
                if (!Metered()) return LoadAsync(true, false);
                Show(ServerDataStep.Mobile);
                break;
            case ServerDataStep.Mobile: return LoadAsync(true, true);
            case ServerDataStep.Failed when again:
                if (startFailed) { Go(next); break; }
                if (Offer == null) return DecideAsync();
                return stale && Again != null ? AskAgainAsync() : LoadAsync(true, false);
            case ServerDataStep.Close:
                if (EndFor(next)) { Show(ServerDataStep.Restarting); End(ServerDataEnd.Restart); }
                else Fail(LaunchText.NotStarted, true, start: true);
                break;
        }
        return Task.CompletedTask;
    }

    /// <summary>The second button: without the pack where that can be, else back.</summary>
    public void No()
    {
        if (closed || TooSoon) return;
        if (Step is ServerDataStep.Failed && Optional && !startFailed) { Without(false); return; }
        if (Step is ServerDataStep.Ask && Optional) { Without(true); return; }
        Leave();
    }

    /// <summary>Escape, Back and the cross: one step back, and nothing is decided.</summary>
    public void Back()
    {
        if (closed || TooSoon) return;
        Leave();
    }

    void Leave()
    {
        switch (Step)
        {
            case ServerDataStep.Mobile: Show(ServerDataStep.Ask); break;
            case ServerDataStep.Looking or ServerDataStep.Loading or ServerDataStep.Testing: work?.Cancel(); break;     // the load ends first, then the question is back
            case ServerDataStep.Ask or ServerDataStep.Failed or ServerDataStep.Close: End(ServerDataEnd.Back); break;
        }
    }

    void Without(bool refused)
    {
        // a no that cannot be written down is one for this run
        if (refused && Keep(new KeptPack(Refused: Offer.List))) kept = new KeptPack(Refused: Offer.List);
        else refused = false;
        if (rule.Laid != null && !rule.Own) Go(null);
        else End(ServerDataEnd.Without, !refused);
    }

    /// <param name="yes">The player has just said yes; else to an earlier state of the pack.</param>
    /// <param name="paid">And knows that the line is paid by the byte.</param>
    async Task LoadAsync(bool yes, bool paid)
    {
        using var stop = work = new CancellationTokenSource();
        (got, of, tested, stopped, stale, startFailed) = (0, 0, 0, false, false, false);
        (paidYes, toMobile, lineSeen) = (paid, false, Clock());
        Show(ServerDataStep.Looking);
        try
        {
            using (load = Download(Offer))
            {
                long needs = await load.ListAsync(stop.Token);
                if (closed) return;
                stop.Token.ThrowIfCancellationRequested();
                if (needs > 0 && (!yes && needs > Quiet || !paid && Metered()))
                {
                    size = needs;
                    Show(!yes && needs > Quiet ? ServerDataStep.Ask : ServerDataStep.Mobile);
                    return;
                }
                // the files are named before they come: a client that cleans up in between leaves them
                if (!Store(kept?.List != null ? kept with { Loading = Offer.List, Refused = null } : new KeptPack(null, Offer.Name, Offer.Size, null, Offer.List))) return;
                of = needs;
                Show(needs > 0 ? ServerDataStep.Loading : ServerDataStep.Testing);
                await load.LoadAsync(Fits, NifXml, stop.Token);
                if (closed) return;
                stop.Token.ThrowIfCancellationRequested();
                if (!Store(new KeptPack(Offer.List, Offer.Name, Offer.Size))) return;       // while the store is held: nobody cleans before the name stands
                Log?.Invoke($"{Offer.List[..8]}: loaded");
            }
            load = null;
            Go(Offer.List);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            if (closed) return;
            stopped = of > 0;
            Show(toMobile ? ServerDataStep.Mobile : ServerDataStep.Ask);
        }
        catch (PackLoadException e)
        {
            if (closed) return;
            Log?.Invoke($"{Offer.List[..8]}: not loaded: {e.Fault}");
            stopped = of > 0 && e.Fault is PackFault.Unreachable or PackFault.NoSpace;
            stale = e.Fault == PackFault.Changed;
            Fail(KeyOf(e.Fault), e.Fault is PackFault.Unreachable or PackFault.Changed or PackFault.NoSpace or PackFault.Disk, e.Fault == PackFault.NoSpace ? ByteText.Of(load.Needs) : null);
        }
        catch (Exception e)
        {
            if (closed) return;
            Log?.Invoke($"{Offer.List[..8]}: not loaded: {e.GetType().Name}");
            Fail(LaunchText.PackDisk, true);
        }
        finally { (work, load) = (null, null); }
    }

    /// <summary>The owner has put other files there: the server may name them by now.</summary>
    async Task AskAgainAsync()
    {
        using var stop = work = new CancellationTokenSource();
        Show(ServerDataStep.Looking);
        ServerDataWord word = null;
        try { word = await Again(stop.Token); }
        catch (Exception) { }
        work = null;
        if (closed) return;
        if (stop.IsCancellationRequested) { Show(ServerDataStep.Ask); return; }
        if (word == null) { stale = true; Fail(LaunchText.PackUnreachable, true); return; }
        bool same = word.Offer?.List == Offer.List;
        Offer = word.Offer;
        if (Offer != null && Offer.List == rule.Laid) { End(ServerDataEnd.Without); return; }       // back to what this run has
        if (same) await LoadAsync(true, false);
        else if (Offer == null && rule.Laid == null) End(ServerDataEnd.Without);
        else await DecideAsync();
    }

    static string KeyOf(PackFault fault) => fault switch
    {
        PackFault.Address => LaunchText.PackBadAddress,
        PackFault.Unreachable => LaunchText.PackUnreachable,
        PackFault.Changed => LaunchText.PackMoved,
        PackFault.Broken => LaunchText.PackBroken,
        PackFault.Newer => LaunchText.PackNewer,
        PackFault.Larger => LaunchText.PackLarger,
        PackFault.NoSpace => LaunchText.PackNoSpace,
        _ => LaunchText.PackDisk,
    };

    bool Store(KeptPack now)
    {
        if (now != kept && !Keep(now)) { Fail(LaunchText.PackDisk, true); return false; }
        kept = now;
        return true;
    }

    /// <summary>The next run: the pack is all there, or there is none.</summary>
    void Go(string pack)
    {
        next = pack;
        switch (Restart(pack))
        {
            case RestartAnswer.Goes: Show(ServerDataStep.Restarting); End(ServerDataEnd.Restart); break;
            case RestartAnswer.Cannot: Show(ServerDataStep.Close); break;
            default: Fail(LaunchText.NotStarted, true, start: true); break;
        }
    }

    void Fail(string key, bool tryAgain, string with = null, bool start = false)
    {
        (problem, again, startFailed) = (with == null ? Text(key) : Filled(key, with), tryAgain, start);
        Show(ServerDataStep.Failed);
    }

    bool TooSoon => Clock() - shown < PressMs;

    void Show(ServerDataStep step)
    {
        if (!Works) shown = Clock();        // from one part of the load to the next Cancel stays Cancel
        Step = step;
        if (!Works) shown = Clock();
        Changed?.Invoke();
    }

    /// <summary>For the window, some times a second while <see cref="Works"/>: how far the load is.</summary>
    public void Look()
    {
        if (closed || load == null || Step is not (ServerDataStep.Loading or ServerDataStep.Testing)) return;
        var had = (got, of, tested);
        (got, of, tested) = (load.Got, load.Of, load.Checked);
        var step = of > 0 && got < of ? ServerDataStep.Loading : ServerDataStep.Testing;
        if (step != Step) Show(step);
        else if (had != (got, of, tested)) Changed?.Invoke();
        if (step == ServerDataStep.Loading) LookAtLine();
    }

    /// <summary>A phone that leaves the Wi-Fi in the middle of the load: the rest is asked about, and what came stays.</summary>
    void LookAtLine()
    {
        if (paidYes || toMobile || work is not { IsCancellationRequested: false } || Clock() - lineSeen < LineMs) return;
        lineSeen = Clock();
        if (!Metered()) return;
        (toMobile, size) = (true, of - got);
        work.Cancel();
    }

    string Filled(string key, string with) => string.Format(CultureInfo.InvariantCulture, Text(key), with);

    void End(ServerDataEnd how, bool notRefused = false)
    {
        var tell = Ended;
        Close();
        tell?.Invoke(how, notRefused);
    }

    /// <summary>The login the question belongs to is over, or another question comes: nothing is decided.</summary>
    public void Drop()
    {
        if (!closed) End(ServerDataEnd.Back);
    }

    /// <summary>The window goes, whatever runs: a load ends by itself and what came of it stays.</summary>
    public void Close()
    {
        if (closed) return;
        closed = true;
        (Changed, Ended) = (null, null);
        work?.Cancel();
    }
}
