using System.Globalization;
using System.Text.Json;

namespace Ms2.Ui.Launch;

public enum PhoneStep
{
    /// <summary>The first look at what the app's folders hold.</summary>
    Looking,
    /// <summary>How the files get here, and what is here already.</summary>
    Guide,
    /// <summary>The chosen folder is looked at.</summary>
    Checking,
    /// <summary>What of it is to be copied.</summary>
    Choice,
    Copying,
    /// <summary>The copy ended before its end and can go on.</summary>
    Halted,
}

/// <summary>What a copy was doing, kept so that the next start goes on with it. Total: the bytes of all its files, those too whose originals a
/// move has deleted by then.</summary>
public sealed record PhoneCopy(string From, string To, bool Move, FilePart[] Parts, long Total = 0)
{
    public string Text() => JsonSerializer.Serialize(this);
    public static PhoneCopy Of(string text)
    {
        try { return string.IsNullOrEmpty(text) ? null : JsonSerializer.Deserialize<PhoneCopy>(text) is { From: not null, To: not null, Parts: not null } c ? c : null; }
        catch (JsonException) { return null; }
    }
}

/// <summary>
/// The page that brings the player's own game files onto a phone, without its looks: what the app's folders hold, what a chosen folder
/// holds, what is copied and how that goes. All of it runs on the thread that made it; the looks at the disk and the copy do not.
/// </summary>
public sealed class PhoneFiles
{
    /// <summary>One of the app's own folders: the phone's, or the one on an SD card.</summary>
    public readonly record struct Store(string Folder, bool Card);

    readonly IReadOnlyList<Store> stores;
    readonly CancellationTokenSource life = new();

    /// <param name="stores">The app's folders, the phone's own first.</param>
    /// <param name="second">The files are for one server, beside those of all the others.</param>
    public PhoneFiles(IReadOnlyList<Store> stores, bool second = false) => (this.stores, Second) = (stores, second);

    // ---- what it is told and what it tells

    public Func<string, string> Text = key => LaunchText.Of(key);
    /// <summary>The free bytes of the disk a folder is on.</summary>
    public Func<string, long> Free = dir => new DriveInfo(dir).AvailableFreeSpace;
    /// <summary>Opens the system's choice of a folder; <see cref="Chose"/> gets the answer.</summary>
    public Action Pick;
    /// <summary>The tree of a kept choice, null when the app may no longer read it.</summary>
    public Func<string, IFileTree> Open = _ => null;
    /// <summary>Whether a tree lies on the same disk as a folder of the app: deleting there makes room here.</summary>
    public Func<IFileTree, Store, bool> SameDisk = (_, _) => false;
    /// <summary>Keeps what the copy does for the next start; null forgets it.</summary>
    public Action<PhoneCopy> Keep = _ => { };
    /// <summary>Something that shows is different now.</summary>
    public Action Changed;
    /// <summary>The files are here and the player wants them: their folder and its <see cref="GameFiles.Stamp"/>.</summary>
    public Action<GameFiles> Done;
    public Action<string> Log = _ => { };

    void Tell() => Changed?.Invoke();
    string T(string key, params object[] with) => with.Length == 0 ? Text(key) : string.Format(CultureInfo.InvariantCulture, Text(key), with);

    // ---- what shows

    public bool Second { get; }
    public PhoneStep Step { get; private set; } = PhoneStep.Looking;
    /// <summary>The set in the app's folders the page speaks of, null when there is none.</summary>
    public GameFiles Here { get; private set; }
    /// <summary>For one server: every whole set in the app's folders.</summary>
    public IReadOnlyList<GameFiles> Sets { get; private set; } = Array.Empty<GameFiles>();
    /// <summary>What is wrong with the last choice, or why the copy ended.</summary>
    public string Note { get; private set; } = "";
    public bool Wrong { get; private set; }
    IFileTree tree;
    GameFiles source;
    readonly HashSet<FilePart> wanted = new();
    public bool Move { get; private set; }
    public bool Card { get; private set; }
    public bool HasCard => stores.Any(s => s.Card);

    public static string Size(long bytes) =>
        (bytes >= 99_500_000 ? (bytes / 1e9).ToString("0.0", CultureInfo.InvariantCulture) + " GB" : Math.Max(1, (bytes + 500_000) / 1_000_000) + " MB");

