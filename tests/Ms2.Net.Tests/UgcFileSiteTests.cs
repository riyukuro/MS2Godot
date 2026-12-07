using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// The file calls in game/ that take a name from outside (UgcFileService's Custom paths, ProfileImageService's downloads).
/// The paths go through Ms2.Ui.UgcPaths (unit tested in Ms2.Ui.Tests); these checks keep the game side on it: the shell
/// opens only a path under the Custom root, and a refused path ("") reaches no file call.
/// </summary>
public class UgcFileSiteTests
{
    [Test]
    public void TheShellOpensOnlyCustomPathsFixedAddressesOrWebPages()
    {
        var game = GameDir();
        var bad = new List<string>();
        foreach (var path in Directory.EnumerateFiles(game, "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(game, path).Replace(Path.DirectorySeparatorChar, '/');
            var lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                if (!lines[i].Contains("ShellOpen(", StringComparison.Ordinal)) continue;
                string site = $"{rel}:{i + 1}";
                bool ok = rel switch
                {
                    // the folder made under the root two lines up, the file checked on the same line
                    "net/UgcFileService.cs" => lines[i].Contains("UgcPaths.Root") || Window(lines, i, 8).Contains("UgcPaths.Root"),
                    // WebPage.Target: http and https only
                    "ui/WebBrowser.cs" => File.ReadAllText(path).Contains("WebPage.Target(url)"),
                    // the founders' page and the refusal box's two fixed nexon addresses
                    "flow/FrontEndBoxes.cs" => lines[i].Contains("LoginRefusalBox.FoundersUrl"),
                    "flow/GameFlow.cs" => lines[i].Contains("onExternalBlock"),
                    _ => false,
                };
                if (!ok) bad.Add(site);
            }
        }
        Assert.That(bad, Is.Empty, "ShellOpen with a path not checked: " + string.Join(", ", bad));
    }

    [Test]
    public void CustomPathsAreTheCheckedOnes()
    {
        var ugc = File.ReadAllText(Path.Combine(GameDir(), "net", "UgcFileService.cs")).Replace("\r\n", "\n");
        Assert.That(ugc, Does.Contain("public static string Local(string path, bool folder = false) => Ms2.Ui.UgcPaths.Local(path, folder);"));
        Assert.That(Regex.IsMatch(ugc, @"public static string Global\(string path, bool folder = false\)\n    \{\n        var l = Local\(path, folder\);\n        if \(l\.Length == 0\) return """";"),
            "Global keeps a refused path empty");
        Assert.That(Regex.Matches(ugc, @"System\.IO\.\w+\.\w+\(Global\(").Count, Is.EqualTo(0), "a file call on an unchecked Global(...)");
        Assert.That(Regex.Matches(ugc, @"new System\.IO\.\w+Info\(Global\(").Count, Is.EqualTo(0), "a file info on an unchecked Global(...)");
        Assert.That(Regex.Matches(ugc, @"Image\.LoadFromFile\(Global\(").Count, Is.EqualTo(0), "an image load on an unchecked Global(...)");
    }

    [Test]
    public void DownloadsWriteOnlyPlainNames()
    {
        var svc = File.ReadAllText(Path.Combine(GameDir(), "net", "ProfileImageService.cs"));
        Assert.That(svc, Does.Contain("if (!Ms2.Ui.UgcPaths.SafeFileName(name)) return null;"));
        Assert.That(svc, Does.Contain("Ms2.Ui.UgcPaths.FileUnder(dir, name) == null"));
    }

    static string Window(string[] lines, int i, int back) => string.Join("\n", lines[Math.Max(0, i - back)..(i + 1)]);

    static string GameDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "Ms2.Net")) && File.Exists(Path.Combine(d.FullName, "game", "project.godot")))
                return Path.Combine(d.FullName, "game");
        throw new DirectoryNotFoundException("game/ not found above " + AppContext.BaseDirectory);
    }
}
