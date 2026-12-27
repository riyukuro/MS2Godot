using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The game is a window program: on Windows a console program it starts gets a terminal window of its own unless
/// <c>CreateNoWindow</c> is set (the compiler of the first setup showed one). Every place of the client that starts a program sets it.
/// </summary>
public class ChildProcessWindowTests
{
    static string Root([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    [Test]
    public void EveryStartedProgramHasNoTerminalWindow()
    {
        int starts = 0;
        var bare = new List<string>();
        foreach (var dir in new[] { "src", "game" })
            foreach (var file in Directory.EnumerateFiles(Path.Combine(Root(), dir), "*.cs", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(Root(), file).Replace('\\', '/');
                if (rel.StartsWith("game/tests/", StringComparison.Ordinal) || rel.Contains("/obj/") || rel.Contains("/.godot/")) continue;
                var text = Regex.Replace(File.ReadAllText(file), "//[^\r\n]*", "");   // a comment may hold a semicolon
                foreach (Match m in Regex.Matches(text, @"new\s+(?:[\w.]+\.)?ProcessStartInfo\b"))
                {
                    starts++;
                    int end = text.IndexOf(';', m.Index);
                    if (!Regex.IsMatch(text[m.Index..(end < 0 ? text.Length : end)], @"\bCreateNoWindow\s*=\s*true\b"))
                        bare.Add($"{rel}:{text.AsSpan(0, m.Index).Count('\n') + 1}");
                }
            }
        Assert.That(starts, Is.GreaterThanOrEqualTo(5), "the places are no longer found");
        Assert.That(bare, Is.Empty, "opens a terminal window on Windows: set CreateNoWindow = true");
    }
}
