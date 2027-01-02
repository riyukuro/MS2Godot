using System.Globalization;
using Ms2.Formats.Options;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Launch;

public enum ServerState { Unasked, Asking, Up, Down }

/// <summary>What the page asks the player over its list.</summary>
public enum ServerAsk
{
    None, Add, Edit, Remove, Down, Quit,
    /// <summary>The server is of the other version than its game files.</summary>
    Files,
    /// <summary>The server needs other game files, and the game cannot start itself again.</summary>
    Close,
    /// <summary>A server's own link is to open in the web browser.</summary>
    Web,
}

/// <summary>What became of the wish to start again with other game files.</summary>
public enum RestartAnswer { Goes, Cannot, Failed }

/// <summary>
/// The page before the login, without its looks: the saved servers and how they answered, the chosen one, what is asked, and what
/// each button does. The window, the phone page and the plain page (without the client's art) all show this one.
/// All of it runs on the thread that made it; only the asking of the servers does not.
/// </summary>
public sealed class ServerBrowser
{
    /// <summary>The longest name and address the fields take.</summary>
    public const int NameLength = 40, AddressLength = 253 + 6;        // a host name has at most 253 letters

    /// <summary>What is known of a server at the address it had then.</summary>
    sealed class Seen(string address) { public readonly string Address = address; public ServerState State; public int Ms; public ServerInfo Info; }

    readonly ServerList list;
    readonly string path;
    readonly Dictionary<int, Seen> seen = new();
    readonly CancellationTokenSource life = new();

    public ServerBrowser(ServerList list, string path)
    {
        (this.list, this.path) = (list, path);
        Chosen = -1;
        Follow(null);
    }

    // ---- what it is told and what it tells

    /// <summary>A text by its key (<see cref="LaunchText"/>).</summary>
    public Func<string, string> Text = key => LaunchText.Of(key);
    public Func<bool> Streaming = () => false;
    public Func<DateTime> Now = () => DateTime.UtcNow;
    /// <summary>The player's own clock, for the times of a server.</summary>
    public TimeZoneInfo Zone = TimeZoneInfo.Local;
    public Func<string, int, CancellationToken, Task<ServerAnswer>> Probe = ServerProbe.Ask;
    /// <summary>What a server that says so tells of itself, as <see cref="ServerInfoReader.Read"/> gives it.</summary>
    public Func<string, int, string, CancellationToken, IAsyncEnumerable<ServerInfo>> ReadInfo = (_, _, _, _) => Silent();
#pragma warning disable CS1998      // nothing to wait for
    static async IAsyncEnumerable<ServerInfo> Silent() { yield break; }
#pragma warning restore CS1998
    /// <summary>A server answered, at this host and port: for what the login screen wants to know of it (<see cref="RegisterOffers"/>).</summary>
    public Action<string, int, ServerAnswer> Heard;
    /// <summary>What was known of the web login at this address goes (<see cref="WebLoginMemory.Forget"/>).</summary>
    public Action<string, int> Forgotten;
    /// <summary>Something that shows is different now.</summary>
    public Action Changed;
    /// <summary>A question came up or went.</summary>
    public Action Asked;
    public Action<string, int> Connecting;
    public Action SinglePlayer, Options, Quitting;
    /// <summary>Opens an address in the web browser, after the player's yes.</summary>
    public Action<string> OpenWeb;
    /// <summary>What the system said when the list could not be written: for the log, the page has its own words.</summary>
    public Action<string> NotSaved;

    // the game files: a page that knows no folders (null) connects with whatever is loaded
    /// <summary>The folder this run plays with, and the one of all servers without their own.</summary>
    public Func<string> LoadedFiles = () => null, CommonFiles = () => null;
    public Func<ServerKind> LoadedGame = () => ServerKind.Unknown;
    /// <summary>Whether this run is right for a server with this data pack (the hash of its list, null = the plain game).</summary>
    public Func<string, bool> LoadedPack = _ => true;
    /// <summary>A server's data pack is not named any more: its files can go.</summary>
    public Action PackGone;
    /// <summary>Checks a folder, on a worker: a disk can be slow or gone.</summary>
    public Func<string, Task<FolderAnswer>> ReadFiles = dir => Task.Run(() => GameFolder.Read(dir));
    /// <summary>Opens the choice of a folder; <see cref="ChoseFiles"/> gets the answer.</summary>
    public Action PickFiles;
    /// <summary>The game is to start again with this folder (null = the common one) and the server's data pack, and to go on to the server.</summary>
    public Func<ServerEntry, string, RestartAnswer> Restart = (_, _) => RestartAnswer.Cannot;
    /// <summary>The game ends, and its next start goes on to the server with this folder; false when that cannot be kept.</summary>
    public Func<ServerEntry, string, bool> EndFor = (_, _) => false;

