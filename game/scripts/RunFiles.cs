using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Net;
using Ms2.Ui.Launch;

namespace Ms2Godot;

/// <summary>
/// The game files of one run. Everything reads the loaded client data from one folder for as long as the game runs, so a server with
/// other files than the loaded ones is played by starting the game again: this client leaves the folder and the server in a file
/// (<see cref="ServerStart"/>), ends, and the engine starts the next one as the last thing it does, when the sound, the display and the
/// quit's own files are done. The next client takes the file once. Its folder counts for that run only; nothing is written to the settings.
/// A server's data pack is laid over the files in the same way: for the whole run, before the first of them is read.
/// </summary>
public static class RunFiles
{
    const string Dir = "user://restart";
    static readonly object gate = new();
    static volatile bool taken;
    static ServerStart start;
    static string folder;
    static string problem;
    static bool asked;
    /// <summary>What keeps the laid pack's files from being cleaned away, and the folder it lies over.</summary>
    static IDisposable packHeld;
    static string packOver;

    /// <summary>The folder of a server's own game files this run was started with, null = the common one.</summary>
    public static string Folder { get { Take(); return folder; } }

    /// <summary>This run comes from the question about a server's data (<see cref="ServerStart.Asked"/>).</summary>
    internal static bool Asked { get { Take(); return asked; } }

    static void Take()
    {
        if (taken) return;
        lock (gate)
        {
            if (taken) return;
            var args = OS.GetCmdlineArgs().Concat(OS.GetCmdlineUserArgs()).ToArray();
            start = ServerStart.Take(ProjectSettings.GlobalizePath(Dir), args, DateTime.UtcNow);
            folder = string.IsNullOrEmpty(start?.Folder) ? null : start.Folder;
            asked = start?.Asked == true;
            string pack = start?.Pack;
            // a server of the command line that stands in the list with its own files is played with them, and with its data
            if (start == null)
            {
                var given = LauncherArgs.Parse(args);
                string account = TestHooks.Env(Hook.LIVE_ACCOUNT);
                ServerList read = null;
                ServerList List() => read ??= ServerList.Load(ProjectSettings.GlobalizePath("user://" + ServerList.DefaultFileName));
                folder = LaunchRoute.LiveFiles(given, account, List);
                pack = LaunchRoute.LivePack(given, account, List);
                if (folder != null) EngineCalls.Print("game files: the server of the command line has its own files");
            }
            if (start != null) EngineCalls.Print("game files: started again for a server, with " + (folder == null ? "the common files" : "its own files"));
            WaitFor(start?.From ?? 0);
            if (ServerDataStart.FolderOf(args) is { } data) LayData(data, ServerDataStart.BlocksAnywhere(args));
            else if (ServerPackStore.IsHash(pack)) LayKept(pack);
            taken = true;
        }
    }

    static string FolderNow() => DataFolderLookup.ForRun(folder, static () => Settings.CommonDataDir);
    static void PackLog(string line) => EngineCalls.Print("server data: " + line);

    /// <summary>A pack from a folder of this computer, for who makes one. Every read of the game files asks for their folder first, so the
    /// pack lies over them before anything of them is read.</summary>
    static void LayData(string data, bool blocksAnywhere) => Laid(ServerDataStart.Lay(data, packOver = FolderNow(), PackLog, static () => Settings.NifXml), new(Own: true, BlocksAnywhere: blocksAnywhere));

    /// <summary>The kept one of the server this run goes to. Without it the server asks again.</summary>
    static void LayKept(string hash) => Laid(ServerDataStart.LayKept(ServerDataFiles.Store, hash, packOver = FolderNow(), PackLog, static () => Settings.NifXml, out packHeld), new(hash));

    static void Laid(string problem, ServerDataRule rule)
    {
        if (problem == null) { ServerDataRule.Current = rule; return; }
        packOver = null;
        EngineCalls.Warn("server data: not used: " + problem);
    }

    /// <summary>The game files are in another folder than the pack was laid over, chosen since: the run is without it.</summary>
    internal static void Moved() { if (packOver != null && !GameFolder.Same(packOver, FolderNow())) TakeOff(); }

    static void TakeOff()
    {
        if (packOver == null || !PackSet.LayNone()) return;
        packHeld?.Dispose();
        (packHeld, packOver, ServerDataRule.Current) = (null, null, null);
        EngineCalls.Warn("server data: not used: the game files are others now");
    }

    static readonly TimeSpan MostWait = TimeSpan.FromSeconds(5);

