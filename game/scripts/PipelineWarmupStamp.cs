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

    /// <summary>Where a key's shader sources start: the part before is the device's (GPU, driver, engine build).</summary>
    public const string ShadersMark = " | shaders ";

    /// <summary>Ends the machine and build part of a warm-up with the engine's Mobile renderer, whose pipelines are others than
    /// Forward+'s: each has its own stamp, and one that ended the game does not take the other's warm-up away.</summary>
    public const string MobileMark = " | mobile";

    /// <summary>The machine and build part of <paramref name="key"/>: all of it before <see cref="SettingsMark"/>.</summary>
    public static string Prefix(string key)
    {
        key = key.Trim();
        int i = key.IndexOf(SettingsMark, StringComparison.Ordinal);
        return i < 0 ? key : key[..i];
    }

    /// <summary>The device part of <paramref name="key"/>: all of it before <see cref="ShadersMark"/>.</summary>
    public static string Device(string key)
    {
        key = Prefix(key);
        int i = key.IndexOf(ShadersMark, StringComparison.Ordinal);
        return i < 0 ? key : key[..i];
    }

    public static bool IsMobile(string key) => Prefix(key).EndsWith(MobileMark, StringComparison.Ordinal);

    /// <summary>Whether a warm-up with Forward+ once ended normally on the GPU of <paramref name="key"/> (its name and vendor),
    /// whatever the driver and the build were.</summary>
    public static bool ForwardPlusRan(string stamp, string key) => Lines(stamp).Any(l => !IsMobile(l) && Gpu(l) == Gpu(key));

    static string Gpu(string key) => string.Join(" | ", key.Trim().Split(" | ").Take(2));

    static IEnumerable<string> Lines(string stamp) =>
        (stamp ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0);

    /// <summary>The warm-up is due for <paramref name="key"/>: <paramref name="stamp"/> (the file's text, null when there
    /// is none) has no line for it.</summary>
    public static bool Due(string stamp, string key) => !Lines(stamp).Contains(key.Trim());

    /// <summary>The stamp's text after a warm-up for <paramref name="key"/>: the lines of <paramref name="stamp"/> for the
    /// same machine and build, and the other renderer's for the same GPU (going back to it warms up nothing it has already, and
    /// <see cref="ForwardPlusRan"/> goes by them), then <paramref name="key"/>.</summary>
    public static string Next(string stamp, string key)
    {
        key = key.Trim();
        string prefix = Prefix(key);
        return string.Join("\n", Lines(stamp).Where(l => l != key && (Prefix(l) == prefix || IsMobile(l) != IsMobile(key) && Gpu(l) == Gpu(key))).Distinct().Append(key)) + "\n";
    }
}
