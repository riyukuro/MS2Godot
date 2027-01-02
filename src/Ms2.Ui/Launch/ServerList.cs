using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ms2.Ui.Launch;

/// <summary>
/// One server the launcher's list keeps: a name to show and the login server's address as host:port. The address is
/// validated when the entry is made, so every entry the store holds is connectable.
/// </summary>
public sealed record ServerEntry(string Name, string Host, int Port)
{
    /// <summary>Which game the server runs, as its last answer said; the list learns it from the server, the player never sets it.</summary>
    public ServerKind Kind { get; init; }
    /// <summary>When the player last connected to it (UTC), null = never.</summary>
    public DateTime? LastUsed { get; init; }
    /// <summary>The folder of game files it is played with, null = the one every server uses.</summary>
    public string Files { get; init; }
    /// <summary>The player connects although the game files are of the other version.</summary>
    public bool AnyFiles { get; init; }

    /// <summary>The player was told at a window of this server what the sign of a server means.</summary>
    public bool SignSeen { get; init; }
    /// <summary>The player wants none of this server's panels and marks.</summary>
    public bool AddsHidden { get; init; }
    /// <summary>It took passwords over https once (<see cref="WebLoginMemory"/>).</summary>
    public bool WebLogin { get; init; }
    /// <summary>The https host that took them, null while that is not known.</summary>
    public string WebHost { get; init; }
    /// <summary>What this client keeps of the server's data pack, null = nothing.</summary>
    public KeptPack Data { get; init; }
    /// <summary>What the server told of itself last, without its players; null = nothing.</summary>
    public ServerInfo Info { get; init; }
    /// <summary>What the file says of it that this version does not know: written back as it was. Null = nothing.</summary>
    internal Dictionary<string, JsonElement> Unknown { get; init; }
    /// <summary>What the file says of the game and the last connection when this version cannot read that; written back as well.</summary>
    internal string GameText { get; init; }
    internal string LastUsedText { get; init; }
    /// <summary>The entry's number in this run: it stays the same when the entry is changed or stands elsewhere in the list.</summary>
    internal int Id { get; init; }

    /// <summary>The address as the list shows it and the store saves it.</summary>
    public string Address => Host + ":" + Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// What a client keeps of one server's data pack (docs/server-data.md): what the player said about it and how it shows in the list. The
/// files themselves are in the store (<see cref="Ms2.Formats.Pack.ServerPackStore"/>), under their hashes.
/// </summary>
/// <param name="List">The hash of the pack's list: the player said yes to it and all of it was loaded. Null: none.</param>
/// <param name="Name">The name of the pack that is used, or else of the one in <paramref name="Loading"/>.</param>
/// <param name="Size">The size of all of its files.</param>
/// <param name="Refused">The optional pack the player said no to: asked again when the server has another one.</param>
/// <param name="Loading">A pack that is not used but whose files stay: its download was begun and not finished, or the server offers none for now.</param>
public sealed record KeptPack(string List = null, string Name = null, long Size = 0, string Refused = null, string Loading = null)
{
    public const int NameLength = 200;
    static readonly string[] Names = ["list", "name", "size", "refused", "loading"];

    /// <summary>From the file; null when it is not in a form this version knows, or says nothing.</summary>
    internal static KeptPack Of(JsonElement given)
    {
        if (given.ValueKind != JsonValueKind.Object) return null;
        string list = Hash("list"), refused = Hash("refused"), loading = Hash("loading");
        if ((list ?? refused ?? loading) == null) return null;
        string name = given.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : "";
        bool files = (list ?? loading) != null;
        return new KeptPack(list, !files ? null : name.Length > NameLength ? name[..NameLength] : name,
            files && given.TryGetProperty("size", out var s) && s.ValueKind == JsonValueKind.Number && s.TryGetInt64(out long size) && size > 0 ? size : 0, refused, loading);

        string Hash(string key) => given.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String && Ms2.Formats.Pack.ServerPackStore.IsHash(v.GetString()) ? v.GetString() : null;
    }

