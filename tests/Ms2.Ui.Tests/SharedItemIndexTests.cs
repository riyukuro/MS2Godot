using System.Runtime.CompilerServices;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The list of the per-item files (GMS2: one file per item, 37,000 of them) is made once for all tables that look an item up.</summary>
[DataFixture]
[NonParallelizable]          // one measures what the process holds
public class SharedItemIndexTests
{
    /// <summary>The shared list names the same files as the archive's names do, in their order.</summary>
    [Test, GameData]
    public void TheSharedListHoldsEveryItemFile()
    {
        using var packs = new PackSet(DataSets.Dir());
        var want = ItemDataTable.PerItemIndex(packs.List("Xml"));
        var got = PerItemFiles.Of(packs);
        Assert.That(got.Select(e => ((int)e.Key, e.Value)), Is.EqualTo(want.Select(e => (e.Key, e.Value))));
        Assert.That(got.ContainsKey(-1) || got.ContainsKey(int.MaxValue), Is.False);
        Assert.That(PerItemFiles.Of(packs), Is.SameAs(got));
    }

    const int None = int.MaxValue;      // no item has the number

    /// <summary>The item, model and furnishing tables together hold a few bytes a file; each had a list with the names of its own, 6.1 MB in all.</summary>
    [Test, GameData("gms2")]
    public void TheItemTablesHoldOneList()
    {
        using var packs = new PackSet(DataSets.Dir());
        int files = ItemDataTable.PerItemIndex(packs.List("Xml")).Count;
        if (files == 0) Assert.Ignore("not one file per item in this data");
        var (items, rows, housing) = (new ItemDataTable(packs), new ItemFiles(packs), new HousingTable(packs));
        rows.HasDataFile(None);
        long before = Held();
        Ask();
        long held = Held() - before;
        TestContext.Out.WriteLine($"{files} files, {held / 1048576.0:f2} MB held");
        Assert.That((double)held / files, Is.LessThan(40), "bytes a file");
        GC.KeepAlive((items, rows, housing));

        [MethodImpl(MethodImplOptions.NoInlining)]
        void Ask() => Assert.That((items.Get(None)?.StandIn ?? true, rows.ItemRow(None).Exists, housing.Get(None) == null), Is.EqualTo((true, false, true)), "no item has the number");
        static long Held() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); return GC.GetTotalMemory(true); }
    }
}
