using System.Diagnostics;
using System.Text.Json;

namespace Ms2.Formats.Update;

/// <summary>Why a game folder takes no update (<see cref="UpdatePlace.Bar"/>).</summary>
public enum UpdateBar { None, NotAPackage, NoWriting, NoRoom, OtherCopy, Link, Refused, NoUnpacker, Sandbox }

/// <summary>Why a whole new version cannot take its place: the player has something of the name of one of its files, or it is no newer version.</summary>
public sealed class UpdateRefusedException(string inTheWay) : Exception(inTheWay == null ? "the package is not newer than this one" : "in the way: " + inTheWay)
{
    /// <summary>The player's file or folder, as a path in the game folder; null for a version that is not newer.</summary>
    public string InTheWay { get; } = inTheWay;
}

/// <summary>What a client does first when it starts (<see cref="UpdatePlace.AtStart"/>).</summary>
public enum UpdateStart { AsAlways, GoToNew, WentBack, Again }

/// <summary>What became of <see cref="UpdatePlace.Swap"/>.</summary>
public enum UpdateSwap { Nothing, Done, OtherCopy, Barred, Later }

/// <summary>
/// A game folder that is updated in place. Everything of an update lies in one folder of it, <see cref="Folder"/>:
/// <list type="bullet">
/// <item><c>new/</c>: the new version, whole and checked. It can run from there, and does the first time.</item>
/// <item><c>state</c>: how far the update is. <c>ready</c>: nobody has started the new version; <c>tried</c>: a client was sent to it;
/// <c>started</c>: it came as far as its first page. A client of the old version that finds <c>tried</c> and nobody running takes the new
/// version for broken: it deletes this folder and does not take that version again.</item>
/// <item><c>put/</c>: the new version a second time (the same files under a second name, copies on Windows and where the disk has no such thing), from which
/// file after file is renamed to its place; <c>old/</c>: what they replaced.</item>
/// </list>
/// Until the new version has started once nothing of the game folder is touched. Then the running new version puts itself in place. The
/// engine starts what MS2Godot.pck holds, so that file is the switch: first it becomes a tiny one that only starts <c>new/</c>, then
/// everything else is replaced, last it becomes the new version's. Whatever ends the game in between, the next start runs one version,
/// whole, and goes on here. The client's own files are those on the lists of the two packages (<see cref="PackageList"/>); all others stay as
/// they are.
/// </summary>
public sealed class UpdatePlace
{
    public const string Folder = ".ms2-update";
    public const string Pack = "MS2Godot.pck";
    /// <summary>The pack that starts <c>new/</c>, a file of every package (tools/release/update_pack.py).</summary>
    public const string SwitchPack = "MS2Godot.update.pck";
    /// <summary>A client that was sent to the new version this short a time ago may still be on its way.</summary>
    static readonly TimeSpan OnItsWay = TimeSpan.FromSeconds(30);
    const int MostQuits = 3;
    /// <summary>The files are replaced in well under a second; where they are copied first a slow disk needs longer.</summary>
    static readonly TimeSpan MostWait = TimeSpan.FromSeconds(60);
    static readonly int[] Waits = [50, 100, 200, 400, 800];

    readonly UpdateFiles files;
    readonly string refused;
    /// <summary>Hears of each change right before it (tests).</summary>
    public Action<string> Before { get; init; }

    /// <summary>The folder the player's files lie beside and the player starts the game in.</summary>
    public string Game { get; }
    /// <summary>Whether this client runs from <c>new/</c>.</summary>
    public bool FromNew { get; }
    public GameFolderHold Hold { get; }
    public string Work => Path.Combine(Game, Folder);
    /// <summary>What <see cref="SwitchPack"/> adds to its own arguments, one a line: the engine's, which it cannot see itself on Windows. Without them a PC
    /// that needs another graphics driver could not start the new version, and so never finish.</summary>
    public IReadOnlyList<string> EngineArguments { get; set; } = [];
    public string New => Path.Combine(Work, "new");
    string Put => Path.Combine(Work, "put");
    string Old => Path.Combine(Work, "old");
    string StateFile => Path.Combine(Work, "state");
    string OldList => Path.Combine(Work, "old-list");

    public UpdatePlace(string executableFolder, string userFolder, UpdateFiles files = null)
    {
        Game = GameFolderOf(executableFolder);
        FromNew = Game != executableFolder;
        this.files = files ?? new UpdateFiles();
        Hold = new GameFolderHold(userFolder, Game);
        refused = Path.Combine(userFolder, "update", "refused-" + GameFolderHold.Key(Game));
    }

