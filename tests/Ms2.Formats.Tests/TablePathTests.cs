using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>GetXmlPath("Table", file) as the client opens it: the locale folder in front of the file name first, then the plain path.</summary>
public class TablePathTests
{
    static Func<string, bool> Has(params string[] names) { var s = new HashSet<string>(names); return s.Contains; }

    [Test]
    public void TheNaFolderWinsWhenThePackHoldsOnlyThat()
    {
        Assert.That(TablePath.Resolve(Has("table/na/multicontrol.xml", "table/other.xml"), "multicontrol.xml"), Is.EqualTo("table/na/multicontrol.xml"));
    }

    [Test]
    public void TheNaFolderBeatsThePlainFile()
    {
        Assert.That(TablePath.Resolve(Has("table/na/smartpush.xml", "table/smartpush.xml"), "smartpush.xml"), Is.EqualTo("table/na/smartpush.xml"));
    }

    [Test]
    public void KmsDataKeepsItsKrFolderThenThePlainPath()
    {
        Assert.That(TablePath.Resolve(Has("table/kr/multicontrol.xml", "table/multicontrol.xml"), "MultiControl.xml"), Is.EqualTo("table/kr/multicontrol.xml"));
        Assert.That(TablePath.Resolve(Has("table/itemdata.xml"), "itemdata.xml"), Is.EqualTo("table/itemdata.xml"));
        Assert.That(TablePath.Resolve(Has("table/kr/a.xml"), "b.xml"), Is.Null);
    }

    /// <summary>CPackFile::Read of a file that is not a string file: on NA data the mode entry (locale folder + string folder)
    /// comes first, then the locale entry, then the plain one; KR data has no mode folder.</summary>
    [Test]
    public void TheNaModeFolderComesBeforeTheLocaleFolderAndThePlainEntry()
    {
        var has = Has("etc/statpoint.png", "etc/na/en/statpoint.png", "etc/na/de/statpoint.png", "storybook/1/na/01.png", "storybook/1/01.png", "etc/kr/en/a.png", "etc/a.png");
        Assert.That(TablePath.ResolveEntry(has, "etc/statpoint.png", "na", "en"), Is.EqualTo("etc/na/en/statpoint.png"));
        Assert.That(TablePath.ResolveEntry(has, "etc/statpoint.png", "na", "DE"), Is.EqualTo("etc/na/de/statpoint.png"));
        Assert.That(TablePath.ResolveEntry(has, "etc/statpoint.png", "na", "pt"), Is.EqualTo("etc/statpoint.png"));
        Assert.That(TablePath.ResolveEntry(has, "storybook/1/01.png", "na", "en"), Is.EqualTo("storybook/1/na/01.png"));
        Assert.That(TablePath.ResolveEntry(has, "etc/a.png", "kr", "en"), Is.EqualTo("etc/a.png"));
        Assert.That(TablePath.ResolveEntry(has, "etc/statpoint.png", "na"), Is.EqualTo("etc/statpoint.png"));
    }

    /// <summary>The port's image read: the pack read's entry, else the same file name in another folder, except for a story
    /// book page the data lacks, which stays without an image as in the client (book 39000002 page 1 is in no folder).</summary>
    [Test]
    public void AStoryBookPageTheDataLacksIsNotTakenFromAnotherFolder()
    {
        var has = Has("attendgift/01.png", "storybook/1/na/02.png", "minimap/a.dds");
        string ByName(string e) => e.EndsWith("01.png") ? "attendgift/01.png" : e.EndsWith("a.dds") ? "minimap/a.dds" : null;
        Assert.That(TablePath.ImageEntry(has, ByName, "storybook/39000002/01.png", "na", "en"), Is.Null);
        Assert.That(TablePath.ImageEntry(has, ByName, "StoryBook\\39000002\\01.png", "kr", "kr"), Is.Null);
        Assert.That(TablePath.ImageEntry(has, ByName, "storybook/1/02.png", "na", "en"), Is.EqualTo("storybook/1/na/02.png"));
        Assert.That(TablePath.ImageEntry(has, ByName, "map/a.dds", "kr", "kr"), Is.EqualTo("minimap/a.dds"));
        Assert.That(TablePath.ImageEntry(has, ByName, "", "kr", "kr"), Is.Null);
    }
}