    void Tell() => Changed?.Invoke();

    // ---- the list: the last used server stands first, the others as they were added

    int[] rows = Array.Empty<int>();
    int last = -1;
    public int Count => rows.Length;
    /// <summary>The chosen row, -1 for none.</summary>
    public int Chosen { get; private set; }

    void Order()
    {
        last = list.LastUsed;
        rows = new int[list.Count];
        int n = 0;
        if (last >= 0) rows[n++] = last;
        for (int i = 0; i < rows.Length; i++) if (i != last) rows[n++] = i;
    }

    /// <summary>
    /// The rows as the list has them now, with the entry of this number chosen, or the row that stands in its place when it is gone.
    /// Returns the entries nothing is known of. Another client's changes come in with each save, so any row can be another one after it.
    /// </summary>
    List<ServerEntry> Follow(int? chosen)
    {
        var fresh = new List<ServerEntry>();
        foreach (var e in list.Entries)
        {
            if (seen.TryGetValue(e.Id, out var s) && s.Address == e.Address) continue;
            seen[e.Id] = new Seen(e.Address) { Info = e.Info };      // what it said last time, until it answers
            fresh.Add(e);
        }
        foreach (int id in seen.Keys.Where(id => list.Entries.All(e => e.Id != id)).ToList()) seen.Remove(id);
        HasInfo = seen.Values.Any(v => v.Info != null);
        Order();
        int at = chosen is { } wanted ? Array.FindIndex(rows, r => list.Entries[r].Id == wanted) : -1;
        Chosen = at >= 0 ? at : Math.Min(Math.Max(Chosen, 0), Count - 1);
        // the row a question was about is gone
        if (at < 0 && chosen != null && Question is ServerAsk.Edit or ServerAsk.Remove or ServerAsk.Down or ServerAsk.Files or ServerAsk.Close or ServerAsk.Web) Open(ServerAsk.None);
        return fresh;
    }

    int? ChosenId => Chosen < 0 ? null : At(Chosen).Id;

    /// <summary>Writes the list, and shows what another client changed in it.</summary>
    bool Save(int? chosen, out string problem)
    {
        bool saved = list.Save(path, out problem);
        foreach (var e in Follow(chosen)) Ask(e);
        return saved;
    }

    ServerEntry At(int row) => list.Entries[rows[row]];
    Seen SeenAt(int row) => seen[At(row).Id];

    /// <summary>The number of the server in this row: it keeps it when the rows change.</summary>
    public int IdOf(int row) => At(row).Id;
    public bool IsLast(int row) => rows[row] == last;
    public ServerState StateOf(int row) => SeenAt(row).State;
    public int MsOf(int row) => SeenAt(row).Ms;
    public ServerKind KindOf(int row) => At(row).Kind;

    /// <summary>What the server in this row tells of itself, null for nothing. While streaming it stays hidden: its texts and its picture
    /// name the server.</summary>
    public ServerInfo InfoOf(int row) => Streaming() ? null : SeenAt(row).Info;
    /// <summary>One of the servers tells something of itself: the page has a place for it.</summary>
    public bool HasInfo { get; private set; }
    /// <summary>Who plays there, of how many: "" when the server does not say or does not answer.</summary>
    public string PlayersText(int row) => StateOf(row) != ServerState.Up || SeenAt(row).Info is not { Players: { } n } info ? "" : info.Most is { } most
        ? n.ToString(CultureInfo.InvariantCulture) + " / " + most.ToString(CultureInfo.InvariantCulture) : n.ToString(CultureInfo.InvariantCulture);
    public string PlayersLine(int row) => PlayersText(row) is { Length: > 0 } n ? Filled(LaunchText.PlayersOnline, n) : "";

