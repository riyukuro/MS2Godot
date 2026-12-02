using System.Text.RegularExpressions;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// An effect path with a leading or trailing blank in the npc and skill xml. The client trims it before it opens the file
/// (EffectDataManager::LoadEffectData @0x14119fc50, effectservice.cpp:594-629: TrimLeft and TrimRight on the file path after
/// GetEffectData @0x14119f870, :556-577, has made it lower case with forward slashes); the skill's arrow loader
/// (SkillArrow::Load @0x1407df190, skillattackdata.cpp:97-122) hands the strings on untrimmed.
/// </summary>
[DataFixture]
public class EffectPathBlankTests
{
    static readonly Regex Attr = new("(\\w+)=\"([^\"]*)\"", RegexOptions.Compiled);
    static readonly Regex PathLike = new("\\.(xml|nif|kf|kfm|kfa|wav|ogg|mp3|dds|png|nb|ntf|fx)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Every attribute value of every npc and skill xml that names a file and has a blank at either end.</summary>
    static (int Scanned, List<(string File, string Attr, string Value)> Found) Blanked(PackSet packs)
    {
        var found = new List<(string, string, string)>();
        var entries = packs.List("Xml").Where(n => (n.StartsWith("npcdata/", StringComparison.OrdinalIgnoreCase) || n.StartsWith("npc/", StringComparison.OrdinalIgnoreCase) ||   // GMS2 keeps one file per npc and per skill
                     n.StartsWith("skilldata/", StringComparison.OrdinalIgnoreCase) || n.StartsWith("skill/", StringComparison.OrdinalIgnoreCase)) && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).OrderBy(n => n, StringComparer.Ordinal).ToList();
        foreach (var entry in entries)
        {
            string text = PackXml.Text(packs.Read("Xml", entry));
            foreach (Match m in Attr.Matches(text))
            {
                string v = m.Groups[2].Value;
                if (v.Length > 0 && v != v.Trim() && PathLike.IsMatch(v.Trim())) found.Add((entry, m.Groups[1].Value, v));
            }
        }
        return (entries.Count, found);
    }

    /// <summary>The effect files the npc and skill xml name with a blank at either end resolve as the client resolves them,
    /// which is with the blanks cut; the sound and model files with blanks are counted (none is expected).</summary>
    [Test]
    [GameData]
    public void EffectPathsWithBlanksResolveTrimmed()
    {
        using var packs = new PackSet(DataSets.Dir());
        var effects = new EffectTable(packs);
        var (scanned, all) = Blanked(packs);
        Assert.That(scanned, Is.GreaterThan(0));
        var fx = all.Where(f => f.Value.Trim().EndsWith(".xml", StringComparison.OrdinalIgnoreCase) &&
                                (f.Attr.StartsWith("effect", StringComparison.OrdinalIgnoreCase) || f.Attr.EndsWith("effect", StringComparison.OrdinalIgnoreCase))).ToList();
        var others = all.Except(fx).ToList();
        int before = 0, after = 0;
        var unresolved = new List<string>();
        foreach (var (file, attr, value) in fx)
        {
            // the lookup the table made before it trimmed: the path as the xml wrote it
            if (packs.Exists("Xml", "effect/" + value.Replace('\\', '/').ToLowerInvariant())) before++;
            if (effects.Get(value) != null) after++;
            else if (effects.Get(value.Trim()) == null) unresolved.Add($"{file} {attr} '{value}' (the trimmed path has no effect file either)");
        }
        TestContext.Progress.WriteLine($"{DataSets.Var}: {scanned} npc and skill xml files; {fx.Count} effect paths with blanks at an end in the npc and skill xml ({fx.Select(f => f.Value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count()} distinct), " +
            $"{before} resolve untrimmed, {after} resolve trimmed, {unresolved.Count} have no file either way; " +
            $"other files with blanks: {others.Count} ({string.Join(", ", others.Select(o => o.Attr).Distinct().Take(8))})");
        Assert.That(after, Is.EqualTo(fx.Count - unresolved.Count), string.Join("\n", unresolved.Take(20)));
        Assert.That(before, Is.LessThanOrEqualTo(after));
    }

    /// <summary>The blank-ended arrow effect of the Spatoy skill 40501215 (405.xml), and its remain effect, resolve.</summary>
    [Test]
    [GameData]
    public void SpatoyArrowEffectResolves()
    {
        using var packs = new PackSet(DataSets.Dir());
        var effects = new EffectTable(packs);
        var rows = Blanked(packs).Found.Where(f => f.File.EndsWith("/405.xml", StringComparison.OrdinalIgnoreCase)).ToList();
        if (rows.Count == 0) Assert.Ignore($"{DataSets.Var}: the Spatoy skill file (405.xml) has no path with a blank at an end");
        foreach (var (file, attr, value) in rows)
            Assert.That(effects.Get(value), Is.Not.Null, $"{file} {attr} '{value}'");
    }
}
