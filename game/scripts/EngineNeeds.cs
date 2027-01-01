using System.IO;
using System.Linq;
using Godot;

namespace Ms2Godot;

/// <summary>
/// What the game cannot do without in the engine it runs on, looked at once as it starts (main thread, the first autoload): the
/// player of the client's keyframe files (<see cref="NativeClips"/>), without which every character and moving prop stands still,
/// the client's order of blended draws (<see cref="NativeSort"/>), without which they are drawn in Godot's own, and the text keys of
/// the clips (<see cref="NativeEvents"/>), without which nothing happens at a sequence's hits, steps and end. And the C# library must be the engine's own
/// (<see cref="BankStream.Fault"/>): with an older one each sound is decoded whole as it starts. What is missing is one
/// line at the top of the log that names the engine release this game is built for (engine/release.txt, kept in the assembly). The
/// game goes on: it can still be looked at. A check scene and the perf gate end there with <see cref="ExitCode"/>,
/// as what they measure would be wrong; <c>--engine-check</c> only answers, for the scripts that run many of them and for the export.
/// </summary>
public static class EngineNeeds
{
    public const int ExitCode = 3;
    /// <summary>How the line begins; the scripts look for it.</summary>
    public const string Mark = "engine: WRONG BUILD";

    /// <summary>The release tag engine/release.txt named when the game was built.</summary>
    public static string Release { get; } = ReadRelease();

    static string ReadRelease()
    {
        using var s = typeof(EngineNeeds).Assembly.GetManifestResourceStream("engine-release.txt");
        if (s == null) return "named in engine/release.txt";
        using var r = new StreamReader(s);
        while (r.ReadLine() is { } line)
            if (line.StartsWith("tag ", System.StringComparison.Ordinal)) return line[4..].Trim();
        return "named in engine/release.txt";
    }

    /// <summary>The one line for all that is missing, or null.</summary>
    public static string Line(string clips, string sort, string keys, string sounds)
    {
        string what = clips == null ? null : clips + ", so characters and moving props stand still";
        if (sort != null) what = (what == null ? "" : what + "; ") + sort + ", so glass, water and effects can cover each other wrongly";
        if (keys != null) what = (what == null ? "" : what + "; ") + keys + ", so skills, steps and npcs make no effects and end wrongly";
        if (sounds != null) what = (what == null ? "" : what + "; ") + sounds + ", so each sound is decoded whole as it starts";
        return what == null ? null : Line(what);
    }

    static string Line(string what) =>
        $"{Mark}: {what}. This is {Engine.GetVersionInfo()["string"]}; the game needs the engine release {Release} (README)";

    public static void Look()
    {
        string fault = Line(NativeClips.Fault, NativeSort.Fault, NativeEvents.Fault, BankStream.Fault);
        bool asked = OS.GetCmdlineUserArgs().Contains("--engine-check");
        if (fault != null) GD.PrintErr(fault);
        else if (asked) GD.Print($"engine: ok ({Release})");
        if (asked || fault != null && Measures()) System.Environment.Exit(fault == null ? 0 : ExitCode);
    }

    /// <summary>A run whose result would be wrong.</summary>
    static bool Measures()
    {
#if MS2_TESTHOOKS
        return CheckProfile.IsCheckRun || !string.IsNullOrEmpty(TestHooks.Env(Hook.PERF_GATE));
#else
        return false;
#endif
    }
}