    long Seconds => new DateTimeOffset(Now()).ToUnixTimeSeconds();
    /// <summary>The rates of a server when one of them is not 1x; null when it does not say, does not answer, or they have ended since.</summary>
    public ServerRateSet? RatesOf(int row) => RatesOf(row, Seconds);
    ServerRateSet? RatesOf(int row, long now) =>
        StateOf(row) == ServerState.Up && InfoOf(row) is { Rates: { IsOne: false } rates } info && !(info.RatesEnd <= now) ? rates : null;
    /// <summary>The game's own picture (Resource/Image) that stands for a server's rates in its row, null for none.</summary>
    public string RatesPicture(int row) => RatesOf(row) is not { } rates ? null
        : rates.KillExp != ServerRateSet.One || rates.QuestExp != ServerRateSet.One ? ExpPicture : DropPicture;
    public const string ExpPicture = "etc/exp.png", DropPicture = "skill/icon/bossdropratebonus_lv3.png";
    /// <summary>What the picture's tip says, a name and a value each: the rates that are not 1x.</summary>
    public List<(string Name, string Value)> RatesRows(int row) => RatesOf(row) is { } rates ? RatesWords.Rows(rates, Text) : new();
    /// <summary>The seconds until they end, null when they stay.</summary>
    public int? RatesLeft(int row)
    {
        long now = Seconds;         // read once: what is left is never 0
        return RatesOf(row, now) != null && InfoOf(row).RatesEnd is { } end ? (int) Math.Min(int.MaxValue, end - now) : null;
    }
    /// <summary>"Until 18:00", "" when they stay.</summary>
    public string RatesUntil(int row) => string.Concat(RatesUntilParts(row));
    /// <summary>The same in the order of the language: the words before the time, the time and the words after it; empty when they stay.</summary>
    public string[] RatesUntilParts(int row)
    {
        if (RatesLeft(row) == null) return [];
        string time = RatesWords.Time(InfoOf(row).RatesEnd.Value, Seconds, Text, Zone), all = Filled(LaunchText.RatesUntil, time);
        int at = all.IndexOf(time, StringComparison.Ordinal);
        return at < 0 ? [all, "", ""] : [all[..at], time, all[(at + time.Length)..]];
    }
    /// <summary>The parts of a line as they are drawn: each without the spaces at its ends, and how far from the line's start it stands
    /// so that the line looks as if it were drawn in one.</summary>
    public static IEnumerable<(string Text, double X, bool Value)> Placed(string[] parts, Func<string, double> width)
    {
        string before = "";
        for (int i = 0; i < parts.Length; i++)
        {
            before += parts[i];
            if (parts[i].Trim() is { Length: > 0 } s) yield return (s, Math.Max(0, width(before.TrimEnd()) - width(s)), i == 1);
        }
    }
    /// <summary>The seconds until the first of the events in the list ends, null for none: its row changes then.</summary>
    public int? NextEnd()
    {
        int? next = null;
        for (int i = 0; i < Count; i++) if (RatesLeft(i) is { } left && !(next <= left)) next = left;
        return next;
    }

    /// <summary>What stands in the place of a server's words when it has none.</summary>
    public string InfoMissing(int row) => Streaming() ? Text(LaunchText.InfoHidden) : SeenAt(row).Info != null ? "" : StateOf(row) == ServerState.Up ? Text(LaunchText.InfoNone) : StateText(row);

    /// <summary>The name to show. While streaming every row has the same one and its number.</summary>
    public string NameOf(int row) => Streaming() ? StreamerMode.WorldName(At(row).Name, true) + " " + (row + 1).ToString(CultureInfo.InvariantCulture) : At(row).Name;
    public string AddressOf(int row) => StreamerMode.ServerAddress(At(row).Address, Streaming());
    public string KindText(int row) => At(row).Kind switch { ServerKind.Korean => Text(LaunchText.Korean), ServerKind.Global => Text(LaunchText.Global), _ => "" };
    /// <summary>The server's own game files, "" when it uses those of all; while streaming only that it has some.</summary>
    public string FilesOf(int row) => At(row).Files is not { } own ? "" : Streaming() ? Text(LaunchText.FilesOwn) : GameFolder.End(own);
    public string StateText(int row) => StateOf(row) switch
    {
        ServerState.Up => Text(LaunchText.Up), ServerState.Down => Text(LaunchText.Down), ServerState.Asking => Text(LaunchText.Checking), _ => "",
    };
    public string MsText(int row) => StateOf(row) == ServerState.Up ? string.Format(CultureInfo.InvariantCulture, Text(LaunchText.Ms), Math.Max(1, MsOf(row))) : "";

