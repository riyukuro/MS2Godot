using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// Source checks of game/ code that runs only under the engine: what a worker logs, what a stopped or refused thing lets
/// go, and the deferred calls that touch a node which may be freed before they run.
/// </summary>
public class GameReleaseGuardTests
{
    [Test]
    public void TheAtlasCacheLogsThroughTheWorkerSafeCalls()
    {
        // its setup build and the read-ahead readers run on workers, where an engine call after the quit crashed the exit
        Assert.That(Regex.IsMatch(Code("scripts/AtlasCache.cs"), @"\bGD\.\w+\("), Is.False, "AtlasCache calls GD directly");
    }

    [Test]
    public void TheStallSamplerReadsIntoItsOwnBuffer()
    {
        // State runs on the sampler thread while the main thread runs Read on the same files
        var state = Body(Code("scripts/StallRecorder.cs"), "public char State()");
        Assert.That(state, Does.Contain("stateBuf"));
        Assert.That(Regex.IsMatch(state, @"\bbuf\b"), Is.False, "State shares Read's buffer");
    }

    [Test]
    public void ARefusedBakeIsReleased()
    {
        var build = Body(Code("scripts/AnimBake.cs"), "bool BuildMesh(");
        var refused = build[build.IndexOf("if (baked == null)", StringComparison.Ordinal)..];
        Assert.That(refused[..refused.IndexOf("return false;", StringComparison.Ordinal)], Does.Contain("Release();"));
        var npc = Code("scripts/NpcBakes.cs");
        Assert.That(Regex.Matches(npc, @"b\.Release\(\); b = null;").Count, Is.EqualTo(2), "a refused or unfinished bake dropped unreleased");
        Assert.That(Regex.IsMatch(npc, @"Refused != null\) b = null"), Is.False);
    }

    static string Code(string rel)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "game", "project.godot")))
                return Regex.Replace(File.ReadAllText(Path.Combine(d.FullName, "game", rel)).Replace("\r\n", "\n"), @"//[^\n]*", "");
        Assert.Ignore("source tree not found");
        return null!;
    }

    /// <summary>The method from <paramref name="signature"/> to its closing brace.</summary>
    static string Body(string code, string signature)
    {
        int at = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.That(at, Is.GreaterThanOrEqualTo(0), signature);
        int open = code.IndexOf('{', at), depth = 0;
        for (int i = open; i < code.Length; i++)
            if (code[i] == '{') depth++;
            else if (code[i] == '}' && --depth == 0) return code[at..(i + 1)];
        return code[at..];
    }
}
