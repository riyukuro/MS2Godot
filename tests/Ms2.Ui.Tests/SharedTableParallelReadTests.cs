using System.Collections.Concurrent;
using Ms2.Formats.Pack;
using Ms2.Ui.Items;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The tables a GameTables holds are read on first use and then shared: by every window, by the field's worker-thread
/// prefetch and, in the tests, by every fixture of a data set (one <see cref="GameTables.Shared"/> per pack set). A table
/// first read by several threads at once must give each of them the whole table.
/// </summary>
[DataFixture]
public class SharedTableParallelReadTests
{
    const int Threads = 8, Rounds = 4;

    /// <summary>Each table's answer, from a new table each round, read by <see cref="Threads"/> threads that start
    /// together; every answer must be the one a single thread gets.</summary>
    static void SameFromEveryThread<T>(string name, Func<T> make, Func<T, int, string> read, List<string> bad)
    {
        string expected = read(make(), 0);
        for (int round = 0; round < Rounds; round++)
        {
            var table = make();
            var answers = new string[Threads];
            var errors = new ConcurrentQueue<string>();
            using var start = new Barrier(Threads);
            var threads = Enumerable.Range(0, Threads).Select(i => new Thread(() =>
            {
                start.SignalAndWait();
                try { answers[i] = read(table, i); }
                catch (Exception e) { errors.Enqueue(e.GetType().Name + ": " + e.Message); }
            })).ToList();
            threads.ForEach(t => t.Start());
            threads.ForEach(t => t.Join());
            foreach (var e in errors) bad.Add($"{name} round {round}: {e}");
            for (int i = 0; i < Threads; i++)
                if (answers[i] != null && answers[i] != expected)
                    bad.Add($"{name} round {round} thread {i}: {answers[i]} for {expected}");
        }
    }

    [Test]
    [GameData]
    public void ATableFirstReadByManyThreadsGivesEachTheWholeTable()
    {
        var packs = TestData.Packs(DataSets.Dir());
        // item ids over every item file; odd threads read them in reverse, so different files are read at the same time
        var ids = ItemFunctionSweepTests.ItemIds(packs).Where((_, i) => i % 97 == 0).ToArray();
        Assert.That(ids, Has.Length.GreaterThan(100), "the item sample");
        var bad = new List<string>();
        SameFromEveryThread("gacha boxes", () => new GachaBoxTable(packs), (t, _) => $"{t.ShopIds().Count()}/{t.ShopIds().Sum()}", bad);
        SameFromEveryThread("individual drops", () => new IndividualDropTable(packs), (t, _) => t.BoxIds.Count().ToString(), bad);
        SameFromEveryThread("pets", () => new PetDataTable(packs), (t, _) => t.Ids.Count().ToString(), bad);
        SameFromEveryThread("lapenshards", () => new LapenshardTable(packs), (t, _) => t.ItemIds().Count().ToString(), bad);
        SameFromEveryThread("couple emotions", () => new CoupleEmotionTable(packs), (t, _) => $"{t.Rows.Count}/{t.InvalidCount}", bad);
        SameFromEveryThread("mastery recipes", () => new MasteryRecipeTable(packs),
            (t, _) => string.Join(",", Enumerable.Range(0, 16).Select(k => t.Recipes(k).Count)), bad);
        SameFromEveryThread("item data", () => new ItemDataTable(packs),
            (t, i) => (i % 2 == 0 ? ids : ids.Reverse()).Count(id => t.Get(id) != null).ToString(), bad);
        // one line per table: how many reads went wrong, and the first of them
        Assert.That(bad, Is.Empty, string.Join("\n", bad.GroupBy(b => b[..b.IndexOf(" round", StringComparison.Ordinal)])
            .Select(g => $"{g.Key}: {g.Count()} wrong reads, first: {g.First()}")));
    }
}