    /// <summary>Room to make: never less than it takes.</summary>
    static string SizeUp(long bytes) => Size(bytes >= 99_500_000 ? bytes + 49_999_999 : bytes + 499_999);

    public string Title => T(Second ? LaunchText.PhoneTitleSecond : LaunchText.PhoneTitle);
    public string Intro => T(LaunchText.PhoneIntro, Size(Least), Size(Least + GameFiles.About(FilePart.Films)));
    static long Least => GameFiles.About(FilePart.Game) + GameFiles.About(FilePart.Sound) + GameFiles.About(FilePart.EnglishVoices);

    /// <summary>The needed files' bytes that are here, about how many there must be, and the share.</summary>
    public (long Have, long Of) Got
    {
        get
        {
            if (Here == null) return (0, Least);
            long have = Here.Files.Where(f => GameFiles.Needed(f.Part) && f.Id != null).Sum(f => f.Size);
            return (have, Here.Complete ? have : Math.Max(have, GameFiles.About(FilePart.Game) + GameFiles.About(FilePart.Sound)));
        }
    }

    /// <summary>What the app's folder holds, in the player's words; "" when it is empty.</summary>
    public string State
    {
        get
        {
            if (Here is not { } h) return "";
            if (h.Closed) return T(LaunchText.PhoneClosed);
            if (h.Complete) return T(LaunchText.PhoneComplete);
            var (have, of) = Got;
            return T(LaunchText.PhonePart, Size(have), Size(of)) + "\n" + T(LaunchText.PhoneMissing, Names(h.Faults.Where(f => GameFiles.Needed(f.Part))));
        }
    }

    const int MostNames = 4;
    string Names(IEnumerable<GameFile> files)
    {
        // an archive's two files are one thing to the player
        var names = files.Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        string some = string.Join(", ", names.Take(MostNames));
        return names.Count <= MostNames ? some : T(LaunchText.PhoneMore, some, names.Count - MostNames);
    }

    /// <summary>What may be left out, a line each: its name, its size and whether it is here.</summary>
    public IEnumerable<(string Text, bool Here)> Optional
    {
        get
        {
            foreach (var part in new[] { FilePart.Films, FilePart.EnglishVoices, FilePart.KoreanVoices, FilePart.ChineseVoices })
            {
                bool has = Here?.Has(part) == true;
                if (part == FilePart.ChineseVoices && !has) continue;       // only the Chinese version has them
                yield return (Without(part, has ? Here.Bytes(part) : GameFiles.About(part)), has);
            }
        }
    }

    string Without(FilePart part, long size) => T(part switch
    {
        FilePart.Films => LaunchText.PhoneFilms, FilePart.EnglishVoices => LaunchText.PhoneVoicesEnglish,
        FilePart.KoreanVoices => LaunchText.PhoneVoicesKorean, _ => LaunchText.PhoneVoicesChinese,
    }, Size(size));

    /// <summary>The needed files are here: the page offers to go on.</summary>
    public bool CanGo => Here is { Complete: true };
    /// <summary>Something needed is missing, but the game starts with what is here.</summary>
    public bool CanGoWithout => Here is { Complete: false, Closed: false, Folder: not null } h && !Second && Rough(h.Folder);
    /// <summary>The check that every start made before this page was there. A set it lets pass is never held up here.</summary>
    static bool Rough(string dir) => GameFolder.Problem(dir) == null;

    // ---- the app's own folders

    int looking;
    string stamp;
    HashSet<string> begunSets = new();

