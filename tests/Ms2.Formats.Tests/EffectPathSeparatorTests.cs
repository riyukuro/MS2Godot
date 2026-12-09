using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// An effect part's filePath that doubles a path separator ("NPC/Skill/x//y.nif", "NPC/Skill/\x/y.nif"). The client opens it
/// as written: NormalizePath @0x14028e7c0 (commonutil.cpp:976) lowers it and turns '\' into '/', CFileSystem::NormalizePath
/// @0x14039c050 (filesystem.cpp:985) folds only "/../", and CPackFile::Read @0x1406b0e20 (ms2filestring.cpp:350) finds the entry
/// by an exact match (CMS2FileString::GetIndex @0x1406bc5c0, ms2filestring.cpp:642), so such a part never draws there.
/// <see cref="EffectTable"/> makes each run of separators one '/' so the part draws (a data slip fixed on purpose).
/// </summary>
[DataFixture]
public class EffectPathSeparatorTests
{
    [Test]
    public void ARunOfSeparatorsBecomesOneSlash()
    {
        var parts = EffectTable.Parse(XDocument.Parse("<ms2>"
            + "<effect type=\"nif\" filePath=\"NPC/Skill/A//b.nif\"/>"
            + "<effect type=\"nif\" filePath=\"NPC/Skill/\\C/d.nif\"/>"
            + "<effect type=\"nif\" filePath=\"NPC\\Skill\\\\e.nif\"/>"
            + "<effect type=\"nif\" filePath=\"NPC\\Skill\\f.nif\"/>"
            + "<effect type=\"sound\" group=\"g\" event=\"e\"/></ms2>"));
        Assert.That(parts.Select(p => p.FilePath), Is.EqualTo(new[]
        {
            "NPC/Skill/A/b.nif", "NPC/Skill/C/d.nif", "NPC/Skill/e.nif",
            "NPC\\Skill\\f.nif",   // one separator each: left as written
            null,
        }));
    }

    /// <summary>Every nif part of the data's effect xml whose path doubles a separator: its folded path is an entry of the effect
    /// model archive, which the path as written is not.</summary>
    [Test]
    [GameData]
    public void EveryDoubledNifPathOpensOnceFolded()
    {
        using var packs = new PackSet(DataSets.Dir());
        int files = 0, doubled = 0, opens = 0, before = 0;
        var missing = new List<string>();
        foreach (var entry in packs.List("Xml").Where(n => n.StartsWith("effect/", StringComparison.OrdinalIgnoreCase)
                     && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).OrderBy(n => n, StringComparer.Ordinal))
        {
            files++;
            XDocument x;
            try { x = XDocument.Parse(PackXml.Text(packs.Read("Xml", entry))); }
            catch (System.Xml.XmlException) { continue; }
            foreach (var e in x.Descendants("effect"))
            {
                string raw = (string)e.Attribute("filePath");
                if (raw == null || !string.Equals((string)e.Attribute("type"), "nif", StringComparison.OrdinalIgnoreCase)) continue;
                string asWritten = raw.Replace('\\', '/');
                if (!asWritten.Contains("//")) continue;
                doubled++;
                if (packs.Exists("Resource/Model/Effect", asWritten.ToLowerInvariant())) before++;
                string folded = EffectTable.OneSeparator(raw).Replace('\\', '/').ToLowerInvariant();
                if (packs.Exists("Resource/Model/Effect", folded)) opens++;
                else missing.Add($"{entry}: {raw}");
            }
        }
        TestContext.Progress.WriteLine($"{DataSets.Var}: {files} effect xml files, {doubled} nif parts doubling a separator, " +
            $"{before} open as written, {opens} open folded, {missing.Count} have no file either way");
        Assert.That(files, Is.GreaterThan(0));
        // KMS2_DEV, the restored KMS data and GMS2 each have 5: none found means the detection broke and nothing was checked
        Assert.That(doubled, Is.GreaterThan(0), "no doubled-separator nif path found: nothing checked");
        Assert.That(before, Is.EqualTo(0), "a doubled path never names an entry");
        Assert.That(missing, Is.Empty, "a doubled nif path that opens nowhere once folded");
    }
}
