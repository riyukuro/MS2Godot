using System.Collections.Generic;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>LoadUGCMap (ugcmapdata_2.cpp:225-300) and FUN_1408a06a0 (@0x1408a06a0, ugcmapdata_1.cpp:150-156).</summary>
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
    public void TheDataHasTheHomeMap()
    {
        var data = System.Environment.GetEnvironmentVariable("MS2_DATA");
        if (string.IsNullOrEmpty(data) || !System.IO.Directory.Exists(data)) Assert.Ignore("MS2_DATA not set");
        using var packs = new PackSet(data);
        var t = new UgcMapTable(packs);
        // the home field: one group, not admin-only
        Assert.That(t.HasMap(62000000), Is.True);
        Assert.That(t.IsAdminOnly(62000000, 1), Is.False);
        Assert.That(t.HeightLimitOf(62000000, 1), Is.EqualTo(4));
        Assert.That(t.AdminOnlyOfEveryGroup(62000000), Is.False);
        Assert.That(t.HasMap(62000001), Is.False);
    }
}