    /// <summary>Looks at the app's folders. With <paramref name="go"/> a whole set goes on at once: nobody is asked at a start that has
    /// everything.</summary>
    public async Task Look(bool go = false)
    {
        int turn = ++looking;
        var sets = await Task.Run(() => stores.SelectMany(s => SetsIn(s.Folder)).ToList());
        if (turn != looking || life.IsCancellationRequested) return;
        Sets = sets.Where(s => s.Complete).ToList();
        begunSets = sets.Where(s => !s.Complete).Select(s => s.Folder).ToHashSet(StringComparer.Ordinal);
        var best = Second ? null : sets.OrderBy(s => s.Complete ? 0 : 1).ThenByDescending(s => s.Files.Where(f => f.Id != null).Sum(f => f.Size)).FirstOrDefault();
        string now = best == null ? "" : best.Folder + "|" + best.Closed + "|" + best.Stamp;
        if (Second) now = string.Join("|", Sets.Select(s => s.Folder));
        bool same = now == stamp && Step != PhoneStep.Looking;
        (Here, stamp) = (best, now);
        if (go && CanGo) { Done?.Invoke(Here); return; }
        if (Step == PhoneStep.Looking) Step = PhoneStep.Guide;
        if (!same) Tell();
    }

    static List<GameFiles> SetsIn(string folder)
    {
        try { return GameFiles.FindAll(new DiskTree(folder)); }
        catch (IOException) { return new(); }
    }

    public void Go() { if (Here is { Folder: not null } h && (CanGo || CanGoWithout)) Done?.Invoke(h); }
    /// <summary>For one server: takes a set that is here already.</summary>
    public void Take(GameFiles set) => Done?.Invoke(set);

    // ---- another folder

    public void Choose()
    {
        if (Step is PhoneStep.Guide or PhoneStep.Choice or PhoneStep.Halted) Pick?.Invoke();
    }

