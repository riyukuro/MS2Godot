using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The npc bake cache (game/scripts/NpcBakes.cs) is keyed by the Npc archive's stamps and AnimBake.Version, not by the game
/// build: a game update does not rebake the 2200+ models (153-166 s on 31 threads). So the Version is what says "the output
/// of the bake changed", and these tests keep that honest: the code the output comes from is hashed here, and an edit to it
/// fails until the Version is bumped (the output changed) or the new hash is recorded (it did not), either way on purpose.
/// </summary>
public class NpcBakeFormTests
{
    /// <summary>The AnimBake.Version the recorded hash was taken at, and the hash of <see cref="BakeCode"/>.</summary>
    const int RecordedVersion = 2;
    const string RecordedHash = "7e2cb64392ccf313";

    /// <summary>The files the bake's output comes from (under the repository root): AnimBake's marked regions, whole files for
    /// the rest. The ModelBuilder helpers the bake samples with are not here (the file changes for other reasons): a change to
    /// what they return bumps the Version by hand (AnimBake.Version's doc).</summary>
    static readonly string[] Whole =
    {
        "game/scripts/BoneTrackCodec.cs",
        "src/Ms2.Formats/Model/KfAnimation.cs",
        "src/Ms2.Formats/Model/SkinJointMap.cs",
        "src/Ms2.Formats/Model/MathD.cs",
        "src/Ms2.Formats/Model/NifModel.cs",
    };
    const string AnimBakeFile = "game/scripts/AnimBake.cs";

    [Test]
    public void BakeCodeIsHashedAtItsVersion()
    {
        var (hash, version) = Current();
        Assert.That(version, Is.GreaterThanOrEqualTo(RecordedVersion), "AnimBake.Version went down");
        Assert.That(hash == RecordedHash && version == RecordedVersion, Is.True,
            $"The bake's code or AnimBake.Version changed (Version {version}, hash {hash}; recorded: Version {RecordedVersion}, hash {RecordedHash}). " +
            "The npc bake cache is not keyed by the game build, so a change that alters what the bake writes MUST bump AnimBake.Version " +
            "(every player's cache is then rebaked once, about 160 s). If the edit leaves the output as it was (a rename, a comment, " +
            "a speed-up with the same values), record the new hash here without a bump; if you bumped, record both.");
    }

    [Test]
    public void BakeRegionsAreMarkedInPairs()
    {
        var text = Read(AnimBakeFile);
        Assert.That(Regex.Matches(text, @"^\s*// bake-form: begin\s*$", RegexOptions.Multiline).Count, Is.GreaterThanOrEqualTo(1));
        Assert.That(Regions(text).Count, Is.EqualTo(Regex.Matches(text, @"^\s*// bake-form: begin\s*$", RegexOptions.Multiline).Count),
            "every 'bake-form: begin' needs its 'bake-form: end'");
        var all = string.Concat(Regions(text));
        Assert.That(all, Does.Contain("public static AnimBake Compute(").And.Contain("public byte[] Serialize()").And.Contain("public static AnimBake Deserialize("),
            "the marked regions hold the compute and the cache's body code");
    }

    /// <summary>The cache's key has no assembly ids in it (the shape that rebaked everything on every game update): the build
    /// part is a constant, and CacheStore.Build (module version ids) is not called for the npc bakes.</summary>
    [Test]
    public void NpcBakeKeyHasNoAssemblyIds()
    {
        var text = Read("game/scripts/NpcBakes.cs");
        var code = Regex.Replace(Regex.Replace(text, @"///.*", ""), @"//.*", "");
        Assert.That(code, Does.Not.Contain("CacheStore.Build("), "NpcBakes keys on module version ids again");
        Assert.That(code, Does.Not.Contain("ModuleVersionId").And.Not.Contain("GetName().Version").And.Not.Contain("GetLastWriteTime(typeof"));
        Assert.That(code, Does.Contain("const string BuildPart ="), "the bakes' build part is one constant");
        Assert.That(Regex.Matches(code, @"\bbuild\b\s*=\s*BuildPart\b").Count, Is.EqualTo(1), "the build part comes from BuildPart");
    }

    static (string Hash, int Version) Current()
    {
        var sb = new StringBuilder();
        sb.Append("animbake\n");
        foreach (var r in Regions(Read(AnimBakeFile))) sb.Append(r).Append("\n--\n");
        foreach (var f in Whole) sb.Append(f).Append('\n').Append(Read(f)).Append("\n--\n");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..16].ToLowerInvariant();
        var m = Regex.Match(Read(AnimBakeFile), @"public const int Version = (\d+);");
        Assert.That(m.Success, "AnimBake.Version not found");
        return (hash, int.Parse(m.Groups[1].Value));
    }

    /// <summary>The text of each "bake-form: begin" .. "bake-form: end" region (line ends as \n, trailing spaces kept).</summary>
    static List<string> Regions(string text)
    {
        var all = new List<string>();
        StringBuilder cur = null;
        foreach (var line in text.Split('\n'))
        {
            var t = line.Trim();
            if (t == "// bake-form: begin") { Assert.That(cur, Is.Null, "nested bake-form: begin"); cur = new StringBuilder(); }
            else if (t == "// bake-form: end") { Assert.That(cur, Is.Not.Null, "bake-form: end with no begin"); all.Add(cur.ToString()); cur = null; }
            else cur?.Append(line.TrimEnd('\r')).Append('\n');
        }
        Assert.That(cur, Is.Null, "bake-form: begin with no end");
        return all;
    }

    static string Read(string rel)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "Ms2.Formats")) && File.Exists(Path.Combine(d.FullName, "game", "project.godot")))
                return File.ReadAllText(Path.Combine(d.FullName, rel)).Replace("\r\n", "\n");
        Assert.Ignore("source tree not found");
        return null!;
    }
}