    internal JsonElement ToFile()
    {
        var file = new Dictionary<string, object>();
        bool files = (List ?? Loading) != null;
        object[] values = [List, files ? Name : null, files ? Size : null, Refused, Loading];
        for (int i = 0; i < Names.Length; i++) if (values[i] != null) file[Names[i]] = values[i];
        return JsonSerializer.SerializeToElement(file);
    }

    /// <summary>The packs this names, whose files stay.</summary>
    internal IEnumerable<string> Packs => new[] { List, Loading }.Where(h => h != null);
}

/// <summary>Which game a login server runs: the Korean one or the global one. <see cref="Chinese"/> is said of game files only: no server
/// is known to speak that version's protocol, so none is ever told apart as one.</summary>
public enum ServerKind { Unknown, Korean, Global, Chinese }

/// <summary>
/// A login server address, "host:port", for the launcher's text fields. The host is a host name or an IPv4 literal;
/// the port is a whole number from 1 to 65535. Kept here, free of Godot, so the tests can cover every rejected case.
/// </summary>
public static class ServerAddress
{
    public const int MinPort = 1, MaxPort = 65535;

    /// <summary>
    /// Parses <paramref name="text"/>. False with the key of a text (<see cref="LaunchText"/>) for the field on the caller's screen when the text is not a
    /// usable address; nothing is guessed.
    /// </summary>
    public static bool TryParse(string text, out string host, out int port, out string problem)
    {
        host = "";
        port = 0;
        problem = null;
        string t = (text ?? "").Trim();
        if (t.Length == 0)
        {
            problem = LaunchText.NoAddress;
            return false;
        }
        int colon = t.LastIndexOf(':');
        if (colon < 0 || t.IndexOf(':') != colon)
        {
            problem = LaunchText.OneColon;
            return false;
        }
        string h = t[..colon].Trim();
        string p = t[(colon + 1)..].Trim();
        if (h.Length == 0)
        {
            problem = LaunchText.NoHost;
            return false;
        }
        if (h.Any(char.IsWhiteSpace))
        {
            problem = LaunchText.HostSpaces;
            return false;
        }
        if (!int.TryParse(p, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int value)
            || value < MinPort || value > MaxPort)
        {
            problem = LaunchText.BadPort;
            return false;
        }
        host = h;
        port = value;
        return true;
    }

    /// <summary>A name for the list: one line, not empty, trimmed.</summary>
    public static bool TryName(string text, out string name, out string problem)
    {
        name = string.Concat((text ?? "").Select(c => Breaks(c) ? ' ' : c)).Trim();
        problem = name.Length == 0 ? LaunchText.NoName : null;
        return problem == null;
    }

    /// <summary>Line ends and other control characters, and the marks that turn the writing direction of what follows.</summary>
    static bool Breaks(char c) => char.IsControl(c) || c is '\u2028' or '\u2029' or (>= '\u202a' and <= '\u202e') or (>= '\u2066' and <= '\u2069');
}

/// <summary>
/// The launcher's saved server list: user://servers.json (the caller gives the path, so tests use their own). A missing
/// file is an empty list; a file that does not parse is an empty list too, never an exception. A row this version cannot use (an
/// address of another form, a newer client's) is not shown and stays in the file as it is. Another client may write the file while
/// this one runs: <see cref="Save"/> takes over what that one changed. The file holds no account and no password.
/// </summary>
public sealed class ServerList
{
    public const string DefaultFileName = "servers.json";