    /// <summary>The player chose this folder; <paramref name="kept"/>: a copy from it was begun before.</summary>
    public async Task Chose(IFileTree chosen, PhoneCopy kept = null)
    {
        if (chosen == null || Step == PhoneStep.Copying) return;
        int turn = ++looking;
        (Step, tree, source) = (PhoneStep.Checking, chosen, null);
        Say("");
        Tell();
        GameFiles found = null;
        try { found = await Task.Run(() => GameFiles.Find(chosen)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log("the chosen folder does not read: " + e.Message); }
        if (turn != looking || life.IsCancellationRequested) return;
        Move = kept?.Move ?? false;
        Card = kept != null ? stores.Any(s => s.Card && kept.To.StartsWith(s.Folder, StringComparison.Ordinal)) : false;
        target = kept?.To;
        source = found;
        string wrong = found == null || found.Closed ? T(LaunchText.PhoneNotRead) : found.Inside ? T(LaunchText.PhoneInside) : found.Folder == null ? T(LaunchText.PhoneNothing) : null;
        if (wrong == null)
        {
            var missing = await Task.Run(() => MissingFrom(found, Target));
            if (turn != looking || life.IsCancellationRequested) return;
            if (missing.Count > 0 && kept == null && HasCard)
            {
                // a move to the card that was left has the rest there
                Card = true;
                string there = Target;
                Card = (await Task.Run(() => MissingFrom(found, there))).Count == 0;
                if (turn != looking || life.IsCancellationRequested) return;
                if (Card) missing.Clear();
            }
            if (missing.Count > 0) wrong = T(LaunchText.PhoneIncomplete, Names(missing));
        }
        if (kept != null && (found == null || found.Folder == null))
        {
            // the card or the stick is out: the copy waits for it
            (Step, begun) = (PhoneStep.Halted, kept);
            Say(T(LaunchText.PhoneGone), true);
            Tell();
            return;
        }
        if (wrong != null)
        {
            (Step, tree, source, begun) = (PhoneStep.Guide, null, null, null);
            if (kept != null) Keep(null);
            Say(wrong, true);
            Tell();
            return;
        }
        wanted.Clear();
        if (kept != null) wanted.UnionWith(kept.Parts.Where(CanCopy));
        else
        {
            foreach (var p in new[] { VoicesHere(), CanCopy(FilePart.EnglishVoices) ? FilePart.EnglishVoices : FilePart.KoreanVoices })
                if (CanCopy(p)) { wanted.Add(p); break; }
            if (CanCopy(FilePart.Films)) { wanted.Add(FilePart.Films); if (Short > 0) wanted.Remove(FilePart.Films); }
        }
        Step = PhoneStep.Choice;
        Tell();
    }

    /// <summary>The voices to begin with, by the language of the phone.</summary>
    public Func<FilePart> VoicesHere = () => FilePart.EnglishVoices;

    /// <summary>What is whole neither there nor here: a move that was broken off has a part of the files here.</summary>
    static List<GameFile> MissingFrom(GameFiles source, string target)
    {
        var needed = source.Files.Where(f => GameFiles.Needed(f.Part) && f.Fault != FileFault.None).ToList();
        if (needed.Count == 0 || !Directory.Exists(target)) return needed;
        var here = GameFiles.In(new DiskTree(target)).Files.Where(f => f.Fault == FileFault.None).Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return needed.Where(f => !here.Contains(f.Path)).ToList();
    }

    string target;
    Store StoreNow => stores.FirstOrDefault(s => s.Card == Card) is { Folder: not null } s ? s : stores[0];

    /// <summary>The folder the files go into: Data, and for one server's own the first name after it that is free or holds what a broken-off
    /// copy left.</summary>
    public string Target
    {
        get
        {
            if (target != null) return target;
            string folder = StoreNow.Folder;
            if (!Second) return Path.Combine(folder, "Data");
            for (int n = 2; ; n++)
                if (Path.Combine(folder, "Data" + n) is var at && (!Directory.Exists(at) || begunSets.Contains(at))) return at;
        }
    }

    public bool CanCopy(FilePart part) => source?.Has(part) == true;
    public bool Wants(FilePart part) => GameFiles.Needed(part) || wanted.Contains(part);
    public string Label(FilePart part) => Without(part, source?.Bytes(part) ?? 0);
    public string NeededLabel => T(LaunchText.PhoneNeeded, Size(source == null ? 0 : source.Files.Where(f => GameFiles.Needed(f.Part)).Sum(f => f.Size)));
    /// <summary>Deleting the originals makes room only when they are on the same disk.</summary>
    public bool CanMove => tree != null && SameDisk(tree, StoreNow);
    public string MoveLabel => T(LaunchText.PhoneMove, Size(RoomFor(true)));
    public string CardLabel => T(LaunchText.PhoneCard, Size(FreeOf(stores.First(s => s.Card).Folder)));

    public void Want(FilePart part, bool on) { if (Step != PhoneStep.Choice) return; if (on) wanted.Add(part); else wanted.Remove(part); Tell(); }
    public void SetMove(bool on) { if (Step != PhoneStep.Choice || !CanMove) return; Move = on; Tell(); }
    public void SetCard(bool on) { if (Step != PhoneStep.Choice || !HasCard) return; (Card, target) = (on, null); Move &= CanMove; Tell(); }

    GameFile[] Chosen => source == null ? Array.Empty<GameFile>() : source.Files.Where(f => f.Fault == FileFault.None && Wants(f.Part)).ToArray();
    long RoomFor(bool move) => GameFileCopy.Room(Chosen, Target, move, tree != null && SameDisk(tree, StoreNow));
    long FreeOf(string dir)
    {
        try { return Free(dir); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { Log("free space: " + e.Message); return 0; }
    }
    /// <summary>The bytes that are missing for the copy as it is chosen, 0 when it has room.</summary>
    public long Short => Math.Max(0, RoomFor(Move) - FreeOf(StoreNow.Folder));
    public string Room => Short > 0 ? T(LaunchText.PhoneNoRoom, Size(RoomFor(Move)), Size(FreeOf(StoreNow.Folder)), SizeUp(Short)) : T(LaunchText.PhoneRoom, Size(RoomFor(Move)), Size(FreeOf(StoreNow.Folder)));

    // ---- the copy

    CancellationTokenSource stop;
    /// <summary>What the halted copy goes on with.</summary>
    PhoneCopy begun;
    GameFileCopy copy;
    TimeLeft pace;
    /// <summary>The bytes an earlier run moved: their originals are gone, so this run does not know them.</summary>
    long moved;

    public Task Copy() => Copy(null);

    async Task Copy(PhoneCopy resumed)
    {
        // after a halt what is left is asked anew: a move has deleted some of the originals
        if (Step == PhoneStep.Halted) { await Resume(begun); return; }
        if (Step != PhoneStep.Choice || source == null || tree == null || Short > 0) return;
        target = Target;
        var files = Chosen;
        var store = StoreNow;
        copy = new GameFileCopy(tree, files, target, Move, () => FreeOf(store.Folder));
        moved = Move && resumed != null ? Math.Max(0, resumed.Total - copy.Total) : 0;
        Keep(begun = new PhoneCopy(tree.Root, target, Move, wanted.ToArray(), copy.Total + moved));
        (pace, stop) = (new TimeLeft(), CancellationTokenSource.CreateLinkedTokenSource(life.Token));
        Step = PhoneStep.Copying;
        Say("");
        Tell();
        var (run, token) = (copy, stop.Token);
        CopyEnd end;
        try { end = await Task.Factory.StartNew(() => run.Run(token), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default); }
        catch (Exception e) { Log("the copy failed: " + e); end = CopyEnd.Failed; }
        if (life.IsCancellationRequested) return;
        Log($"copy {end}: {run.Copied} of {run.Total} bytes, {run.Kept} from before{(run.Why == null ? "" : ", " + run.Why.Message)}{(run.NotDeleted > 0 ? $", {run.NotDeleted} originals not deleted" : "")}");
        if (end == CopyEnd.Done)
        {
            Keep(null);
            (source, tree) = (null, null);
            Step = PhoneStep.Guide;
            Say(run.NotDeleted > 0 ? T(LaunchText.PhoneNotDeleted) : "");
            await Look();
            if (Second && Sets.FirstOrDefault(s => s.Folder == run.Target) is { } made) Done?.Invoke(made);
            else if (CanGo && Note == "") Done?.Invoke(Here);
            else Tell();
            return;
        }
        Step = PhoneStep.Halted;
        Say(end switch
        {
            CopyEnd.Stopped => T(LaunchText.PhoneStopped),
            CopyEnd.NoSpace => T(LaunchText.PhoneFull, SizeUp(Math.Max(1, await Task.Run(() => RoomFor(Move)) - FreeOf(store.Folder)))),
            CopyEnd.SourceGone => T(LaunchText.PhoneGone),
            _ => T(LaunchText.PhoneFailed, run.Current),
        }, end != CopyEnd.Stopped);
        Tell();
    }

    /// <summary>Goes on with a copy that a break ended, also one of an earlier start.</summary>
    public async Task Resume(PhoneCopy kept)
    {
        if (kept == null) return;
        if (Open(kept.From) is not { } from) { Keep(null); Say(T(LaunchText.PhoneNotRead), true); Tell(); return; }
        await Chose(from, kept);
        if (Step != PhoneStep.Choice) return;
        if (Short > 0) { (Step, begun) = (PhoneStep.Halted, kept); Say(T(LaunchText.PhoneFull, SizeUp(Short)), true); Tell(); return; }
        await Copy(kept);
    }

    public void Stop() => stop?.Cancel();

    /// <summary>Back to the first page. What was copied stays, and the same choice goes on with it.</summary>
    public void Back()
    {
        if (Step is not (PhoneStep.Choice or PhoneStep.Halted)) return;
        Keep(null);
        (Step, tree, source, target, begun) = (PhoneStep.Guide, null, null, null, null);
        Say("");
        Tell();
        _ = Look();
    }

    public double Share => copy is { Work: > 0 } c ? Math.Clamp((c.WorkDone + 2 * moved) / (double)(c.Work + 2 * moved), 0, 1) : 0;
    public string Progress => copy == null ? "" : T(LaunchText.PhoneProgress, Size(copy.Copied + moved), Size(copy.Total + moved));
    public string FileNow => copy?.Current is not { } name ? "" : T(copy.Checking ? LaunchText.PhoneComparing : LaunchText.PhoneFileNow, name);

    /// <summary>The time left in words. Asked about once a second with the clock's seconds.</summary>
    public string Left(double now)
    {
        if (copy == null || pace.Next(now, copy.WorkDone, copy.Work) is not { } s) return "";
        int minutes = (int)Math.Ceiling(s / 60);
        return minutes <= 1 ? T(LaunchText.PhoneLeftLittle) : T(LaunchText.PhoneLeft, minutes);
    }

    void Say(string note, bool wrong = false) => (Note, Wrong) = (note, wrong);

    /// <summary>The page is gone: a copy ends at its next piece.</summary>
    public void Close() => life.Cancel();
}
