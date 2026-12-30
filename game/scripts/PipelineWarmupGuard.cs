using System;
using System.Globalization;
using System.IO;

namespace Ms2Godot;

/// <summary>
/// Setup's pipeline warm-up (<see cref="PipelineWarmup"/>) opens a whole field and compiles its pipelines before the login: a
/// device on which that ends the game would end it at every start, since the stamp is written at the warm-up's end. So the
/// warm-up leaves a mark in <c>user://</c> while it runs (<see cref="Begin"/> to <see cref="End"/>). A start that finds the
/// mark of a run that died (<see cref="Settle"/>; the crash report knows how the run ended) writes down that the warm-up is
/// skipped here, for the same machine and build (<see cref="PipelineWarmupStamp.Prefix"/>), whatever the settings: the game goes
/// on to the login, and the pipelines compile as they are met. A new driver or a game update with a new engine or new shaders
/// tries it again, once. A run that the player closed counts only where the system does not tell it from a crash (the window
/// killed from outside); that costs one skipped warm-up. Godot-free: tests drive it with a folder of their own.
/// </summary>
public static class PipelineWarmupGuard
{
    public const string RunningName = "pipeline-warmup-running.txt", SkipName = "pipeline-warmup-skip.txt";

    static string Running(string dir) => Path.Combine(dir, RunningName);
    static string Skip(string dir) => Path.Combine(dir, SkipName);

    /// <summary>The warm-up for <paramref name="key"/> starts, in the process <paramref name="pid"/> that started at <paramref name="startTicks"/> (UTC).</summary>
    public static void Begin(string dir, int pid, long startTicks, string key) =>
        Write(Running(dir), pid.ToString(CultureInfo.InvariantCulture) + " " + startTicks.ToString(CultureInfo.InvariantCulture) + "\n" + key.Trim() + "\n");

    /// <summary>The warm-up ended, or the game was left properly while it ran.</summary>
    public static void End(string dir) => Delete(Running(dir));

    /// <summary>A start of the game: looks at the mark an earlier run left. <paramref name="died"/> says of a run (its process id and
    /// start) whether it died, null when it still runs (a second copy of the game). Returns whether the warm-up is skipped from here on.</summary>
    public static bool Settle(string dir, Func<int, long, bool?> died, DateTime now)
    {
        var lines = Lines(Running(dir));
        if (lines.Length == 0) return false;
        var run = lines[0].Split(' ');
        bool? end = lines.Length > 1 && run.Length == 2 && int.TryParse(run[0], NumberStyles.None, CultureInfo.InvariantCulture, out int pid)
            && long.TryParse(run[1], NumberStyles.None, CultureInfo.InvariantCulture, out long start) ? died(pid, start) : false;
        if (end == null) return false;
        // written before the mark goes: a start that dies between the two settles it again
        if (end == true && !Write(Skip(dir), PipelineWarmupStamp.Prefix(lines[1]) + "\n" + now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC\n")) return false;
        End(dir);
        return end == true;
    }

    /// <summary>When an earlier warm-up for this machine and build ended the game (the start that found it), null when none did.</summary>
    public static string Skipped(string dir, string key) =>
        Lines(Skip(dir)) is { Length: > 1 } lines && lines[0] == PipelineWarmupStamp.Prefix(key) ? lines[1] : null;

    /// <summary>The machine and build part of the warm-up that <see cref="Settle"/> wrote down last, null when there is none.</summary>
    public static string SkippedKey(string dir) => Lines(Skip(dir)) is { Length: > 1 } lines ? lines[0] : null;

    static string[] Lines(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : Array.Empty<string>(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
    }

    /// <summary>The file appears whole or not at all.</summary>
    static bool Write(string path, string text)
    {
        try
        {
            File.WriteAllText(path + ".tmp", text);
            File.Move(path + ".tmp", path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    static void Delete(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