    /// <summary>What the file holds, in the order the list shows.</summary>
    public sealed class FileFormat
    {
        [JsonPropertyName("servers")] public List<JsonElement> Servers { get; set; }
        [JsonPropertyName(AloneName), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public JsonElement? Alone { get; set; }
        [JsonPropertyName(AloneDataName), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public JsonElement? AloneData { get; set; }
        [JsonExtensionData] public Dictionary<string, JsonElement> Unknown { get; set; }
    }

    /// <summary>The web login of a server that is not in the list.</summary>
    public sealed class FileAlone
    {
        [JsonPropertyName("address")] public string Address { get; set; }
        [JsonPropertyName(WebHostName), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string WebHost { get; set; }
    }

    /// <summary>The data pack of a server that is not in the list.</summary>
    public sealed class FileAloneData
    {
        [JsonPropertyName("address")] public string Address { get; set; }
        [JsonPropertyName(DataName)] public JsonElement Data { get; set; }
    }

    public sealed class FileEntry
    {
        [JsonPropertyName("name")] public string Name { get; set; }
        [JsonPropertyName("address")] public string Address { get; set; }
        [JsonPropertyName("game"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string Game { get; set; }
        [JsonPropertyName("last_used"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string LastUsed { get; set; }
        // an older client keeps these two as they are, and uses the folder of all servers; a newer one's other form of them stays too
        [JsonPropertyName(FilesName), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public JsonElement? Files { get; set; }
        [JsonPropertyName(AnyFilesName), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public JsonElement? AnyFiles { get; set; }
        [JsonPropertyName(SignName), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public JsonElement? SignSeen { get; set; }
        [JsonPropertyName(AddsHiddenName), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public JsonElement? AddsHidden { get; set; }
        [JsonPropertyName(WebLoginName), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public JsonElement? WebLogin { get; set; }
        [JsonPropertyName(WebHostName), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public JsonElement? WebHost { get; set; }
        [JsonPropertyName(DataName), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public JsonElement? Data { get; set; }
        [JsonPropertyName(InfoName), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public JsonElement? Info { get; set; }
        [JsonExtensionData] public Dictionary<string, JsonElement> Unknown { get; set; }
    }

    const string FilesName = "files", AnyFilesName = "any_files", SignName = "sign_seen", AddsHiddenName = "adds_hidden", WebLoginName = "web_login", WebHostName = "web_host", AloneName = "web_logins", DataName = "data", InfoName = "info", AloneDataName = "data_alone";

    static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    readonly List<ServerEntry> entries = new();
    public IReadOnlyList<ServerEntry> Entries => entries;
    public int Count => entries.Count;

    /// <summary>What <see cref="WebLoginOf"/> says of servers without an entry: the player came there by a launcher of the server's own.
    /// An entry that is made for one takes it over.</summary>
    Dictionary<(string Host, int Port), string> alone = new(), knownAlone = new();
    /// <summary>The same for what is kept of their data packs.</summary>
    Dictionary<(string Host, int Port), KeptPack> aloneData = new(), knownAloneData = new();
    static (string, int) Key(string host, int port) => ((host ?? "").ToLowerInvariant(), port);

    /// <summary>What the file holds beside the servers that this version does not know: a newer one's, written back.</summary>
    Dictionary<string, JsonElement> unknown;
    /// <summary>The rows this version cannot use, written back behind the others.</summary>
    List<JsonElement> unread = new();

    /// <summary>The file as this list last read or wrote it, null = there was none, and the entries it held.</summary>
    string knownText;
    List<ServerEntry> known = new();
    int ids;

    /// <summary>The file the list came from did not read at all: <see cref="Save"/> keeps a copy of it.</summary>
    string damagedPath;
    /// <summary>The file is there and could not be read: <see cref="Save"/> does not write over it.</summary>
    string unreadPath;

    /// <summary>What the system said about the last <see cref="Save"/> that failed.</summary>
    public string SaveError { get; private set; }

    /// <summary>Reads the list at <paramref name="path"/>; every failure gives an empty list.</summary>
    public static ServerList Load(string path)
    {
        var list = new ServerList();
        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return list;
            list.knownText = File.ReadAllText(path);
            if (!list.Read(list.knownText)) list.damagedPath = path;
            (list.known, list.knownAlone, list.knownAloneData) = (new(list.entries), new(list.alone), new(list.aloneData));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { list.unreadPath = path; }
        return list;
    }

    /// <summary>Takes the entries of a file's text. False, with nothing taken, when it is not a server list (truncated, edited by hand).</summary>
    bool Read(string text)
    {
        FileFormat file = null;
        try { file = JsonSerializer.Deserialize<FileFormat>(text); }
        catch (Exception e) when (e is JsonException or NotSupportedException) { }
        if (file?.Servers == null) return false;
        unknown = file.Unknown;
        if (file.Alone is { } rows)
        {
            try
            {
                foreach (var row in rows.Deserialize<List<FileAlone>>() ?? new())
                    if (row != null && ServerAddress.TryParse(row.Address, out var host, out int port, out _)) alone[Key(host, port)] = row.WebHost?.ToLowerInvariant() ?? "";
            }
            catch (Exception e) when (e is JsonException or NotSupportedException) { (unknown ??= new())[AloneName] = rows; }
        }
        if (file.AloneData is { } packs)
        {
            try
            {
                foreach (var row in packs.Deserialize<List<FileAloneData>>() ?? new())
                    if (row != null && ServerAddress.TryParse(row.Address, out var host, out int port, out _) && KeptPack.Of(row.Data) is { } pack) aloneData[Key(host, port)] = pack;
            }
            catch (Exception e) when (e is JsonException or NotSupportedException) { (unknown ??= new())[AloneDataName] = packs; }
        }
        foreach (var given in file.Servers)
        {
            FileEntry row = null;
            try { row = given.Deserialize<FileEntry>(); }
            catch (Exception e) when (e is JsonException or NotSupportedException) { }
            if (row == null || !ServerAddress.TryName(row.Name, out string name, out _) || !ServerAddress.TryParse(row.Address, out var host, out int port, out _))
            {
                unread.Add(given);
                continue;
            }
            string files = null;
            if (row.Files is { ValueKind: JsonValueKind.String } own) files = string.IsNullOrWhiteSpace(own.GetString()) ? null : own.GetString();
            else if (row.Files is { } form) (row.Unknown ??= new())[FilesName] = form;
            if (row.AnyFiles is { ValueKind: not (JsonValueKind.True or JsonValueKind.False) } any) (row.Unknown ??= new())[AnyFilesName] = any;
            if (row.SignSeen is { ValueKind: not (JsonValueKind.True or JsonValueKind.False) } sign) (row.Unknown ??= new())[SignName] = sign;
            if (row.AddsHidden is { ValueKind: not (JsonValueKind.True or JsonValueKind.False) } adds) (row.Unknown ??= new())[AddsHiddenName] = adds;
            if (row.WebLogin is { ValueKind: not (JsonValueKind.True or JsonValueKind.False) } web) (row.Unknown ??= new())[WebLoginName] = web;
            if (row.WebHost is { ValueKind: not JsonValueKind.String } at) (row.Unknown ??= new())[WebHostName] = at;
            var data = row.Data is { } kept ? KeptPack.Of(kept) : null;
            if (data == null && row.Data is { } other) (row.Unknown ??= new())[DataName] = other;
            var info = row.Info is { } told ? ServerInfo.Of(told) : null;
            if (info == null && row.Info is { } strange) (row.Unknown ??= new())[InfoName] = strange;
            bool had = row.WebLogin is { ValueKind: JsonValueKind.True };
            entries.Add(new ServerEntry(name, host, port)
            {
                Kind = KindOf(row.Game), GameText = row.Game, LastUsed = TimeOf(row.LastUsed), LastUsedText = row.LastUsed, Unknown = row.Unknown, Id = ids++,
                Files = files, AnyFiles = row.AnyFiles is { ValueKind: JsonValueKind.True }, SignSeen = row.SignSeen is { ValueKind: JsonValueKind.True }, AddsHidden = row.AddsHidden is { ValueKind: JsonValueKind.True },
                WebLogin = had, WebHost = had && row.WebHost is { ValueKind: JsonValueKind.String } h && h.GetString().Length > 0 ? h.GetString().ToLowerInvariant() : null, Data = data, Info = info,
            });
        }
        return true;
    }

    /// <summary>Writes the list, whole or not at all, with what another client wrote since it was read; a file that did not read is copied
    /// beside it first. False with the key of a text when the file cannot be written, or was there and could not be read (the caller shows it).</summary>
    public bool Save(string path, out string problem)
    {
        problem = null;
        try
        {
            if (path == unreadPath)
            {
                problem = LaunchText.NotRead;
                return false;
            }
            string now = File.Exists(path) ? File.ReadAllText(path) : null;
            if (now != null && now != knownText)
            {
                var other = new ServerList();
                if (other.Read(now)) { Join(other); damagedPath = null; } else damagedPath = path;
            }
            var others = alone.Select(a => new FileAlone { Address = new ServerEntry("", a.Key.Host, a.Key.Port).Address, WebHost = a.Value.Length > 0 ? a.Value : null }).ToList();
            var packs = aloneData.Select(a => new FileAloneData { Address = new ServerEntry("", a.Key.Host, a.Key.Port).Address, Data = a.Value.ToFile() }).ToList();
            var file = new FileFormat { Unknown = Without(Without(unknown, AloneName, others.Count > 0), AloneDataName, packs.Count > 0), AloneData = packs.Count > 0 ? JsonSerializer.SerializeToElement(packs) : null, Alone = others.Count > 0 ? JsonSerializer.SerializeToElement(others) : null, Servers = entries.Select(e => JsonSerializer.SerializeToElement(RowOf(e))).Concat(unread).ToList() };
            if (path == damagedPath && now != null) Ms2.Formats.Options.AtomicFile.KeepDamaged(path);
            string text = JsonSerializer.Serialize(file, WriteOptions);
            Ms2.Formats.Options.AtomicFile.Write(path, text);
            damagedPath = null;
            (knownText, known, knownAlone, knownAloneData) = (text, new(entries), new(alone), new(aloneData));
            return true;
        }
        catch (Exception e)
        {
            problem = LaunchText.NotSaved;
            SaveError = e.Message;
            return false;
        }
    }

    static FileEntry RowOf(ServerEntry e) => new()
    {
        Name = e.Name, Address = e.Address, Game = GameOf(e.Kind) ?? e.GameText, Unknown = Without(Without(Without(Without(Without(Without(Without(Without(e.Unknown, FilesName, e.Files != null), AnyFilesName, e.AnyFiles), SignName, e.SignSeen), AddsHiddenName, e.AddsHidden), WebLoginName, e.WebLogin), WebHostName, e.WebHost != null), DataName, e.Data != null), InfoName, e.Info != null),
        Files = e.Files == null ? null : JsonSerializer.SerializeToElement(e.Files), AnyFiles = e.AnyFiles ? JsonSerializer.SerializeToElement(true) : null,
        SignSeen = e.SignSeen ? JsonSerializer.SerializeToElement(true) : null, AddsHidden = e.AddsHidden ? JsonSerializer.SerializeToElement(true) : null,
        WebLogin = e.WebLogin ? JsonSerializer.SerializeToElement(true) : null, WebHost = e.WebHost == null ? null : JsonSerializer.SerializeToElement(e.WebHost), Data = e.Data?.ToFile(), Info = e.Info?.ToFile(),
        LastUsed = e.LastUsed?.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture) ?? e.LastUsedText,
    };

    /// <summary>The unknown values without one this version writes itself now.</summary>
    static Dictionary<string, JsonElement> Without(Dictionary<string, JsonElement> values, string name, bool written) =>
        written && values?.ContainsKey(name) == true ? values.Where(v => v.Key != name).ToDictionary(v => v.Key, v => v.Value) : values;

    /// <summary>
    /// The file holds another list than this one read or wrote: another client changed it. What was changed here stays, everything else is
    /// as the other one left it. A row it removed goes here too, unless this one changed or used that server since.
    /// </summary>
    void Join(ServerList other)
    {
        var theirs = new List<ServerEntry>(other.entries);
        var same = new Dictionary<int, ServerEntry>();
        // the file has no numbers for its rows: the same row is the one with the same name and address, else the same address, else the same name
        foreach (var alike in new Func<ServerEntry, ServerEntry, bool>[] { (a, b) => SameServer(a, b) && a.Name == b.Name, SameServer, (a, b) => a.Name == b.Name })
            foreach (var was in known)
            {
                if (same.ContainsKey(was.Id) || theirs.FindIndex(t => alike(was, t)) is not (>= 0 and var at)) continue;
                same[was.Id] = theirs[at];
                theirs.RemoveAt(at);
            }
        foreach (var was in known)
        {
            int at = entries.FindIndex(e => e.Id == was.Id);
            if (at < 0) continue;       // removed here
            var mine = entries[at];
            bool web = (mine.WebLogin != was.WebLogin || mine.WebHost != was.WebHost) && SameServer(mine, was);
            bool data = mine.Data != was.Data && SameServer(mine, was), info = mine.Info != was.Info && SameServer(mine, was), adds = mine.AddsHidden != was.AddsHidden && SameServer(mine, was);
            bool changed = mine.Name != was.Name || !SameServer(mine, was), files = mine.Files != was.Files || mine.AnyFiles != was.AnyFiles;
            if (!same.TryGetValue(was.Id, out var their))
            {
                if (!changed && !files && !web && !data && !adds && mine.LastUsed == was.LastUsed) entries.RemoveAt(at);
                continue;
            }
            var joined = changed ? mine with { Unknown = their.Unknown } : their with { Id = mine.Id };
            joined = files ? joined with { Files = mine.Files, AnyFiles = mine.AnyFiles } : joined with { Files = their.Files, AnyFiles = their.AnyFiles };
            // what was learned belongs to the address
            if (!changed && SameServer(mine, their) && mine.Kind != was.Kind) joined = joined with { Kind = mine.Kind };
            if (SameServer(mine, their)) joined = web ? joined with { WebLogin = mine.WebLogin, WebHost = mine.WebLogin ? mine.WebHost ?? their.WebHost : null } : joined with { WebLogin = their.WebLogin, WebHost = their.WebHost };
            if (SameServer(mine, their)) joined = joined with { Data = data ? mine.Data : their.Data, Info = info ? mine.Info : their.Info };
            if (SameServer(mine, their) && Later(mine.LastUsed, their.LastUsed) is { } used) joined = joined with { LastUsed = used };
            if (SameServer(mine, their)) joined = joined with { SignSeen = mine.SignSeen || their.SignSeen, AddsHidden = adds ? mine.AddsHidden : their.AddsHidden };
            entries[at] = joined;
        }
        foreach (var added in theirs) entries.Add(added with { Id = ids++ });
        (unknown, unread) = (other.unknown, other.unread);
        foreach (var was in knownAlone) if (!alone.ContainsKey(was.Key)) other.alone.Remove(was.Key);
        foreach (var mine in alone)
            if (!knownAlone.TryGetValue(mine.Key, out string was) || was != mine.Value) other.alone[mine.Key] = WebLoginMemory.Either(other.alone.GetValueOrDefault(mine.Key), mine.Value);
        alone = other.alone;
        foreach (var was in knownAloneData) if (!aloneData.ContainsKey(was.Key)) other.aloneData.Remove(was.Key);
        foreach (var mine in aloneData) if (knownAloneData.GetValueOrDefault(mine.Key) != mine.Value) other.aloneData[mine.Key] = mine.Value;
        aloneData = other.aloneData;
    }

    static bool SameServer(ServerEntry a, ServerEntry b) => a.Port == b.Port && string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase);
    static DateTime? Later(DateTime? a, DateTime? b) => a == null || b > a ? b : a;

    static string GameOf(ServerKind kind) => kind switch { ServerKind.Korean => "korean", ServerKind.Global => "global", _ => null };
    static ServerKind KindOf(string game) => game switch { "korean" => ServerKind.Korean, "global" => ServerKind.Global, _ => ServerKind.Unknown };
    static DateTime? TimeOf(string text) => DateTime.TryParse(text, System.Globalization.CultureInfo.InvariantCulture,
        System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var t) ? t : null;

    internal int IndexOf(int id) => entries.FindIndex(e => e.Id == id);

    /// <summary>The entry the player connected to last, -1 when there is none.</summary>
    public int LastUsed
    {
        get
        {
            int last = -1;
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].LastUsed is { } t && (last < 0 || t > entries[last].LastUsed)) last = i;
            return last;
        }
    }

    public void Use(int index, DateTime utc) => entries[index] = entries[index] with { LastUsed = utc };

    /// <summary>Whether the entry's kind is new.</summary>
    public bool Learn(int index, ServerKind kind)
    {
        if (kind == ServerKind.Unknown || entries[index].Kind == kind) return false;
        entries[index] = entries[index] with { Kind = kind, AnyFiles = false };
        return true;
    }

    /// <summary>Whether what the entry's server tells of itself is new.</summary>
    internal bool LearnInfo(int index, ServerInfo info)
    {
        if (entries[index].Info == info) return false;
        entries[index] = entries[index] with { Info = info };
        return true;
    }

    /// <summary>Every entry at this address keeps that the server took passwords over https, and at which host when <paramref name="web"/> says so and none
    /// was known, or the file does beside them when there is none; false when it was known.</summary>
    public bool LearnWebLogin(string host, int port, string web = "")
    {
        if (entries.Exists(e => At(e, host, port))) return SetWebLogin(host, port, true, string.IsNullOrEmpty(web) ? null : web);
        string was = WebLoginOf(host, port), all = WebLoginMemory.Either(was, web ?? "");
        alone[Key(host, port)] = all;
        return was != all;
    }
    /// <summary>The player says to forget it: every entry at this address does.</summary>
    public bool ForgetWebLogin(string host, int port) => alone.Remove(Key(host, port)) | SetWebLogin(host, port, false, null);
    /// <summary>As <see cref="WebLoginMemory.Of"/>: null, the https host, or "" while that is not known.</summary>
    public string WebLoginOf(string host, int port) =>
        entries.Where(e => e.WebLogin && At(e, host, port)).Select(e => e.WebHost ?? "").Aggregate(alone.GetValueOrDefault(Key(host, port)), WebLoginMemory.Either);

    bool SetWebLogin(string host, int port, bool had, string web)
    {
        bool news = false;
        for (int i = 0; i < entries.Count; i++)
        {
            string at = had ? entries[i].WebHost ?? web : null;
            if (!At(entries[i], host, port) || entries[i].WebLogin == had && entries[i].WebHost == at) continue;
            entries[i] = entries[i] with { WebLogin = had, WebHost = at };
            news = true;
        }
        return news;
    }

    /// <summary>What is kept of the data pack of the server at this address; null: nothing.</summary>
    public KeptPack DataOf(string host, int port) => entries.Find(e => e.Data != null && At(e, host, port))?.Data ?? aloneData.GetValueOrDefault(Key(host, port));

    /// <summary>Every entry at this address keeps this of its data pack, or the file does beside them when there is none; null: nothing any
    /// more. False when it was so.</summary>
    public bool KeepData(string host, int port, KeptPack data)
    {
        if (data is { List: null, Refused: null, Loading: null }) data = null;
        if (DataOf(host, port) == data) return false;
        bool listed = false;
        for (int i = 0; i < entries.Count; i++)
            if (At(entries[i], host, port)) (entries[i], listed) = (entries[i] with { Data = data }, true);
        if (listed || data == null) aloneData.Remove(Key(host, port)); else aloneData[Key(host, port)] = data;
        return true;
    }

    /// <summary>The packs any server of the file names, a newer client's rows too: the files of every other one may go.</summary>
    public IReadOnlySet<string> Packs()
    {
        var rows = unread.Where(r => r.ValueKind == JsonValueKind.Object).Select(r => r.TryGetProperty(DataName, out var d) ? KeptPack.Of(d) : null);
        return entries.Select(e => e.Data).Concat(aloneData.Values).Concat(rows).Where(d => d != null).SelectMany(d => d.Packs).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The pictures the servers of the list have.</summary>
    public IReadOnlySet<string> Pictures() => entries.Where(e => e.Info?.Picture.Length > 0).Select(e => e.Info.Picture).ToHashSet(StringComparer.Ordinal);

    static bool At(ServerEntry e, string host, int port) => e.Port == port && string.Equals(e.Host, host, StringComparison.OrdinalIgnoreCase);

    /// <summary>Gives the entry its own folder of game files, null = the one of all servers.</summary>
    public void UseFiles(int index, string folder)
    {
        if (entries[index].Files != folder) entries[index] = entries[index] with { Files = folder, AnyFiles = false };
    }

    /// <summary>The folder of the server at this address, null = the one of all servers; of several entries the one used last counts.</summary>
    public string FilesOf(string host, int port) =>
        entries.Where(e => e.Port == port && string.Equals(e.Host, host, StringComparison.OrdinalIgnoreCase)).MaxBy(e => e.LastUsed ?? DateTime.MinValue)?.Files;

    /// <summary>The player connects to it with files of the other version, and is not asked again.</summary>
    public void AllowFiles(int index) => entries[index] = entries[index] with { AnyFiles = true };

    /// <summary>Whether the player was told at a window of this server what its sign means.</summary>
    public bool SignSeenAt(string host, int port) => entries.Exists(e => At(e, host, port) && e.SignSeen);

    /// <summary>Notes that the player was told; false when there is nothing to write, as for a server that is not in the list.</summary>
    public bool SeeSign(string host, int port)
    {
        bool any = false;
        for (int i = 0; i < entries.Count; i++)
        {
            if (!At(entries[i], host, port) || entries[i].SignSeen) continue;
            entries[i] = entries[i] with { SignSeen = true };
            any = true;
        }
        return any;
    }

    /// <summary>Whether the player wants none of this server's panels and marks.</summary>
    public bool AddsHiddenAt(string host, int port) => entries.Exists(e => At(e, host, port) && e.AddsHidden);

    /// <summary>Notes what the player wants of it; false when there is nothing to write, as for a server that is not in the list.</summary>
    public bool HideAdds(string host, int port, bool hide)
    {
        bool any = false;
        for (int i = 0; i < entries.Count; i++)
        {
            if (!At(entries[i], host, port) || entries[i].AddsHidden == hide) continue;
            entries[i] = entries[i] with { AddsHidden = hide };
            any = true;
        }
        return any;
    }

    /// <summary>The file could not be read, or not as a list: its servers are not known here.</summary>
    public bool Lost => damagedPath != null || unreadPath != null;

    /// <summary>Appends a checked entry. False with the key of a text (<see cref="LaunchText"/>) when the name or the address is not usable.</summary>
    public bool Add(string name, string address, out string problem)
    {
        if (!TryEntry(name, address, out var entry, out problem)) return false;
        entries.Add(Known(entry) with { Id = ids++ });
        Listed(entry);
        return true;
    }

    /// <summary>Replaces the entry at <paramref name="index"/>, checked as <see cref="Add"/> checks.</summary>
    public bool Edit(int index, string name, string address, out string problem)
    {
        problem = null;
        if (index < 0 || index >= entries.Count) { problem = LaunchText.Gone; return false; }
        if (!TryEntry(name, address, out var entry, out problem)) return false;
        // another address is another server: what was learned of the old one goes
        var old = entries[index];
        entries[index] = SameServer(old, entry) ? old with { Name = entry.Name, Host = entry.Host } : Known(entry) with { Unknown = old.Unknown, Id = old.Id, Files = old.Files };
        Listed(entry);
        return true;
    }

    /// <summary>With what is known of the web login and the data pack at its address.</summary>
    ServerEntry Known(ServerEntry entry)
    {
        entry = entry with { Data = DataOf(entry.Host, entry.Port), Info = entries.Find(e => SameServer(e, entry))?.Info, SignSeen = SignSeenAt(entry.Host, entry.Port), AddsHidden = AddsHiddenAt(entry.Host, entry.Port) };
        return WebLoginOf(entry.Host, entry.Port) is { } web ? entry with { WebLogin = true, WebHost = web.Length > 0 ? web : null } : entry;
    }

    /// <summary>What the file held of this server beside the list goes: an entry has it now, or it was removed.</summary>
    void Listed(ServerEntry entry)
    {
        alone.Remove(Key(entry.Host, entry.Port));
        aloneData.Remove(Key(entry.Host, entry.Port));
    }

    /// <summary>Drops the entry at <paramref name="index"/>; false when it is not there any more.</summary>
    public bool RemoveAt(int index)
    {
        if (index < 0 || index >= entries.Count) return false;
        var gone = entries[index];
        entries.RemoveAt(index);
        if (!entries.Exists(e => SameServer(e, gone))) Listed(gone);
        return true;
    }

    static bool TryEntry(string name, string address, out ServerEntry entry, out string problem)
    {
        entry = null;
        if (!ServerAddress.TryName(name, out string clean, out problem)) return false;
        if (!ServerAddress.TryParse(address, out string host, out int port, out problem)) return false;
        entry = new ServerEntry(clean, host, port);
        return true;
    }
}