    public const int Bars = 4;
    /// <summary>How many of the four bars of the signal are lit: all up to 80 ms, one from 250 on.</summary>
    public int BarsOf(int row) => StateOf(row) != ServerState.Up ? 0 : MsOf(row) switch { <= 80 => 4, <= 150 => 3, <= 250 => 2, _ => 1 };

    public void Choose(int row)
    {
        if (row < 0 || row >= Count || row == Chosen) return;
        Chosen = row;
        going++;
        Say(null);
        Tell();
    }

    /// <summary>The next row that way; false at the list's end.</summary>
    public bool Step(int by)
    {
        if (Count == 0) return false;
        int to = Math.Clamp(Chosen + by, 0, Count - 1);
        if (to == Chosen) return false;
        Choose(to);
        return true;
    }

    // ---- the note under the list

    /// <summary>What went wrong or why something cannot be done, "" for nothing.</summary>
    public string Note { get => note.Length == 0 && Chinese ? Text(LaunchText.FilesChinese) : note; private set => note = value; }
    string note = "";
    /// <summary>The note only informs: nothing went wrong.</summary>
    public bool NoteInforms => note.Length == 0;
    /// <summary>The loaded files are the Chinese ones: while there is nothing else to say, the page tells which servers they fit.</summary>
    bool Chinese => chinese ??= LoadedGame() == ServerKind.Chinese;
    bool? chinese;
    void Say(string key) => Note = key == null ? "" : Text(key);
    void SayOfFiles(string problem) => Note = Filled(LaunchText.FilesOf, Text(problem));
    string Filled(string key, string with) => string.Format(CultureInfo.InvariantCulture, Text(key), with);

    /// <summary>The game started with a server's own files and could not use them: it is on the list with those of all servers.</summary>
    public void FilesFailed(string problem) { SayOfFiles(problem); Tell(); }

    // ---- asking the servers

    /// <summary>Servers that have not answered yet.</summary>
    public int Pending => open.Count;

    /// <summary>Asks every server again.</summary>
    public void Refresh()
    {
        foreach (var e in list.Entries.ToList()) Ask(e);
        Tell();
    }

    /// <summary>The addresses asked right now. A server gets one question at a time, however often it stands in the list or is asked for.</summary>
    readonly HashSet<string> open = new(StringComparer.OrdinalIgnoreCase);

    async void Ask(ServerEntry e)
    {
        if (!seen.TryGetValue(e.Id, out var s)) return;     // another client removed it while the others were asked
        // a server that is known to be up keeps its signal until the new one is there
        if (s.State != ServerState.Up) s.State = ServerState.Asking;
        if (!open.Add(e.Address)) return;       // the answer under way is for this row too
        var answer = await Probe(e.Host, e.Port, life.Token);
        open.Remove(e.Address);
        if (life.IsCancellationRequested) return;
        Heard?.Invoke(e.Host, e.Port, answer);
        for (int i = 0; i < list.Count; i++)
        {
            var row = list.Entries[i];
            if (!string.Equals(row.Address, e.Address, StringComparison.OrdinalIgnoreCase) || !seen.TryGetValue(row.Id, out s)) continue;
            (s.State, s.Ms) = (answer.Up ? ServerState.Up : ServerState.Down, answer.Ms);
            learned |= list.Learn(i, answer.Kind);
        }
        if (answer.WebLogin) learned |= list.LearnWebLogin(e.Host, e.Port);
        if (answer.Up && !answer.Tells) Told(e, null);      // one that does not answer keeps what it said last
        Settle();
        if (answer.Tells) Inform(e);
    }

    /// <summary>What the server tells of itself comes after its signal, and its picture last: nothing on the page waits for them.</summary>
    async void Inform(ServerEntry e)
    {
        await foreach (var info in ReadInfo(e.Host, e.Port, e.Info?.Picture, life.Token))
        {
            if (life.IsCancellationRequested) return;
            Told(e, info);
            Settle();
        }
    }

    void Told(ServerEntry e, ServerInfo info)
    {
        for (int i = 0; i < list.Count; i++)
        {
            var row = list.Entries[i];
            if (!string.Equals(row.Address, e.Address, StringComparison.OrdinalIgnoreCase) || !seen.TryGetValue(row.Id, out var s)) continue;
            s.Info = info;
            learned |= list.LearnInfo(i, info?.Lasting);
        }
        HasInfo = seen.Values.Any(v => v.Info != null);
    }

    /// <summary>A server's picture is there to be drawn.</summary>
    public void PictureCame() => Tell();

