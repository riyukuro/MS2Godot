using System.Globalization;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The field camera files: every field that sets useFileSetting, loaded as LoadMapCamera does.</summary>
[DataFixture]
public class BossTargetCameraDataTests
{
    [Test]
    [GameData]
    public void ZakumsFieldLoadsItsBossTargetCamera()
    {
        var packs = new PackSet(DataSets.Dir());
        var f = FieldData.FindById(packs, 2000207);
        Assert.That(f.Camera.UseFileSetting, Is.True);
        var d = BossTargetCameraData.Load(packs, f);
        Assert.That(d, Is.Not.Null);
        Assert.That(d.HAngleDeg, Is.EqualTo(180f));
        Assert.That(d.VAngleDeg, Is.EqualTo(90f));
        Assert.That(d.DistanceOffset, Is.EqualTo(1500f));
        Assert.That(d.DetachDistance, Is.EqualTo(3000f));
        Assert.That(d.ViewOffsetZ, Is.EqualTo(375f));
        Assert.That(d.LerpSpeedMin, Is.EqualTo(0.01f));
        Assert.That(d.LerpSpeedMax, Is.EqualTo(0.01f));
        Assert.That(d.LerpDelayDistanceMin, Is.EqualTo(500f));
        Assert.That(d.LerpDelayDistanceMax, Is.EqualTo(3000f));
        Assert.That(d.ZoomOut, Is.EqualTo(2000f));                // the file's "zoomout" is not the read "zoomOut"
        Assert.That(d.Distance, Is.EqualTo(f.Camera.Distance));   // not in the file: the field's camera
    }

    [Test]
    [GameData]
    public void OnlyZakumsFieldHasABossTargetCamera()
    {
        var packs = new PackSet(DataSets.Dir());
        var withFile = new SortedSet<int>();
        var boss = new SortedSet<int>();
        foreach (var fd in FieldData.Document(packs).Root.Elements("fieldData"))
        {
            var f = FieldData.FindById(packs, (int)fd.Attribute("id"));
            if (f == null || !f.Camera.UseFileSetting) continue;
            withFile.Add(f.Id);
            if (BossTargetCameraData.Load(packs, f) != null) boss.Add(f.Id);
        }
        TestContext.WriteLine($"{DataSets.Var}: useFileSetting {string.Join(", ", withFile)}; boss target {string.Join(", ", boss)}");
        Assert.That(boss, Is.EqualTo(new[] { 2000207 }));
    }

    /// <summary>Every camera/map file: each defaultCamera attribute but type reads as a plain number (so the float read
    /// needs no partial-number rule), and the bosstarget files are 02000207 and 99999906 (whose field leaves useFileSetting
    /// off, so only 2000207 runs the mode).</summary>
    [Test]
    [GameData]
    public void EveryMapCameraFileReads()
    {
        var packs = new PackSet(DataSets.Dir());
        var bossFiles = new List<string>();
        int files = 0;
        foreach (var entry in packs.List("Xml").Where(n => n.StartsWith("camera/map/") && n.EndsWith(".xml")).OrderBy(n => n, StringComparer.Ordinal))
        {
            files++;
            var root = Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", entry))?.Root;
            Assert.That(root?.Name.LocalName, Is.EqualTo("ms2"), entry);
            var def = root!.Element("defaultCamera");
            if (def == null) continue;
            foreach (var a in def.Attributes())
                if (a.Name.LocalName != "type")
                    Assert.That(float.TryParse(a.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out _), Is.True, entry + " " + a.Name);
            if (((string)def.Attribute("type"))?.ToLowerInvariant() == "bosstarget") bossFiles.Add(entry);
        }
        Assert.That(files, Is.EqualTo(3));
        Assert.That(bossFiles, Is.EqualTo(new[] { "camera/map/02000207.xml", "camera/map/99999906.xml" }));
    }
}
