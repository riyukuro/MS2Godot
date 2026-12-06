using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// PerFileTable.Rows shares a folder's document while a reader holds it and holds it weakly after: its readers keep their own
/// tables, so a collection frees it (GMS2's npc and quest documents were held for the whole process), and a reader after that
/// reads the same rows again. A folder the data lacks stays absent. Runs alone: it counts the process-wide rereads, which a
/// fixture beside it reading a freed folder of a shared pack set would add to.
/// </summary>
[DataFixture]
[NonParallelizable]
public class PerFileTableWeakTests
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    static (WeakReference<XDocument> Doc, string Text) FirstRead(PackSet packs)
    {
        var a = PerFileTable.Rows(packs, "map/", "fieldData");
        Assert.That(a, Is.Not.Null, "GMS2 has map/<id>.xml files");
        Assert.That(PerFileTable.Rows(packs, "map/", "fieldData"), Is.SameAs(a), "a held document is shared");
        return (new WeakReference<XDocument>(a), a.ToString(SaveOptions.DisableFormatting));
    }

    [Test]
    [GameData("gms2")]
    public void ADocumentNoReaderHoldsIsFreedAndReadAgain()
    {
        using var packs = new PackSet(DataSets.Dir());
        var (weak, text) = FirstRead(packs);
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        Assert.That(weak.TryGetTarget(out _), Is.False, "the document outlived its readers");
        int before = PerFileTable.Rereads;
        var again = PerFileTable.Rows(packs, "map/", "fieldData");
        Assert.That(again.ToString(SaveOptions.DisableFormatting), Is.EqualTo(text), "the rows read again");
        Assert.That(PerFileTable.Rereads, Is.EqualTo(before + 1));
    }

    [Test]
    [GameData]
    public void AFolderTheDataLacksStaysAbsent()
    {
        using var packs = new PackSet(DataSets.Dir());
        int before = PerFileTable.Rereads;
        Assert.That(PerFileTable.Rows(packs, "nosuchfolder/", "row"), Is.Null, "no data set has that folder");
        Assert.That(PerFileTable.Rows(packs, "nosuchfolder/", "row"), Is.Null);
        Assert.That(PerFileTable.Rereads, Is.EqualTo(before));
    }
}