    /// <summary>The picture with this hash is not here or cannot be shown: its server stands without one, until it gives it again.</summary>
    public void NoPicture(string hash)
    {
        foreach (var s in seen.Values)
            if (s.Info?.Picture == hash) s.Info = (s.Info with { Picture = "", PictureWidth = 0, PictureHeight = 0 }).OrNull;
        HasInfo = seen.Values.Any(v => v.Info != null);
        Tell();
    }

    /// <summary>What was learned is written once no server is waited for.</summary>
    void Settle()
    {
        if (Pending == 0 && learned) { learned = false; Save(ChosenId, out _); }
        Tell();
    }
    bool learned;

    /// <summary>The page goes: whatever still answers is not heard.</summary>
    public void Close()
    {
        EndWeb(false);
        life.Cancel();
        going++;
        Changed = Asked = null;
    }

    // ---- the buttons

    /// <summary>The game starts again: nothing on the page does anything any more.</summary>
    public bool Leaving { get; private set; }

    /// <summary>To the chosen server. One that did not answer may still take the player: that is asked first.</summary>
    public void Connect()
    {
        if (Leaving) return;
        if (Chosen < 0) { Say(LaunchText.Choose); Tell(); return; }
        if (StateOf(Chosen) == ServerState.Down) Open(ServerAsk.Down); else Join();
    }

    /// <summary>The version of the files that <see cref="ServerAsk.Files"/> asks about.</summary>
    ServerKind askedOf;

    /// <summary>Counts what makes a connection under way old: another choice, a question, the page's end.</summary>
    int going;

    /// <summary>
    /// Connects, when the server's game files and its data pack are the loaded ones; else the game starts again with them, once they are checked. Files of
    /// the other version than the server's are told first: the player may still want to connect with them.
    /// </summary>
    async void Join()
    {
        var e = At(Chosen);
        int turn = ++going;
        string wanted = e.Files ?? CommonFiles(), loaded = LoadedFiles();
        bool files = loaded == null || wanted == null || GameFolder.Same(wanted, loaded), there = files && LoadedPack(e.Data?.List);
        ServerKind game;
        if (files) game = LoadedGame();
        else
        {
            Say(LaunchText.FilesChecking);
            Tell();
            var read = await ReadFiles(wanted);
            if (turn != going) return;
            Say(null);
            if (read.Problem != null) { SayOfFiles(read.Problem); Tell(); return; }
            game = read.Kind;
        }
        int at = list.IndexOf(e.Id);
        if (at < 0) return;
        e = list.Entries[at];           // the server can have told its version meanwhile
        if (!e.AnyFiles && !GameFolder.Fits(e.Kind, game)) { askedOf = game; Open(ServerAsk.Files); return; }
        if (there)
        {
            Mark(e);
            Connecting?.Invoke(e.Host, e.Port);
            return;
        }
        switch (Restart(e, e.Files))
        {
            case RestartAnswer.Goes:
                Note = Filled(LaunchText.Restarting, NameOf(Chosen));       // before the rows can change
                Mark(e);
                Leaving = true;
                break;
            case RestartAnswer.Cannot: Open(ServerAsk.Close); return;
            default: Say(LaunchText.NotStarted); break;
        }
        Tell();
    }

    /// <summary>The server is the last played one from now on. The page goes, so its rows stay where they are, unless another client
    /// changed the list: they are the numbers of other servers then, or of none.</summary>
    void Mark(ServerEntry e)
    {
        var shown = rows.Select(r => list.Entries[r]).ToList();
        if (list.IndexOf(e.Id) is >= 0 and var at) list.Use(at, Now());
        list.Save(path, out _);         // only the mark of the last one is lost when this fails
        bool same = list.Count == shown.Count;
        for (int i = 0; same && i < shown.Count; i++) same = (At(i).Id, At(i).Address) == (shown[i].Id, shown[i].Address);
        if (same) return;
        foreach (var fresh in Follow(e.Id)) Ask(fresh);
    }

    public void PlaySingle() { if (!Leaving) SinglePlayer?.Invoke(); }
    public void OpenOptions() { if (!Leaving) Options?.Invoke(); }

    // ---- what is asked

