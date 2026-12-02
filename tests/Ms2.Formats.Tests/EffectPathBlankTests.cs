using System.Text.RegularExpressions;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// An effect path with a leading or trailing blank in the npc and skill xml. The client trims the file path before it opens the
/// file (EffectDataManager::LoadEffectData @0x14119fc50, effectservice.cpp:594-629: TrimLeft and TrimRight on the file path
/// after GetEffectData @0x14119f870, :556-577, has made it lower case with forward slashes). The path it trims is the one
/// GetXmlPath built ("./Data/Xml/Effect/" + the path), so a trailing blank goes and a leading one stays; the skill's arrow
/// loader (SkillArrow::Load @0x1407df190, skillattackdata.cpp:97-122) hands the strings on untrimmed.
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

    /// <summary>The effect files the npc and skill xml name with a blank at either end resolve as the client resolves them:
    /// a trailing blank is cut, a leading blank stays and opens nothing; the sound and model files with blanks are counted
    /// (none is expected).</summary>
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
        int before = 0, after = 0, leading = 0;
        var unresolved = new List<string>();
        var wrong = new List<string>();
        foreach (var (file, attr, value) in fx)
        {
            // the lookup the table made before it trimmed: the path as the xml wrote it
            if (packs.Exists("Xml", "effect/" + value.Replace('\\', '/').ToLowerInvariant())) before++;
            bool resolves = effects.Get(value) != null;
            if (value != value.TrimStart())
            {
                // the client's path keeps a leading blank, so its file is never opened
                leading++;
                if (resolves) wrong.Add($"{file} {attr} '{value}' resolves, the client keeps the leading blank");
                continue;
            }
            if (resolves) after++;
            else if (effects.Get(value.Trim()) == null) unresolved.Add($"{file} {attr} '{value}' (the trimmed path has no effect file either)");
            else wrong.Add($"{file} {attr} '{value}' does not resolve with its trailing blank cut");
        }
        TestContext.Progress.WriteLine($"{DataSets.Var}: {scanned} npc and skill xml files; {fx.Count} effect paths with blanks at an end in the npc and skill xml ({fx.Select(f => f.Value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count()} distinct), " +
            $"{before} resolve untrimmed, {after} resolve trimmed, {leading} have a leading blank, {unresolved.Count} have no file either way; " +
            $"other files with blanks: {others.Count} ({string.Join(", ", others.Select(o => o.Attr).Distinct().Take(8))})");
        Assert.That(wrong, Is.Empty, string.Join("\n", wrong.Take(20)));
        Assert.That(after, Is.EqualTo(fx.Count - leading - unresolved.Count), string.Join("\n", unresolved.Take(20)));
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
        if (rows.Count == 0) Assert.Pass($"{DataSets.Var}: the Spatoy skill file (405.xml) has no path with a blank at an end");
        foreach (var (file, attr, value) in rows)
            Assert.That(effects.Get(value), Is.Not.Null, $"{file} {attr} '{value}'");
    }

    /// <summary>The client keeps a leading blank in the path it opens and cuts a trailing one (CString TrimLeft/TrimRight on
    /// "./Data/Xml/Effect/" + the path, effectservice.cpp:597-599), so of an effect file that exists, the name with a blank
    /// after it resolves and the name with a blank before it does not.</summary>
    [Test]
    [GameData]
    public void OnlyTheTrailingBlankIsCut()
    {
        using var packs = new PackSet(DataSets.Dir());
        var effects = new EffectTable(packs);
        string name = packs.List("Xml").Where(n => n.StartsWith("effect/", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            .OrderBy(n => n, StringComparer.Ordinal).Select(n => n["effect/".Length..]).FirstOrDefault(n => effects.Get(n) != null);
        Assert.That(name, Is.Not.Null, $"{DataSets.Var}: no effect file resolves");
        Assert.That(effects.Get(name + " \t"), Is.Not.Null, $"'{name} \\t'");
        Assert.That(effects.Get(" " + name), Is.Null, $"' {name}'");
    }
}
