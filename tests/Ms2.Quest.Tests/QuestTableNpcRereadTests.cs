using System.Linq;
using System.Runtime.CompilerServices;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Quest.Tests;

/// <summary>
/// The quest table's Bold words take each npc's friendly value (npcdata.cpp:1449). On GMS2 data the npc rows are the npc/ folder's
/// files, which PerFileTable.Rows holds weakly: the field load reads them for the npc table, and its collection under the loading
/// cover frees the folded document. A quest table built in play (a quest-cache miss) must take the values from the npc table the
/// game holds, not read the folder again (3.1 s). Runs alone: it counts the process-wide rereads.
/// </summary>
[DataFixture]
[NonParallelizable]
public class QuestTableNpcRereadTests
{
    /// <summary>The field load's npc table prefetch (FieldContents.Npcs: NpcTable.For in the string language), in its own frame so
    /// nothing of the read stays reachable from the test's locals.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void LoadTheField(PackSet packs) => Assert.That(NpcTable.For(packs, "en").Rows.Any(), Is.True);

    static void FullCollection()
    {
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true, true);
    }

    [Test]
    [GameData]
    [DataCase("MS2_DATA", "KR")]
    [DataCase("MS2_GMS2_DATA", "NA")]
    public void AQuestTableBuiltAfterTheLoadCollectionReadsNoFolderAgain(string set, string locale)
    {
        using var packs = new PackSet(DataSets.Dir());
        LoadTheField(packs);
        FullCollection();
        int before = PerFileTable.Rereads;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var t = QuestTable.Load(packs, new[] { "en" }, locale, _ => true);
        TestContext.Out.WriteLine($"{set}: quest table built in {watch.ElapsedMilliseconds} ms after the collection, {PerFileTable.Rereads - before} folder rereads");
        Assert.That(t.Quests.Any(), Is.True, "the quests loaded");
        Assert.That(PerFileTable.Rereads, Is.EqualTo(before), "a per-file folder was read again after the collection");
    }

    /// <summary>
    /// Every GMS2 npc file: the friendly value the npc table holds is the one the Bold words read from the file's picked environment
    /// (the GMS2 exe's npc reader @0x1403fd8a0 reads friendly from the environment's &lt;basic&gt;, 0x1403fde2c), so taking it from the
    /// table changes no Bold word.
    /// </summary>
    [Test]
    [GameData("gms2")]
    public void TheNpcTableHoldsTheFriendlyValueOfEveryNpcFile()
    {
        using var packs = new PackSet(DataSets.Dir());
        var rows = PerFileTable.Rows(packs, "npc/", "npc");
        Assert.That(rows, Is.Not.Null, "GMS2 has npc/<id>.xml files");
        var table = NpcTable.For(packs, "en");
        Assert.That(NpcTable.Held(packs), Is.SameAs(table), "the held table is the one For built");
        int files = 0, missing = 0, differ = 0;
        var examples = new List<string>();
        foreach (var n in rows.Root.Elements("npc"))
        {
            files++;
            long id = long.Parse((string)n.Attribute("id"));
            var env = n.Element("environment");
            int friendly = FieldMissions.Int((string)(env?.Element("basic")?.Attribute("friendly") ?? env?.Attribute("friendly")));
            var row = id <= int.MaxValue ? table.Find((int)id) : null;
            if (row == null) { missing++; if (examples.Count < 5) examples.Add($"{id}: no row"); }
            else if (row.Friendly != friendly) { differ++; if (examples.Count < 5) examples.Add($"{id}: file {friendly}, table {row.Friendly}"); }
        }
        TestContext.Out.WriteLine($"{files} npc files, {missing} without a table row, {differ} with another friendly value");
        Assert.That(files, Is.GreaterThan(10000));
        Assert.That(missing + differ, Is.Zero, string.Join("; ", examples));
    }

    [Test]
    [GameData]
    public void NoTableIsHeldBeforeOneIsAskedFor()
    {
        using var packs = new PackSet(DataSets.Dir());
        Assert.That(NpcTable.Held(packs), Is.Null);
    }
}