    public ServerAsk Question { get; private set; }
    /// <summary>What stands in the two fields.</summary>
    public string NameText = "", AddressText = "";
    /// <summary>How long a name the field takes: one from the file can be longer than a new one, and is not cut by an edit.</summary>
    public int NameRoom { get; private set; } = NameLength;
    /// <summary>What is wrong with them, "" for nothing.</summary>
    public string Error { get; private set; } = "";
    public bool HasFields => Question is ServerAsk.Add or ServerAsk.Edit;

    /// <summary>The dialog opened for the sake of its game files: the keys begin there.</summary>
    public bool AtFiles { get; private set; }
    /// <summary>The folder in the dialog, null = the one of all servers.</summary>
    public string Files { get; private set; }
    ServerKind filesGame;
    bool checking;         // a folder is being checked
    int filesTurn;

    /// <summary>The folder as the dialog shows it: the version of its files and its end.</summary>
    public string FilesText => checking ? Text(LaunchText.FilesChecking) : Files == null ? Text(LaunchText.FilesDefault)
        : string.Join(" \u00b7 ", new[] { Named(filesGame), Streaming() ? Text(LaunchText.FilesOwn) : GameFolder.End(Files) }.Where(t => t.Length > 0));
    /// <summary>The button beside it: to a folder, or back to the one of all servers.</summary>
    public string FilesButton => Text(Files == null ? LaunchText.FilesPick : LaunchText.FilesDefault);
    /// <summary>The server of the dialog took passwords over https once: a line says so, with a button that lets it be forgotten with the save.
    /// The line is there from the opening of the dialog or not at all: an answer that comes while it is open moves nothing in it.</summary>
    public bool HasWeb { get; private set; }
    public bool WebGoes { get; private set; }
    public string WebText => Text(WebGoes ? LaunchText.WebGoes : LaunchText.WebKnown);
    public void ForgetWeb()
    {
        if (!HasWeb || WebGoes) return;
        WebGoes = true;
        Tell();
    }

    /// <summary>What is kept of the server's data pack when the dialog opens: a line with its name and size has a button that lets the files go
    /// with the save. After a no to a pack the button lets the question come again.</summary>
    KeptPack pack;
    public bool HasPack => pack != null;
    public bool PackGoes { get; private set; }
    bool PackHasFiles => (pack?.List ?? pack?.Loading) != null;
    public string PackText => pack == null ? "" : !PackHasFiles ? Text(PackGoes ? LaunchText.PackAsks : LaunchText.PackRefused)
        : PackGoes ? Text(LaunchText.PackGoes) : ByteText.Of(pack.Size) + " \u00b7 " + pack.Name;
    public string PackButton => Text(PackHasFiles ? LaunchText.Remove : LaunchText.PackAskAgain);
    public void ForgetPack()
    {
        if (!HasPack || PackGoes) return;
        PackGoes = true;
        Tell();
    }

    /// <summary>The lines of the dialog for a server: name, address, files, and what is known of it.</summary>
    public int Lines => 3 + (HasWeb ? 1 : 0) + (HasPack ? 1 : 0);

    /// <summary>What a folder that was just chosen brings with it, "" for nothing to say.</summary>
    public string Hint { get; private set; } = "";
    string Named(ServerKind kind) => kind switch { ServerKind.Korean => Text(LaunchText.Korean), ServerKind.Global => Text(LaunchText.Global), ServerKind.Chinese => Text(LaunchText.Chinese), _ => "" };

    public string QuestionTitle => Question switch { ServerAsk.Add => Text(LaunchText.AddTitle), ServerAsk.Edit => Text(LaunchText.EditTitle), _ => "" };
    public string QuestionText => Question switch
    {
        ServerAsk.Remove => string.Format(CultureInfo.InvariantCulture, Text(LaunchText.AskRemove), NameOf(Chosen)),
        ServerAsk.Down => string.Format(CultureInfo.InvariantCulture, Text(LaunchText.AskDown), NameOf(Chosen)),
        ServerAsk.Quit => Text(LaunchText.AskQuit),
        ServerAsk.Files => Filled(askedOf == ServerKind.Chinese ? LaunchText.AskChinese : At(Chosen).Kind == ServerKind.Global ? LaunchText.AskGlobal : LaunchText.AskKorean, NameOf(Chosen)),
        ServerAsk.Close => Filled(LaunchText.AskClose, NameOf(Chosen)),
        ServerAsk.Web => webWords, _ => "",
    };
    public string YesText => Question == ServerAsk.Web ? WebQuestionBox.Yes : Text(Question switch { ServerAsk.Add => LaunchText.Add, ServerAsk.Edit => LaunchText.Save, ServerAsk.Remove => LaunchText.Remove, ServerAsk.Down => LaunchText.Connect, ServerAsk.Files => LaunchText.Files,
        ServerAsk.Close => LaunchText.Close, _ => LaunchText.Quit });
    public string NoText => Question == ServerAsk.Web ? WebQuestionBox.No : Text(LaunchText.Cancel);
    /// <summary>A third answer, "" when there is none: to connect with the files as they are.</summary>
    public string AlsoText => Question == ServerAsk.Files ? Text(LaunchText.Connect) : "";