    /// <summary>The game folder of a client whose program lies in <paramref name="executableFolder"/>: that folder, or the one a new version
    /// that is not in its place yet belongs to. The player's things (the Data folder, tools) are beside that one.</summary>
    public static string GameFolderOf(string executableFolder)
    {
        if (string.IsNullOrEmpty(executableFolder) || Path.GetFileName(executableFolder) != "new") return executableFolder;
        string work = Path.GetDirectoryName(executableFolder);
        return Path.GetFileName(work) == Folder ? Path.GetDirectoryName(work) : executableFolder;
    }

    /// <summary>Whether a folder is <paramref name="folder"/> or lies in it.</summary>
    public static bool IsIn(string folder, string path) => (Path.TrimEndingDirectorySeparator(path) + Path.DirectorySeparatorChar).StartsWith(
        Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    // ---- how far it is

    /// <param name="Quits">How often the new version ended by itself before its first page.</param>
    sealed record State(string Tag, string Step, int From, DateTime Utc, int Quits = 0);

    State Read()
    {
        try { return File.Exists(StateFile) ? JsonSerializer.Deserialize<State>(File.ReadAllText(StateFile)) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    void Mark(string tag, string step, int from, int quits = 0)
    {
        Do("mark " + step, () => Options.AtomicFile.Write(StateFile, JsonSerializer.Serialize(new State(tag, step, from, DateTime.UtcNow, quits))));
        files.Settle(Work);
    }

    /// <summary>The version that lies here whole and waits for a start, null = none. One that was started and did not come to its place counts
    /// too: only <see cref="AtStart"/> takes it for broken.</summary>
    public string Waiting => !FromNew && Read() is { } s && Whole(s) != null ? s.Tag : null;

    /// <summary>The new version <paramref name="s"/> speaks of. Null when it is not there, or when the player has unpacked that one or a newer one
    /// over the folder.</summary>
    PackageList Whole(State s) => s != null && PackageList.Read(New) is { } list && list.Tag == s.Tag && (IsSwitched || !list.IsNoNewerThan(PackageList.Read(Game))) ? list : null;

    /// <summary>Whether MS2Godot.pck is the small one that starts <c>new/</c>: the folder is half replaced, and without <c>new/</c> there is no game.</summary>
    bool IsSwitched
    {
        get
        {
            var (at, small) = (new FileInfo(Path.Combine(Game, Pack)), new FileInfo(Path.Combine(New, SwitchPack)));
            return at.Exists && small.Exists && at.Length == small.Length && File.ReadAllBytes(at.FullName).AsSpan().SequenceEqual(File.ReadAllBytes(small.FullName));
        }
    }

    /// <summary>The number of the client that sent this one here, 0 = none.</summary>
    public int SentBy => FromNew ? Read()?.From ?? 0 : 0;

    public bool IsRefused(string tag)
    {
        try { return File.Exists(refused) && File.ReadAllText(refused).Trim() == tag; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    // ---- a client starts

    /// <summary>
    /// First thing in a client. In the game folder: goes to a new version that waits or has not finished (<see cref="UpdateStart.GoToNew"/>: the
    /// caller starts it and ends), goes back from one that did not start, or clears away what a finished update left.
    /// <paramref name="mayGo"/> is false for a start that cannot be handed on (it holds a one-time ticket): it runs as it is.
    /// While another client replaces the files it waits. <see cref="UpdateStart.Again"/>: they were replaced since <paramref name="since"/>, when
    /// this process started, so it may hold some of the old version: the caller starts the game folder's program and ends. Null = it was started
    /// for that reason itself, and does not do it again.
    /// </summary>
    public UpdateStart AtStart(int process, DateTime utc, bool mayGo = true, DateTime? since = null)
    {
        bool alone = false, waited = false;
        for (var time = Stopwatch.StartNew(); Directory.Exists(Work) && !(alone = !FromNew && Hold.TakeAlone()) && !Hold.Share() && time.Elapsed < MostWait; waited = true) Thread.Sleep(100);
        // each file that goes from there to its place changes the folder's time
        bool replaced = !FromNew && since is { } s && Directory.Exists(Put) && (waited || Directory.GetLastWriteTimeUtc(Put) > s);
        if (!alone || replaced) { Hold.Share(); return replaced ? UpdateStart.Again : UpdateStart.AsAlways; }
        try
        {
            var state = Read();
            bool swapped = Directory.Exists(Put) && !File.Exists(Path.Combine(Put, Pack));      // this client is the new one, in its place
            if (!swapped && Whole(state) != null)
            {
                if (state.Step == "tried" && utc - state.Utc is var age)
                {
                    if (age < OnItsWay && age > -OnItsWay) return UpdateStart.AsAlways;
                    Refuse(state.Tag);
                    return UpdateStart.WentBack;
                }
                if (state is { Step: "ready", Quits: >= MostQuits }) { Refuse(state.Tag); return UpdateStart.WentBack; }
                if (!mayGo) return UpdateStart.AsAlways;
                Mark(state.Tag, state.Step == "ready" ? "tried" : state.Step, process, state.Quits);
                return UpdateStart.GoToNew;
            }
            Clear();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }      // the next start tries again
        finally { Hold.Share(); }
        return UpdateStart.AsAlways;
    }

    /// <summary>The new version has shown its first page.</summary>
    public void Started()
    {
        if (FromNew && Read() is { Step: "ready" or "tried" } s) Mark(s.Tag, "started", s.From);
    }

    /// <summary>The new version ended by itself before its first page. The player may have closed it, so it gets another start; one that does so
    /// each time would be sent to for ever, so not more than <see cref="MostQuits"/>.</summary>
    public void NotYet()
    {
        if (FromNew && Read() is { Step: "tried" } s) Mark(s.Tag, "ready", 0, s.Quits + 1);
    }

    void Refuse(string tag)
    {
        Do("refuse", () => Options.AtomicFile.Write(refused, tag));
        Clear();
    }

    /// <summary>Takes the update's folder away. The player's files among the replaced ones go to their place first.</summary>
    void Clear()
    {
        if (!Directory.Exists(Work)) return;
        if (IsSwitched) throw new IOException("the update is half in its place");
        if (File.Exists(StateFile)) Do("clear state", () => files.DeleteFile(StateFile));      // a cut after this comes back here
        if (Directory.Exists(Old)) GiveBack(OldPackage(), PackageList.Read(Game));
        foreach (string f in new[] { Put, Put + ".tmp", Old, New })
            if (Directory.Exists(f)) Do("clear " + Path.GetFileName(f), () => files.DeleteFolder(f));
        Do("clear all", () => files.DeleteFolder(Work));
    }

    /// <summary>Takes a download that did not become an update away.</summary>
    public void Drop()
    {
        if (!FromNew && Read() == null) Clear();
    }

    /// <summary>
    /// Before the download of <paramref name="tag"/>: takes away what lies here from before, a version that waits for a start among it.
    /// <paramref name="waits"/>: that very version lies here whole, or the one here is half in its place; there is nothing to fetch.
    /// <see cref="UpdateBar.OtherCopy"/>: another client runs from here, or is on its way to the version that lies here.
    /// </summary>
    public UpdateBar MakeRoom(string tag, DateTime utc, out bool waits)
    {
        waits = false;
        if (FromNew) return UpdateBar.NotAPackage;
        if (!Hold.TakeAlone()) return UpdateBar.OtherCopy;
        try
        {
            var state = Read();
            if (Whole(state) != null)
            {
                waits = state.Tag == tag || IsSwitched;
                if (waits) return UpdateBar.None;
                if (state.Step == "tried" && (utc - state.Utc).Duration() < OnItsWay) return UpdateBar.OtherCopy;
            }
            Clear();
            return UpdateBar.None;
        }
        finally { Hold.Share(); }
    }

    // ---- before a download, and after it

    /// <summary>Whether <paramref name="tag"/> can be offered here: a package of that repository that has not gone back from it. Only reads, so a page may ask
    /// while an update is under way.</summary>
    public UpdateBar Offers(string tag, string repository) =>
        FromNew || PackageList.Read(Game) is not { Repository: { } from } || !string.Equals(from, repository, StringComparison.OrdinalIgnoreCase) ? UpdateBar.NotAPackage
        : IsRefused(tag) ? UpdateBar.Refused : UpdateBar.None;

    /// <summary>Whether this folder can take <paramref name="tag"/> now. Changes nothing but for a file that is written and deleted. One caller at a
    /// time: it asks for the folder alone.</summary>
    public UpdateBar Bar(string tag, string repository, long room)
    {
        if (Offers(tag, repository) is var no && no != UpdateBar.None) return no;
        if (PackageList.Read(Game) is not { } list) return UpdateBar.NotAPackage;
        if (list.Top.Any(t => IsLink(Path.Combine(Game, t))) || IsLink(Work)) return UpdateBar.Link;
        try
        {
            new FileStream(Path.Combine(Game, ".ms2-update-" + Path.GetRandomFileName()), FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.DeleteOnClose).Dispose();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return UpdateBar.NoWriting; }
        if (!HasRoom(room)) return UpdateBar.NoRoom;
        if (!Hold.TakeAlone()) return UpdateBar.OtherCopy;
        Hold.Share();
        return UpdateBar.None;
    }

    public bool HasRoom(long bytes)
    {
        try { return new DriveInfo(Game).AvailableFreeSpace > bytes; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return true; }     // the writing will tell
    }

    static bool IsLink(string path) => new FileInfo(path) is { Exists: true, LinkTarget: not null } || new DirectoryInfo(path) is { Exists: true, LinkTarget: not null };

    /// <summary>The new version lies in <see cref="New"/>, checked: the next start goes to it.</summary>
    public void Ready(PackageList list)
    {
        if (PackageList.Read(New)?.Tag != list.Tag) throw new InvalidDataException("no new version");
        if (list.IsNoNewerThan(PackageList.Read(Game))) throw new UpdateRefusedException(null);
        if (Blocks(list, PackageList.Read(Game)) is { } mine) throw new UpdateRefusedException(mine);      // told now, not when the new version runs already
        files.Settle(Work);
        Mark(list.Tag, "ready", 0);
    }

    /// <summary>The client that ends starts the new version, right after this.</summary>
    public bool Send(int process)
    {
        if (FromNew || Read() is not { } s || Whole(s) == null) return false;
        Mark(s.Tag, s.Step == "ready" ? "tried" : s.Step, process, s.Quits);
        return true;
    }

    // ---- into place

    /// <summary>The file of the player's that is in a new file's way, after <see cref="UpdateSwap.Barred"/>.</summary>
    public string InTheWay { get; private set; }

    PackageList OldPackage()
    {
        try { return File.Exists(OldList) ? PackageList.Parse(File.ReadAllText(OldList)) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Puts the running new version in its place. Can be stopped or cut off after any change; the next call goes on.
    /// <see cref="UpdateSwap.Later"/>: something held a file, a later start tries again.
    /// </summary>
    public UpdateSwap Swap(CancellationToken stop = default)
    {
        if (!FromNew || PackageList.Read(New) is not { } list) return UpdateSwap.Nothing;
        if (Directory.Exists(Put) ? !File.Exists(Path.Combine(Put, Pack)) : Read() is not { Step: "started" }) return UpdateSwap.Nothing;
        if (!Hold.TakeAlone()) return UpdateSwap.OtherCopy;
        try
        {
            if (!Directory.Exists(Put) && !Prepare(list, stop)) return UpdateSwap.Barred;
            string pack = Path.Combine(Game, Pack), first = Path.Combine(Work, "switch.pck");
            if (File.Exists(first)) Do("switch", () => files.Move(first, pack));
            files.Settle(Work);
            var old = OldPackage();
            foreach (string name in list.Top.Concat(old?.Top ?? []).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                stop.ThrowIfCancellationRequested();
                if (!name.Equals(Pack, StringComparison.OrdinalIgnoreCase)) Place(name, list);
            }
            GiveBack(old, list, stop);
            stop.ThrowIfCancellationRequested();
            files.Settle(Work);
            Do("pack", () => files.Move(Path.Combine(Put, Pack), pack));
            files.Settle(Work);
            return UpdateSwap.Done;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { return UpdateSwap.Later; }
        finally { Hold.Share(); }
    }

    bool Prepare(PackageList list, CancellationToken stop)
    {
        var old = PackageList.Read(Game);
        InTheWay = Blocks(list, old);
        if (InTheWay != null) return false;
        string part = Put + ".tmp";
        if (Directory.Exists(part)) Do("clear part", () => files.DeleteFolder(part));
        if (old != null) Do("old list", () => File.Copy(Path.Combine(Game, PackageList.FileName), OldList, true));
        Directory.CreateDirectory(Old);
        foreach (string name in list.Files.Select(f => f.Path).Append(PackageList.FileName))
        {
            stop.ThrowIfCancellationRequested();
            string from = PackageNames.In(New, name), to = PackageNames.In(part, name);
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            Do("second name", () => files.Second(from, to));
            if (list.TryGet(name, out var f) && new FileInfo(to).Length != f.Size) throw new IOException("a copy is not whole");
        }
        if (EngineArguments.Count > 0 && !EngineArguments.Any(a => a.Contains('\n'))) Do("engine arguments", () => File.WriteAllText(Path.Combine(Work, "engine-args"), string.Join('\n', EngineArguments)));
        Do("switch file", () => UpdateFiles.Copy(Path.Combine(New, SwitchPack), Path.Combine(Work, "switch.pck")));
        files.Settle(Work);
        Do("put", () => files.MoveFolder(part, Put));
        return true;
    }

    /// <summary>What of the player's has the name of a file of the new version, or of a folder it brings; null = nothing.</summary>
    string Blocks(PackageList list, PackageList old)
    {
        if (old != null)
            foreach (string path in list.Files.Select(f => f.Path))
            {
                for (int i = path.IndexOf('/'); i > 0; i = path.IndexOf('/', i + 1))
                    if (!old.TryGet(path[..i], out _) && File.Exists(PackageNames.In(Game, path[..i]))) return path[..i];
                if (!old.TryGet(path, out _) && Exists(PackageNames.In(Game, path))) return path;
            }
        return list.Top.FirstOrDefault(t => IsLink(Path.Combine(Game, t)));
    }

    static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    /// <summary>One name of the game folder: what the new package has there, or nothing when only the old one had it.</summary>
    void Place(string name, PackageList list)
    {
        string put = Path.Combine(Put, name), at = Path.Combine(Game, name), old = Path.Combine(Old, name);
        bool comes = Exists(put);
        if (!comes && list.Top.Contains(name, StringComparer.OrdinalIgnoreCase)) return;        // it is in its place already
        if (comes && File.Exists(put) && !Directory.Exists(at)) { Do("file " + name, () => files.Move(put, at)); return; }
        if (Exists(at) && (comes || !Exists(old)))      // a dropped folder that is there again holds what GiveBack put back before a cut
        {
            for (int i = 1; Exists(old); i++) old = Path.Combine(Old, name) + ".again" + i;     // somebody made it anew after a cut
            if (Directory.Exists(at)) Do("away " + name, () => files.MoveFolder(at, old));
            else Do("away " + name, () => files.Move(at, old));
        }
        if (!comes) return;
        if (Directory.Exists(put)) Do("folder " + name, () => files.MoveFolder(put, at));
        else Do("file " + name, () => files.Move(put, at));
    }

    /// <summary>What lay in the replaced folders and is not ours goes to the same place of the new ones: files that are on no list, and one of
    /// ours that the player changed and the new version no longer brings.</summary>
    void GiveBack(PackageList old, PackageList list, CancellationToken stop = default)
    {
        if (!Directory.Exists(Old)) return;
        var plain = new EnumerationOptions { RecurseSubdirectories = false, AttributesToSkip = 0, ReturnSpecialDirectories = false };
        void Look(string rel)
        {
            foreach (var e in new DirectoryInfo(Path.Combine(Old, rel)).EnumerateFileSystemInfos("*", plain).ToList())
            {
                stop.ThrowIfCancellationRequested();
                string name = rel == "" ? e.Name : rel + "/" + e.Name;
                bool folder = e is DirectoryInfo && e.LinkTarget == null;
                if (folder)
                {
                    Look(name);
                    bool ours = old?.Files.Any(f => f.Path.StartsWith(name + "/", StringComparison.OrdinalIgnoreCase)) ?? list?.Files.Any(f => f.Path.StartsWith(name + "/", StringComparison.OrdinalIgnoreCase)) ?? false;
                    if (!ours) Directory.CreateDirectory(Path.Combine(Game, name));
                    continue;
                }
                bool brought = name == PackageList.FileName || list != null && list.TryGet(name, out _);
                if (old == null ? brought : name == PackageList.FileName || old.TryGet(name, out var was) && (brought || PackageList.Holds(Old, was, stop))) continue;
                string to = Path.Combine(Game, name);
                for (int i = 1; Exists(to); i++) to = Path.Combine(Game, name) + ".yours" + (i > 1 ? i.ToString() : "");
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                Do("give back", () => { if (e is DirectoryInfo) files.MoveFolder(e.FullName, to); else files.Move(e.FullName, to); });
            }
        }
        Look("");
    }

    /// <summary>One change. On Windows another program can hold a file for a moment (a virus scanner reads what is new).</summary>
    void Do(string step, Action change)
    {
        Before?.Invoke(step);
        for (int i = 0; ; i++)
            try { change(); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && OperatingSystem.IsWindows() && i < Waits.Length) { Thread.Sleep(Waits[i]); }
    }
}
