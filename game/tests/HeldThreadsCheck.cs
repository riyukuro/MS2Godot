using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Ui.Launch;

namespace Ms2Godot.Tests;

/// <summary>
/// Display check (res://tests/held_threads.tscn) for a processor with two cache groups: while the main and the render thread are
/// kept on one (<see cref="CacheGroup"/>), a program the game opens and the restarted game have all processors. Two clients, the
/// second one started by the first through <see cref="RunFiles.Restart"/>. The program opened is a script of this check named
/// xdg-open, first in the search path, so no browser starts. Give it a user folder of its own; what each saw goes to
/// user://held-threads-check.txt, whose last line is "end: ok", "end: failed" or "end: no group" (one group, or both full).
/// </summary>
public partial class HeldThreadsCheck : Node
{
    static string UserPath(string name) => ProjectSettings.GlobalizePath("user://" + name);
    static string Report => UserPath("held-threads-check.txt");
    int fails;

    static void Tell(string line)
    {
        GD.Print("held threads: " + line);
        File.AppendAllText(Report, line + "\n");
    }

    void Check(bool ok, string what) { if (!ok) { fails++; Tell("FAIL " + what); } }

    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);

    /// <summary>What taskset says of a thread.</summary>
    static string Taskset(int id)
    {
        var said = new Godot.Collections.Array();
        OS.Execute("taskset", new[] { "-cp", id.ToString() }, said);
        return said[0].AsString().Trim().Split(": ")[^1];
    }

    public override void _Ready() => _ = RunAll();

    async Task RunAll()
    {
        string end = null;
        try { end = await Run(); }
        catch (Exception e) { Check(false, e.ToString()); }
        if (fails == 0 && end == null) return;      // the restart ends this client
        Tell("end: " + (fails > 0 ? "failed" : end));
        GetTree().Quit(fails > 0 ? 1 : 0);
    }

    async Task<string> Run()
    {
        int client = File.Exists(Report) ? File.ReadAllLines(Report).Count(l => l.StartsWith("client ", StringComparison.Ordinal)) + 1 : 1;
        if (client > 2) { Check(false, "a third client"); return null; }
        int main = HeldThreads.Here;
        string online = File.ReadAllText("/sys/devices/system/cpu/online").Trim();
        int[] all = CacheGroups.Cpus(online);
        Tell($"client {client} pid {System.Environment.ProcessId}: main thread on {Taskset(main)}, online {online}");
        Check(HeldThreads.Of(main).SequenceEqual(all), "this client starts with all processors");
        foreach (var task in Directory.GetDirectories("/proc/self/task"))
            if (HeldThreads.Of(int.Parse(Path.GetFileName(task))) is { } its) Check(its.SequenceEqual(all), "thread " + Path.GetFileName(task) + " starts with all processors");

        if (!await Held(main, all)) return "no group";
        Tell($"held: main thread on {Taskset(main)}");
        if (client == 2) return "ok";

        string bin = UserPath("bin"), saw = UserPath("opened.txt");
        Directory.CreateDirectory(bin);
        File.WriteAllText(bin + "/xdg-open", $"#!/bin/sh\ntaskset -cp $$ > '{saw}'\n");
        File.SetUnixFileMode(bin + "/xdg-open", UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        OS.SetEnvironment("PATH", bin + ":" + OS.GetEnvironment("PATH"));
        async Task<string> Opened(Action open)
        {
            File.Delete(saw);
            open();
            for (int i = 0; i < 50 && !(File.Exists(saw) && File.ReadAllText(saw).EndsWith('\n')); i++) await Seconds(0.1);
            return File.ReadAllText(saw).Trim().Split(": ")[^1];
        }
        string bare = await Opened(() => OS.Execute(bin + "/xdg-open", Array.Empty<string>()));
        Tell("a program opened past the helper: " + bare);
        Check(!CacheGroups.Cpus(bare).SequenceEqual(all), "the check sees the fault it is for");
        string free = await Opened(() => CrashReport.OpenFolder(UserPath("")));   // the crash box's Log Folder button
        Tell("a program the game opens: " + free);
        Check(CacheGroups.Cpus(free).SequenceEqual(all), "an opened program has all processors");
        Tell($"after it: main thread on {Taskset(main)}");
        Check(await Held(main, all), "the next look takes the group again");
        Tell($"the next look: main thread on {Taskset(main)}");
        if (fails > 0) return null;
        RunFiles.Restart(GetTree(), new ServerEntry("none", "127.0.0.2", 9), "/nowhere/Data");
        return null;
    }

    async Task<bool> Held(int main, int[] all)
    {
        CacheGroup.Start();
        for (int i = 0; i < 300; i++)
        {
            if (!HeldThreads.Of(main).SequenceEqual(all)) return true;
            await Seconds(0.1);
        }
        return false;
    }
}
