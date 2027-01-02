using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Update;

namespace Ms2Godot;

/// <summary>How far an update the player asked for is.</summary>
public enum UpdatePhase { None, Loading, Unpacking, Ready, Failed }

/// <summary>
/// The update of a packaged client on Windows and Linux (<see cref="UpdatePlace"/> has how it goes on the disk): the player presses a button,
/// the release's signed text is fetched and checked (<see cref="SignedUpdate"/>), then the archive it names is fetched, checked and unpacked
/// beside the running game, and the next client is the new version. Nothing here happens without that button. The new version puts itself in place at its first page, never while the game is played.
/// </summary>
public static class GameUpdate
{
    /// <summary>The disk room asked for: the archive, and what comes out of it (a Linux package grows to 3.5 times its size; a Windows one to 2.5 times,
    /// which are there twice for a while) with some to spare.</summary>
    const int Unpacked = 6;
    const long Spare = 100L << 20, LeastRoom = 600L << 20;
    static readonly TimeSpan BeforeEnds = TimeSpan.FromSeconds(10);

    static UpdatePlace place;
    static string program;
    static string[] arguments = [];
    static CancellationTokenSource stop;
    static Task work;
    static Task<UpdateSwap> swap;
    static CancellationTokenSource swapStop;
    static (string Program, List<string> Arguments)? next;
    static volatile bool inPlace, started;

    /// <summary>Whether this client came from the new version's folder and has put itself in place.</summary>
    internal static bool InPlace => inPlace;
    internal static bool RunsFromNew => place is { FromNew: true };

    public static UpdatePhase Phase { get; private set; }
    /// <summary>Bytes that came, and those there are (0 = not told).</summary>
    public static long Done { get; private set; }
    public static long All { get; private set; }
    /// <summary>The key of the text that says why not, after <see cref="UpdatePhase.Failed"/>.</summary>
    public static string Problem { get; private set; }
    /// <summary>What stands for {0} in that text.</summary>
    public static string ProblemWith { get; private set; } = "";
    /// <summary>What the release page gave is not what we signed: the page itself may be somebody else's work, so the player is not sent there.</summary>
    public static bool NotOurs { get; private set; }
    static bool wentBack;
    /// <summary>Whether a new version did not run at the start before and is gone; said once.</summary>
    public static bool TakeWentBack() { bool b = wentBack; wentBack = false; return b; }

    /// <summary>Whether this client is a package of our releases: only those look for a newer one by themselves
    /// (<see cref="Settings.UpdateCheck"/>).</summary>
    public static bool OfARelease => ofARelease ??= FromRelease();
    static bool? ofARelease;

    static bool FromRelease()
    {
        if (OS.HasFeature("editor") || UpdateCheckHost.ResolveRepository() is not { } ours) return false;
        // the app has no folder of its own beside it: its list lies in the package (tools/release/package.py)
        string from = OperatingSystem.IsAndroid() ? PackageList.Parse(Godot.FileAccess.GetFileAsString("res://" + PackageList.FileName))?.Repository
            : PackageList.Read(Path.GetDirectoryName(OS.GetExecutablePath()))?.Repository;
        return string.Equals(from, ours, StringComparison.OrdinalIgnoreCase);
    }

