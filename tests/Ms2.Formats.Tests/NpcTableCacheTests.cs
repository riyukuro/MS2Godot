using Ms2.Formats.Cache;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The npc table read from its per-install cache file is the parsed one: every row field equal (<see cref="Snapshot.Diff{T}"/>
/// over the whole table), the setup step writes the file once, and the check mode rebuilds and finds no difference.
/// </summary>
[NonParallelizable]   // sets process-wide hooks and the cache mode the product reads
[DataFixture]
public class NpcTableCacheTests
{
    [Test, GameData]
    public void CachedTableEqualsTheParsedOne()
    {
        var data = DataSets.Dir();
        using var parsedPacks = new PackSet(data);
        using var cachedPacks = new PackSet(data);
        using var checkPacks = new PackSet(data);
        var dir = Path.Combine(Path.GetTempPath(), "ms2-npctable-" + Guid.NewGuid().ToString("N"));
        var store = new CacheStore(dir);
        var all = new List<CacheStore.Outcome>();
        // the GMS2 parse reads its npc/ files through the store too (PerFileTable): only the table's own piece counts here
        List<CacheStore.Outcome> Mine() => all.Where(o => o.Piece == "npctable").ToList();
        var (of, logged) = (CacheStore.Of, CacheStore.Logged);
        var mode = Environment.GetEnvironmentVariable("MS2_UICACHE");
        try
        {
            Environment.SetEnvironmentVariable("MS2_UICACHE", null);
            var parsed = new NpcTable(parsedPacks, "en");      // no store: the parse
            CacheStore.Of = p => p == cachedPacks || p == checkPacks ? store : null;
            CacheStore.Logged = all.Add;
            Assert.That(NpcTable.BuildCache(cachedPacks, "en", store), Is.True);
            Assert.That(NpcTable.BuildCache(cachedPacks, "en", store), Is.False, "built once");
            var cached = NpcTable.For(cachedPacks, "en");
            var outcomes = Mine();
            Assert.That(outcomes.Select(o => o.Source), Is.EqualTo(new[] { "cache" }));
            Assert.That(cached.Count, Is.EqualTo(parsed.Count).And.GreaterThan(1000));
            Assert.That(Snapshot.Diff(parsed, cached), Is.Null);
            TestContext.WriteLine($"{DataSets.Var}: {cached.Count} rows, cache file {outcomes[0].Bytes / 1048576.0:F1} MB, read {outcomes[0].ReadMs:F0} ms");

            all.Clear();
            Environment.SetEnvironmentVariable("MS2_UICACHE", "check");
            var checkedTable = NpcTable.For(checkPacks, "en");
            outcomes = Mine();
            Assert.That(outcomes.Single().Source, Is.EqualTo("check"));
            Assert.That(outcomes.Single().Diff, Is.Null, "check mode: the rebuilt table differs from the file");
            Assert.That(checkedTable.Count, Is.EqualTo(parsed.Count));
        }
        finally
        {
            Environment.SetEnvironmentVariable("MS2_UICACHE", mode);
            (CacheStore.Of, CacheStore.Logged) = (of, logged);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
