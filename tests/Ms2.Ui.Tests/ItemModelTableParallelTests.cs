using System.Collections.Concurrent;
using System.Diagnostics;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// ItemModelTable fills its per-file (KMS) and per-preset (GMS2) caches on first lookup, and GameTables.Shared hands one table
/// to every fixture of a data set, which run side by side. Lookups from several threads at once must neither throw
/// ("Operations that change non-concurrent collections must have exclusive-access") nor answer differently from one thread.
/// </summary>
[DataFixture]
public class ItemModelTableParallelTests
{
    const int Threads = 8;

    /// <summary>Rounds of new table, <see cref="Threads"/> threads started together, each reading every preset (odd threads in
    /// reverse so different files fill at the same time), until a round goes wrong or the time is spent.</summary>
    [Test]
    [GameData]
    public void LookupsFromManyThreadsAnswerAsOneThreadDoes()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var items = new ItemDataTable(packs);
        var presets = ItemFunctionSweepTests.ItemIds(packs).Where((_, i) => i % 5 == 0)
            .Select(id => items.Get(id)?.ItemPreset ?? 0).Where(p => p != 0).Distinct().ToArray();
        Assert.That(presets, Has.Length.GreaterThan(100), "the preset sample");

        static string Read(ItemModelTable t, int[] order) =>
            string.Join(",", order.Select(p => $"{p}:{t.Get(p)?.SlotTypes.Count}:{t.GetAssets(p).Count}"));
        var forward = presets;
        var backward = presets.Reverse().ToArray();
        string expectedForward = Read(new ItemModelTable(packs), forward);
        string expectedBackward = Read(new ItemModelTable(packs), backward);

        int rounds = 0, wrong = 0;
        string first = null;
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < 3000 && wrong == 0)
        {
            rounds++;
            var table = new ItemModelTable(packs);
            var errors = new ConcurrentQueue<string>();
            using var start = new Barrier(Threads);
            var threads = Enumerable.Range(0, Threads).Select(i => new Thread(() =>
            {
                start.SignalAndWait();
                try
                {
                    bool even = i % 2 == 0;
                    if (Read(table, even ? forward : backward) != (even ? expectedForward : expectedBackward)) errors.Enqueue("a different answer");
                }
                catch (Exception e) { errors.Enqueue(e.GetType().Name + ": " + e.Message); }
            })).ToList();
            threads.ForEach(t => t.Start());
            threads.ForEach(t => t.Join());
            wrong = errors.Count;
            first = errors.FirstOrDefault();
        }
        TestContext.Out.WriteLine($"{rounds} rounds of {Threads} threads, {wrong} wrong");
        Assert.That(wrong, Is.Zero, $"after {rounds} rounds, {wrong} threads went wrong, first: {first}");
    }
}