    void Open(ServerAsk what, string name = "", string address = "", string files = null, bool atFiles = false, bool web = false, KeptPack data = null)
    {
        if (Leaving) return;
        EndWeb(false);
        going++;
        filesTurn++;
        (Files, filesGame, checking, Hint, AtFiles, HasWeb, WebGoes) = (files, ServerKind.Unknown, false, "", atFiles, web, false);
        (pack, PackGoes) = (data, false);
        (Question, NameText, AddressText, Error) = (what, name, address, "");
        NameRoom = Math.Max(NameLength, name.Length);
        Say(null);
        Asked?.Invoke();
        Tell();
    }

    public void AskAdd() => Open(ServerAsk.Add);

    public void AskEdit()
    {
        if (Chosen < 0) { Say(LaunchText.Choose); Tell(); return; }
        // the dialog would show the address on a stream
        if (Streaming()) { Say(LaunchText.Streamer); Tell(); return; }
        EditChosen(false);
    }

    void EditChosen(bool files)
    {
        var e = At(Chosen);
        Open(ServerAsk.Edit, e.Name, e.Address, e.Files, files, e.WebLogin, e.Data);
        if (e.Files != null) ReadGame(e.Files);
    }

    /// <summary>The version of the files the server has now; that they cannot be used is told when it is connected to.</summary>
    async void ReadGame(string dir)
    {
        int turn = ++filesTurn;
        var read = await ReadFiles(dir);
        if (turn != filesTurn || life.IsCancellationRequested) return;
        filesGame = read.Kind;
        if (read.Problem != null && Error == "") Error = Text(read.Problem);
        Tell();
    }

    /// <summary>A press on the folder: another one is to be chosen.</summary>
    public void ChooseFiles()
    {
        if (!HasFields || checking) return;
        if (Streaming()) { Wrong(LaunchText.Streamer); return; }     // the choice shows the disk's folders
        PickFiles?.Invoke();
    }

    /// <summary>The button beside the folder.</summary>
    public void PressFiles()
    {
        if (!HasFields || checking) return;
        if (Files == null) { ChooseFiles(); return; }
        filesTurn++;
        (Files, Hint, Error) = (null, "", "");
        Tell();
    }

    /// <summary>The player chose this folder. It is checked first; one that cannot be used leaves the dialog as it was.</summary>
    public async void ChoseFiles(string dir)
    {
        if (!HasFields || string.IsNullOrEmpty(dir)) return;
        int turn = ++filesTurn;
        (checking, Error) = (true, "");
        Tell();
        var read = await ReadFiles(dir);
        if (turn != filesTurn || life.IsCancellationRequested) return;
        checking = false;
        if (read.Problem != null)
        {
            Wrong(read.Problem);
            if (Files != null && filesGame == ServerKind.Unknown) ReadGame(Files);      // this choice ended the reading of the one it has
            return;
        }
        // the folder of all servers is no own one
        bool common = CommonFiles() is { } c && GameFolder.Same(c, dir);
        (Files, filesGame, Hint) = common ? (null, ServerKind.Unknown, "") : (dir, read.Kind, Text(read.Kind == ServerKind.Chinese ? LaunchText.FilesChinese : LaunchText.FilesHint));
        Tell();
    }

    public void AskRemove()
    {
        if (Chosen < 0) { Say(LaunchText.Choose); Tell(); return; }
        Open(ServerAsk.Remove);
    }

    public void AskQuit() => Open(ServerAsk.Quit);

    /// <summary>The chosen server's page in the web browser: the whole address is shown first.</summary>
    public void AskDiscord() => AskWeb(static i => i.Discord);
    public void AskWebsite() => AskWeb(static i => i.Web);
    void AskWeb(Func<ServerInfo, string> which)
    {
        if (Chosen >= 0 && InfoOf(Chosen) is { } info && which(info) is { Length: > 0 } address) OpenWeb?.Invoke(address);
    }