    /// <summary>The client before this one ends by itself within a moment; what it still has open is free then.</summary>
    internal static void WaitFor(int before)
    {
        if (before <= 0 || before == System.Environment.ProcessId || OperatingSystem.IsAndroid()) return;
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById(before);
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            if (p.ProcessName != self.ProcessName) return;      // another program has its number by now
            if (!p.WaitForExit(MostWait)) EngineCalls.Warn("game files: the client before this one is still there");
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }      // it is gone
    }

    /// <summary>Before anything is made of the folder: one that cannot be used is left for the common one, and the server with it.</summary>
    internal static void Check()
    {
        if (Folder is not { } dir || GameFolder.Read(dir).Problem is not { } wrong) return;
        EngineCalls.Warn("game files: a server's own files cannot be used: " + LaunchText.Of(wrong));
        lock (gate) (folder, start, problem) = (null, null, wrong);
        TakeOff();
    }

    /// <summary>The server this run goes on to, once.</summary>
    internal static ServerEntry TakeServer()
    {
        Take();
        var server = start?.Server;
        start = null;
        return server;
    }

    /// <summary>Why the run is not with the files it was started for (the key of a text), once.</summary>
    internal static string TakeProblem() { var p = problem; problem = null; return p; }

    // ---- the next run

    /// <summary>A Flatpak's sandbox ends with its first process and takes every other one with it.</summary>
    static bool CanRestart => !(OperatingSystem.IsLinux() && System.IO.File.Exists("/.flatpak-info"));

    static ServerStart For(ServerEntry server, string dir, bool asked) => new()
    {
        Folder = dir, Name = server.Name, Address = server.Address, Pack = server.Data?.List, Asked = asked, From = System.Environment.ProcessId,
    };

    internal static RestartAnswer Restart(SceneTree tree, ServerEntry server, string dir, bool asked = false)
    {
        if (!CanRestart) return RestartAnswer.Cannot;
        string word;
        try { word = For(server, dir, asked).Leave(ProjectSettings.GlobalizePath(Dir)); }
        catch (Exception e) { GD.PushWarning("game files: no start with other files: " + e.GetType().Name); return RestartAnswer.Failed; }
        HeldThreads.End();
        // a new version that ran from the update's folder and is in its place by now goes on from there
        if (!GameUpdate.StartsNext(ServerStart.Arguments(OwnArguments(), word))) OS.SetRestartOnExit(true, ServerStart.Arguments(Arguments(), word));
        Quit(tree);
        return RestartAnswer.Goes;
    }

    /// <summary>Ends the game; the player's next start within some minutes goes on to the server.</summary>
    internal static bool End(SceneTree tree, ServerEntry server, string dir, bool asked = false)
    {
        try { For(server, dir, asked).LeaveForHand(ProjectSettings.GlobalizePath(Dir)); }
        catch (Exception e) { GD.PushWarning("game files: the next start is not prepared: " + e.GetType().Name); return false; }
        Quit(tree);
        return true;
    }

    /// <summary>The page says what happens; it is drawn before the game goes.</summary>
    internal static async void Quit(SceneTree tree)
    {
        for (int i = 0; i < 3; i++) await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        tree.Quit(0);
    }

    /// <summary>This client's arguments as they were given to it, without the program.</summary>
    internal static string[] OwnArguments() => OperatingSystem.IsWindows() ? System.Environment.GetCommandLineArgs().Skip(1).ToArray() : Arguments().ToArray();

    /// <summary>Those the engine took for itself.</summary>
    internal static System.Collections.Generic.List<string> EngineArguments() => Ms2.Formats.Update.UpdateArguments.OfTheEngine(OwnArguments(), OS.GetCmdlineArgs());

    /// <summary>This client's arguments without the program. The engine keeps those it understood itself (the display, the log's file) to
    /// itself, so they are asked from the system where it has them.</summary>
    static IEnumerable<string> Arguments()
    {
        if (OperatingSystem.IsLinux() && !OperatingSystem.IsAndroid())
            try
            {
                var all = System.IO.File.ReadAllText("/proc/self/cmdline").Split('\0');
                return all.Skip(1).Take(all.Length - 2).ToArray();       // each ends with a zero
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { }
        if (OperatingSystem.IsWindows()) return System.Environment.GetCommandLineArgs().Skip(1).Select(ServerStart.ForWindows).ToArray();
        return OS.GetCmdlineArgs().Append("--").Concat(OS.GetCmdlineUserArgs()).ToArray();
    }
}
