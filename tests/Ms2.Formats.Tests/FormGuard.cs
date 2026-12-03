using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// What the per-install cache form guards share (NpcBakeFormTests, AtlasFormTests, TableFormTests): a cache keyed by its data and a form
/// version, not by the game build, is only as honest as the check that the code shaping its files has not changed without
/// the version. These helpers read the source files, cut the regions a "&lt;tag&gt;: begin" .. "&lt;tag&gt;: end" comment pair
/// marks, and hash the text.
/// </summary>
static class FormGuard
{
    /// <summary>The text of each "<paramref name="tag"/>: begin" .. "<paramref name="tag"/>: end" region (line ends as \n, trailing spaces kept).</summary>
    public static List<string> Regions(string text, string tag)
    {
        var all = new List<string>();
        StringBuilder cur = null;
        foreach (var line in text.Split('\n'))
        {
            var t = line.Trim();
            if (t == $"// {tag}: begin") { Assert.That(cur, Is.Null, $"nested {tag}: begin"); cur = new StringBuilder(); }
            else if (t == $"// {tag}: end") { Assert.That(cur, Is.Not.Null, $"{tag}: end with no begin"); all.Add(cur.ToString()); cur = null; }
            else cur?.Append(line.TrimEnd('\r')).Append('\n');
        }
        Assert.That(cur, Is.Null, $"{tag}: begin with no end");
        return all;
    }

    /// <summary>How many "<paramref name="tag"/>: begin" lines the text has (the regions must pair with this).</summary>
    public static int Begins(string text, string tag) =>
        System.Text.RegularExpressions.Regex.Matches(text, @"^\s*// " + System.Text.RegularExpressions.Regex.Escape(tag) + @": begin\s*$",
            System.Text.RegularExpressions.RegexOptions.Multiline).Count;

    /// <summary>The first 16 hex digits of the SHA-256 of <paramref name="text"/>.</summary>
    public static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16].ToLowerInvariant();

    /// <summary>The file at <paramref name="rel"/> under the repository root, line ends as \n (the test is skipped where the
    /// source tree is not beside the test binaries).</summary>
    public static string Read(string rel)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "Ms2.Formats")) && File.Exists(Path.Combine(d.FullName, "game", "project.godot")))
                return File.ReadAllText(Path.Combine(d.FullName, rel)).Replace("\r\n", "\n");
        Assert.Ignore("source tree not found");
        return null!;
    }

    /// <summary>Every .cs file under the folder <paramref name="rel"/> (no bin/obj) as a path from the repository root, in name order.</summary>
    public static List<string> Files(string rel)
    {
        var root = FindRoot();
        return Directory.GetFiles(Path.Combine(root, rel), "*.cs", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
            .Where(f => !f.Contains("/bin/") && !f.Contains("/obj/"))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Every .cs file under the folder <paramref name="rel"/> (no bin/obj) but those in <paramref name="skip"/> (paths from
    /// the repository root), in name order, each as "name\ntext\n--\n".</summary>
    public static string ReadFolder(string rel, IReadOnlyCollection<string> skip = null)
    {
        var sb = new StringBuilder();
        foreach (var f in Files(rel).Where(f => skip == null || !skip.Contains(f)))
            sb.Append(f).Append('\n').Append(Read(f)).Append("\n--\n");
        return sb.ToString();
    }

    static string FindRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "Ms2.Formats")) && File.Exists(Path.Combine(d.FullName, "game", "project.godot")))
                return d.FullName;
        Assert.Ignore("source tree not found");
        return null!;
    }
}
