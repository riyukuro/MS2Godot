using System;
using System.Collections.Generic;
using System.Linq;

namespace Ms2Godot;

/// <summary>
/// Setup's pipeline warm-up stamp (user://pipeline-warmup.txt, <see cref="PipelineWarmup"/>): one key a line, each a
/// setup the warm-up ran for. A key is the machine and build part (GPU, driver, engine build, shader sources), then the
/// settings part from <see cref="SettingsMark"/> on (multisampling, path tracing). The engine's pipeline cache keeps the
/// pipelines of every setting it has drawn with, so the stamp keeps the keys of each setting for the same machine and
/// build: switching path tracing on and off again does not warm up again. A key for another machine or build (a new
/// driver, a game update with shader changes) drops the others, which the cache no longer has a use for. Godot-free:
/// tests drive it with made-up keys.
/// </summary>
public static class PipelineWarmupStamp
{
    /// <summary>Where a key's settings part starts.</summary>
    public const string SettingsMark = " | msaa ";

    /// <summary>The machine and build part of <paramref name="key"/>: all of it before <see cref="SettingsMark"/>.</summary>
    public static string Prefix(string key)
    {
        key = key.Trim();
        int i = key.IndexOf(SettingsMark, StringComparison.Ordinal);
        return i < 0 ? key : key[..i];
    }

    static IEnumerable<string> Lines(string stamp) =>
        (stamp ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0);

    /// <summary>The warm-up is due for <paramref name="key"/>: <paramref name="stamp"/> (the file's text, null when there
    /// is none) has no line for it.</summary>
    public static bool Due(string stamp, string key) => !Lines(stamp).Contains(key.Trim());

    /// <summary>The stamp's text after a warm-up for <paramref name="key"/>: the lines of <paramref name="stamp"/> for the
    /// same machine and build, then <paramref name="key"/>.</summary>
    public static string Next(string stamp, string key)
    {
        key = key.Trim();
        string prefix = Prefix(key);
        return string.Join("\n", Lines(stamp).Where(l => l != key && Prefix(l) == prefix).Distinct().Append(key)) + "\n";
    }
}