    WebAsk webAsk;
    double webAsked;
    /// <summary>Seconds of a clock that never goes back.</summary>
    public Func<double> Clock = () => Environment.TickCount64 / 1000.0;
    string webWords = "";

    /// <summary>The client's one question before a web address, on the plain page: it stands there without any art of the client's, which
    /// the question's message box needs. False when it cannot be asked now.</summary>
    public bool AskWeb(WebAsk ask)
    {
        if (Leaving || life.IsCancellationRequested || Chosen < 0) return false;
        webWords = WebQuestionBox.Plain(ask);
        Open(ServerAsk.Web, NameOf(Chosen), ask.Address.Target);
        (webAsk, webAsked) = (ask, Clock());
        return true;
    }

    /// <summary>However the question goes, it is a no unless the yes was pressed.</summary>
    void EndWeb(bool yes)
    {
        var ask = webAsk;
        webAsk = null;
        ask?.Answer(yes, false);
    }

    /// <summary>Esc, a pad's B, the device's back button: a question gets its no, and the page asks whether to quit.</summary>
    public void Back() { if (Question != ServerAsk.None) No(); else AskQuit(); }

    public void No()
    {
        if (Question == ServerAsk.None) return;
        Open(ServerAsk.None);
    }

    /// <summary>The third answer.</summary>
    public void Also()
    {
        if (Question != ServerAsk.Files) return;
        list.AllowFiles(rows[Chosen]);
        No();
        Join();
    }

    /// <summary>The run forgets a web login with the last entry that keeps it at that address, and the data pack's files go with theirs.</summary>
    void Left(ServerEntry e)
    {
        if (list.WebLoginOf(e.Host, e.Port) == null) Forgotten?.Invoke(e.Host, e.Port);
        packGone = e.Data != null && list.DataOf(e.Host, e.Port) != e.Data;
    }
    bool packGone;

    public void Yes()
    {
        string problem = null;
        if (checking) return;      // the folder is not known to be one yet
        switch (Question)
        {
            case ServerAsk.Add:
                if (!list.Add(NameText, AddressText, out problem)) { Wrong(problem); return; }
                list.UseFiles(list.Count - 1, Files);
                Kept(list.Entries[^1].Id);
                break;
            case ServerAsk.Web:
                // the second click of a double click on the link is no answer
                if (Clock() - webAsked < WebQuestionBox.WaitSeconds) return;
                EndWeb(true);
                No();
                return;
            case ServerAsk.Edit:
                var was = At(Chosen);
                if (!list.Edit(rows[Chosen], NameText, AddressText, out problem)) { Wrong(problem); return; }
                if (WebGoes) list.ForgetWebLogin(was.Host, was.Port);
                if (PackGoes) list.KeepData(was.Host, was.Port, null);
                Left(was);
                list.UseFiles(rows[Chosen], Files);
                Kept(ChosenId);
                break;
            case ServerAsk.Remove:
                var gone = At(Chosen);
                list.RemoveAt(rows[Chosen]);
                Left(gone);
                Kept(null);
                break;
            case ServerAsk.Down:
                No();
                Join();
                return;
            case ServerAsk.Files:
                No();
                if (Streaming()) { Say(LaunchText.Streamer); break; }
                EditChosen(true);
                return;
            case ServerAsk.Close:
                var e = At(Chosen);
                No();
                if (!EndFor(e, e.Files)) { Say(LaunchText.NotStarted); break; }
                Mark(e);
                Leaving = true;
                break;
            case ServerAsk.Quit:
                No();
                Quitting?.Invoke();
                return;
        }
        Tell();
    }

    void Wrong(string problem) { Error = Text(problem); Tell(); }

    /// <summary>The list is saved and the question goes; the note says when it could not be saved. A server that is new, or has another
    /// address now, is asked.</summary>
    void Kept(int? chosen)
    {
        bool saved = Save(chosen, out string problem);
        if (saved && packGone) PackGone?.Invoke();
        packGone = false;
        Open(ServerAsk.None);
        if (saved) return;
        Say(problem);
        if (list.SaveError != null) NotSaved?.Invoke(list.SaveError);
    }

    /// <summary>Streamer mode went on or off.</summary>
    public void StreamingChanged()
    {
        if (Streaming() && Question is ServerAsk.Edit or ServerAsk.Web) No();
        Tell();
    }
}