    static readonly System.Net.Http.HttpClient Http = new(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(15) })
    {
        Timeout = Timeout.InfiniteTimeSpan,      // the download watches for silence itself
    };

    /// <summary>First thing in the game's start. True: another version takes over, this client is to end now.</summary>
    internal static bool Begin()
    {
        if (OperatingSystem.IsAndroid() || !(OperatingSystem.IsWindows() || OperatingSystem.IsLinux()) || OS.HasFeature("editor")) return false;
        try
        {
            program = OS.GetExecutablePath();
            // so Linux names the program of a process once its file was replaced
            if (OperatingSystem.IsLinux() && program.EndsWith(Replaced, StringComparison.Ordinal) && !File.Exists(program)) program = program[..^Replaced.Length];
            bool again = System.Environment.GetEnvironmentVariable(StartedAgain) != null;
            System.Environment.SetEnvironmentVariable(StartedAgain, null);
            arguments = RunFiles.OwnArguments();
            place = new UpdatePlace(Path.GetDirectoryName(program), ProjectSettings.GlobalizePath("user://"));
            if (OperatingSystem.IsWindows()) place.EngineArguments = RunFiles.EngineArguments();      // Linux names them to every process
            int before = place.SentBy;
            var start = place.AtStart(System.Environment.ProcessId, DateTime.UtcNow, mayGo: !UpdateArguments.HasOnce(arguments), since: again ? null : Process.GetCurrentProcess().StartTime.ToUniversalTime());
            if (place.FromNew) { EngineCalls.Print("update: this version runs for the first time"); RunFiles.WaitFor(before); }
            wentBack = start == UpdateStart.WentBack;
            if (wentBack) EngineCalls.Warn("update: the new version did not start; this one stays");
            if (start == UpdateStart.Again)
            {
                EngineCalls.Print("update: the files were replaced while this client started; it starts again");
                Start(Path.Combine(place.Game, Path.GetFileName(program)), UpdateArguments.Kept(arguments), again: true);
                return true;
            }
            if (start != UpdateStart.GoToNew) return false;
            Start(Path.Combine(place.New, Path.GetFileName(program)), UpdateArguments.Kept(arguments));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception or ArgumentException)
        {
            EngineCalls.Warn("update: " + e.GetType().Name + " at the start");
            return false;
        }
    }

    const string Replaced = " (deleted)", StartedAgain = "MS2_UPDATE_AGAIN";

    static void Start(string file, List<string> with, bool again = false)
    {
        var s = new ProcessStartInfo(file) { UseShellExecute = false, CreateNoWindow = true };
        // a path among the arguments may start from the folder the player is in; only the update's own folder must not be held
        if (UpdatePlace.IsIn(place.Work, System.Environment.CurrentDirectory)) s.WorkingDirectory = place.Game;
        foreach (string a in with) s.ArgumentList.Add(a);
        if (again) s.Environment[StartedAgain] = "1";
        Ms2.Ui.RuntimeStderr.ForChild(() => Process.Start(s)?.Dispose());
    }

    /// <summary>A client that runs from the new version's folder and has put it in place: the next one starts from the game folder.</summary>
    internal static bool StartsNext(IEnumerable<string> with)
    {
        if (place is not { FromNew: true } || !inPlace) return false;
        next = (Path.Combine(place.Game, Path.GetFileName(program)), with.ToList());
        return true;
    }

    /// <summary>The game's end, with everything of the engine still there: what is under way stops after the file it is at, and the next client starts.</summary>
    internal static void End()
    {
        if (place == null) return;
        stop?.Cancel();
        swapStop?.Cancel();
        try { Task.WaitAll(new Task[] { work, swap }.Where(t => t != null).ToArray(), BeforeEnds); } catch (AggregateException) { }
        try
        {
            if (!started) place.NotYet();
            // noted only now: a client that dies between the button and here has not tried the new version
            if (next is { } n && (place.FromNew || place.Send(System.Environment.ProcessId))) Start(n.Program, n.Arguments);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception) { GD.PushWarning("update: the next start failed: " + e.GetType().Name); }
        place.Hold.Dispose();
    }

    // ---- the first page

    /// <summary>A page the player can use is up. The new version has shown that it runs, and puts itself in place behind the launcher
    /// and the login page (<paramref name="quiet"/>).</summary>
    public static async void PageShown(Node page, bool quiet)
    {
        if (place is not { FromNew: true } || inPlace) return;
        var tree = page.GetTree();
        for (int i = 0; i < 3; i++) await page.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        if (!GodotObject.IsInstanceValid(page) || !page.IsInsideTree()) return;
        if (swap is { IsCompleted: false }) await swap;
        swapStop = new CancellationTokenSource();
        var token = swapStop.Token;
        swap = Task.Run(() => Swap(quiet, token));
    }

    /// <summary>The page goes: nothing is changed on the disk while the game is played.</summary>
    public static void PageLeft() => swapStop?.Cancel();

    static UpdateSwap Swap(bool quiet, CancellationToken token)
    {
        try
        {
            if (!started) { place.Started(); started = true; }
            if (!quiet) return UpdateSwap.Nothing;
            var watch = Stopwatch.StartNew();
            var r = place.Swap(token);
            for (int i = 0; i < 20 && r == UpdateSwap.OtherCopy && !token.IsCancellationRequested; i++) { Thread.Sleep(500); r = place.Swap(token); }     // the client before is still ending
            if (r == UpdateSwap.Done) inPlace = true;
            string line = $"update: into place: {r} in {watch.ElapsedMilliseconds} ms";
            if (r == UpdateSwap.Barred) EngineCalls.Warn(line + ", a file is in the way: " + place.InTheWay); else EngineCalls.Print(line);
            return r;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { EngineCalls.Warn("update: into place: " + e.GetType().Name); return UpdateSwap.Later; }
    }

    // ---- the button

    static string Text(UpdateBar bar) => bar switch
    {
        UpdateBar.NotAPackage => "This build does not update itself. Get the new version from the release page.",
        UpdateBar.NoWriting => "The game folder cannot be written to. Get the new version from the release page.",
        UpdateBar.NoRoom => "There is not enough free space on the game's drive.",
        UpdateBar.OtherCopy => "The game is running a second time. Close the other one first.",
        UpdateBar.Link => "The game folder holds links. Get the new version from the release page.",
        UpdateBar.Refused => "This version did not start on this PC. Get it from the release page.",
        UpdateBar.NoUnpacker => "The program xz is needed to unpack the new version.",
        UpdateBar.Sandbox => "This build does not update itself. Get the new version from the release page.",
        _ => null,
    };

    /// <summary>Whether the button can do anything here: a package of a release that knows when its commit was made (without that it calls no other one
    /// newer, and would say of a right one that it is not ours). The banner asks at each change, also while the worker is at it.</summary>
    public static bool CanUpdate(string tag) => place is { FromNew: false } && UpdateCheckHost.BuildCommitUnix() > 0 && UpdateDownload.ArchiveName(tag, OperatingSystem.IsWindows()) != null
        && !InSandbox && place.Offers(tag, UpdateCheckHost.ResolveRepository()) == UpdateBar.None;

    static bool InSandbox => OperatingSystem.IsLinux() && File.Exists("/.flatpak-info");

    static UpdateBar Why(string tag, string repository, long room)
    {
        if (InSandbox) return UpdateBar.Sandbox;
        var bar = place.Bar(tag, repository, room);
        if (bar == UpdateBar.None && PackageList.Read(place.Game)?.TryGet(Path.GetFileName(program), out _) != true) return UpdateBar.NotAPackage;
        return bar == UpdateBar.None && OperatingSystem.IsLinux() && PackageArchive.FindXz() == null ? UpdateBar.NoUnpacker : bar;
    }

    /// <summary>The version that waits for the next start, null = none.</summary>
    public static string Waiting => place is { FromNew: false } ? place.Waiting : null;

    /// <summary>The keys a release may be signed with: those in the program. Only a test build takes another one.</summary>
    static IReadOnlyList<string> Keys
    {
        get
        {
#if MS2_TESTHOOKS
            if (TestHooks.Env(Hook.UPDATE_TEST_KEY) is { Length: > 0 } key) return [key];
#endif
            return UpdateKeys.Ours;
        }
    }

    /// <summary>The player asked for it: fetches, checks and unpacks on a worker.</summary>
    public static void Get(string tag)
    {
        if (place == null || work is { IsCompleted: false } || Phase == UpdatePhase.Ready) return;
        (Phase, Done, All, Problem, ProblemWith, NotOurs) = (UpdatePhase.Loading, 0, 0, null, "", false);
        string repository = UpdateCheckHost.ResolveRepository(), loopback = null;
        if (TestHooks.Env(Hook.UPDATE_FEED_URL) is { Length: > 0 } feed && Uri.TryCreate(feed, UriKind.Absolute, out var u) && u.IsLoopback) loopback = u.GetLeftPart(UriPartial.Authority);
        stop = new CancellationTokenSource();
        var token = stop.Token;
        work = Task.Run(() => GetAsync(tag, repository, loopback, token));
    }

    static async Task GetAsync(string tag, string repository, string loopback, CancellationToken token)
    {
        try
        {
            if (Why(tag, repository, LeastRoom) is var bar && bar != UpdateBar.None) { EngineCalls.Print("update: not here: " + bar); Fail(Text(bar)); return; }
            var room = place.MakeRoom(tag, DateTime.UtcNow, out bool waits);
            if (room != UpdateBar.None) { Fail(Text(room)); return; }
            if (waits) { Phase = UpdatePhase.Ready; return; }
            string name = UpdateDownload.ArchiveName(tag, OperatingSystem.IsWindows()), archive = Path.Combine(place.Work, name);
            Directory.CreateDirectory(place.Work);
            if (OperatingSystem.IsWindows()) File.SetAttributes(place.Work, File.GetAttributes(place.Work) | FileAttributes.Hidden);
            var from = new UpdateDownload(Http, repository, loopback);
            var release = await from.AskAsync(tag, Keys, UpdateCheckHost.BuildCommitUnix(), UpdateCheckHost.BuildNumber(), token);
            if (!release.TryGet(name, out _, out long size)) throw new UnsignedUpdateException("nothing for this system");
            if (!place.HasRoom(size * (1 + Unpacked) + Spare)) throw new NoRoomException();
            await from.FetchAsync(release, name, archive, (got, all) => (Done, All) = (got, all), token);
            Phase = UpdatePhase.Unpacking;
            var list = PackageArchive.Unpack(archive, place.New, stop: token);
            try { File.Delete(archive); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }     // something reads it; it goes with the folder
            if (list.Tag != tag || list.Time != release.Time || !string.Equals(list.Repository, repository, StringComparison.OrdinalIgnoreCase) || !list.TryGet(Path.GetFileName(program), out _) || !list.TryGet(UpdatePlace.Pack, out _) || !list.TryGet(UpdatePlace.SwitchPack, out _))
                throw new InvalidDataException("not the package that was asked for");
            BringDenoiser();
            place.Ready(list);
            Phase = UpdatePhase.Ready;
            EngineCalls.Print("update: " + tag + " is ready for the next start");
        }
        catch (OperationCanceledException) { Phase = UpdatePhase.None; Drop(); }
        catch (UpdateRefusedException e) when (e.InTheWay is { } mine) { ProblemWith = mine; Fail("Your {0} has the name of a file of the new version. Move it to another folder, then press Update again.", e); }
        catch (UpdateRefusedException e) { Fail("The version on the release page is not newer than this one.", e, true); }
        catch (NoRoomException) { Fail(Text(UpdateBar.NoRoom)); }
        catch (UnsignedUpdateException e) { Fail("The new version could not be confirmed as ours. Nothing was downloaded.", e, true); }
        catch (Exception e) when (e is HttpRequestException) { Fail("The download failed. Try again later.", e); }
        catch (Exception e) when (e is InvalidDataException or FileNotFoundException) { Fail("The download is damaged and was deleted.", e, true); }
        catch (Exception e) { Fail("The download failed. Try again later.", e); }      // whatever it is, the banner must not stay at "unpacking"
    }

    sealed class NoRoomException : Exception;

    static void Fail(string problem, Exception e = null, bool notOurs = false)
    {
        if (e != null) EngineCalls.Warn($"update: {e.GetType().Name}: {e.Message}");
        (Problem, NotOurs) = (problem, notOurs);
        Phase = UpdatePhase.Failed;
        Drop();
    }

    static void Drop()
    {
        try { place.Drop(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The engine looks for the denoiser a player built beside its own program (engine/patches): the first run from the new version's
    /// folder gets the same files. Without that the run is without it.</summary>
    static void BringDenoiser()
    {
        string from = Path.Combine(place.Game, "denoiser"), to = Path.Combine(place.New, "denoiser");
        if (!Directory.Exists(from)) return;
        var files = new UpdateFiles();
        try
        {
            foreach (string f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                string at = Path.Combine(to, Path.GetRelativePath(from, f));
                Directory.CreateDirectory(Path.GetDirectoryName(at));
                files.Second(f, at);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static void Cancel() => stop?.Cancel();

    /// <summary>Ends the game and starts the new version.</summary>
    public static bool Restart(SceneTree tree)
    {
        if (Waiting == null) return false;
        next = (Path.Combine(place.New, Path.GetFileName(program)), UpdateArguments.Kept(arguments));
        RunFiles.Quit(tree);
        return true;
    }
}
