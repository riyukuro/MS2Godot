using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>LoadUGCMap (ugcmapdata_2.cpp:225-300) and FUN_1408a06a0 (@0x1408a06a0, ugcmapdata_1.cpp:150-156).</summary>
[DataFixture]
public class UgcMapTableTests
{
    static UgcMapTable Table(params (int Id, string Xml)[] maps)
    {
        var docs = new Dictionary<int, XDocument>();
        foreach (var (id, xml) in maps) docs[id] = XDocument.Parse(xml);
        return new UgcMapTable(docs);
    }

    [Test]
    public void AGroupsAdminOnlyIsRead()
    {
        var t = Table((2000001, "<ugcmap><group no=\"1\" adminOnly=\"1\"/><group no=\"2\" adminOnly=\"0\"/></ugcmap>"));
        Assert.That(t.IsAdminOnly(2000001, 1), Is.True);
        Assert.That(t.IsAdminOnly(2000001, 2), Is.False);
    }

    [TestCase("1", true)]
    [TestCase("true", true)]
    [TestCase("Yes", true)]
    [TestCase("0", false)]
    [TestCase("2", false)]
    public void TheFlagIsXmlQuerysBool(string value, bool admin) =>
        Assert.That(Table((5, $"<ugcmap><group no=\"3\" adminOnly=\"{value}\"/></ugcmap>")).IsAdminOnly(5, 3), Is.EqualTo(admin));

    [Test]
    public void NoMapOrNoGroupIsFalse()
    {
        var t = Table((5, "<ugcmap><group no=\"3\" adminOnly=\"1\"/></ugcmap>"), (6, "<other><group no=\"3\" adminOnly=\"1\"/></other>"));
        Assert.That(t.IsAdminOnly(7, 3), Is.False, "no file");
        Assert.That(t.IsAdminOnly(6, 3), Is.False, "no <ugcmap> root");
        Assert.That(t.HasMap(6), Is.False);
        Assert.That(t.IsAdminOnly(5, 4), Is.False, "no group");
        Assert.That(t.HasMap(5), Is.True);
    }

    [Test]
    public void AGroupWithoutNoIsGroup0AndARepeatedNoKeepsTheLast()
    {
        var t = Table((5, "<ugcmap><group adminOnly=\"1\"/><group no=\"2\" adminOnly=\"1\"/><group no=\"2\" adminOnly=\"0\"/></ugcmap>"));
        Assert.That(t.IsAdminOnly(5, 0), Is.True);
        Assert.That(t.IsAdminOnly(5, 2), Is.False);
    }

    [Test]
    public void EveryGroupAnswersOnlyWhenTheGroupsAgree()
    {
        var t = Table((1, "<ugcmap><group no=\"1\" adminOnly=\"1\"/><group no=\"2\" adminOnly=\"1\"/></ugcmap>"),
            (2, "<ugcmap><group no=\"1\" adminOnly=\"1\"/><group no=\"2\" adminOnly=\"0\"/></ugcmap>"),
            (3, "<ugcmap/>"));
        Assert.That(t.AdminOnlyOfEveryGroup(1), Is.True);
        Assert.That(t.AdminOnlyOfEveryGroup(2), Is.Null);
        Assert.That(t.AdminOnlyOfEveryGroup(3), Is.False);
        Assert.That(t.AdminOnlyOfEveryGroup(4), Is.False, "no map");
    }

    [Test]
    public void AGroupsHeightLimitIsRead()
    {
        var t = Table((5, "<ugcmap><group no=\"1\" heightLimit=\"4\"/><group no=\"2\"/></ugcmap>"));
        Assert.That(t.HeightLimitOf(5, 1), Is.EqualTo(4));
        Assert.That(t.HeightLimitOf(5, 2), Is.Zero, "absent");
        Assert.That(t.HeightLimitOf(5, 3), Is.Zero, "no group");
        Assert.That(t.HeightLimitOf(6, 1), Is.Zero, "no map");
    }

    [Test]
    public void TheEntryIsTheEightDigitMapId() => Assert.That(UgcMapTable.EntryOf(2000001), Is.EqualTo("ugcmap/02000001.xml"));

    [Test]
    [GameData]
    public void TheDataHasTheHomeMap()
    {
        var data = DataSets.Dir();
        using var packs = new PackSet(data);
        var t = new UgcMapTable(packs);
        // the home field: one group, not admin-only
        Assert.That(t.HasMap(62000000), Is.True);
        Assert.That(t.IsAdminOnly(62000000, 1), Is.False);
        Assert.That(t.HeightLimitOf(62000000, 1), Is.EqualTo(4));
        Assert.That(t.AdminOnlyOfEveryGroup(62000000), Is.False);
        Assert.That(t.HasMap(62000001), Is.False);
    }

    /// <summary>privilegeTaxi (ugcmapdata_2.cpp:269, XmlQuery bool) and FUN_14050da30's table half: a group without it, an
    /// unknown group or map is no privilege.</summary>
    [Test]
    public void AGroupsTaxiPrivilegeIsRead()
    {
        var t = Table((5, "<ugcmap><group no=\"1\" privilegeTaxi=\"1\"/><group no=\"2\" privilegeTaxi=\"0\"/><group no=\"3\"/></ugcmap>"));
        Assert.That(t.HasTaxiPrivilege(5, 1), Is.True);
        Assert.That(t.HasTaxiPrivilege(5, 2), Is.False);
        Assert.That(t.HasTaxiPrivilege(5, 3), Is.False, "absent");
        Assert.That(t.HasTaxiPrivilege(5, 4), Is.False, "no group");
        Assert.That(t.HasTaxiPrivilege(6, 1), Is.False, "no map");
        Assert.That(t.HasTaxiPrivilege(0, 1), Is.False, "map 0 (FUN_1408a0d30 takes mapID > 0)");
    }

    /// <summary>Every group of every ugcmap file: the table's taxi privilege is the attribute's XmlQuery bool.</summary>
    [Test]
    [GameData]
    public void EveryGroupsTaxiPrivilegeMatchesItsAttribute()
    {
        using var packs = new PackSet(DataSets.Dir());
        var ugc = new UgcMapTable(packs);
        int groups = 0, privileged = 0;
        var problems = new List<string>();
        foreach (var entry in packs.List("Xml").Where(e => e.StartsWith("ugcmap/", StringComparison.Ordinal) && e.EndsWith(".xml", StringComparison.Ordinal)))
        {
            if (!int.TryParse(Path.GetFileNameWithoutExtension(entry), out int mapId)) continue;
            var doc = XDocument.Parse(System.Text.Encoding.UTF8.GetString(packs.Read("Xml", entry)).TrimStart('\uFEFF'));
            if (doc.Root is not { Name.LocalName: "ugcmap" } root) continue;
            var last = new Dictionary<int, bool>();
            foreach (var g in root.Elements("group"))
                last[int.TryParse((string)g.Attribute("no"), out int n) ? n : 0] =
                    ((string)g.Attribute("privilegeTaxi"))?.ToLowerInvariant() is "true" or "yes" or "1";
            foreach (var (no, want) in last)
            {
                groups++;
                if (want) privileged++;
                if (ugc.HasTaxiPrivilege(mapId, no) != want) problems.Add($"map {mapId} group {no}: want {want}");
            }
        }
        TestContext.Out.WriteLine($"{DataSets.Dir()}: {groups} groups, {privileged} with privilegeTaxi");
        Assert.That(groups, Is.GreaterThan(0));
        Assert.That(problems, Is.Empty);
    }
}
