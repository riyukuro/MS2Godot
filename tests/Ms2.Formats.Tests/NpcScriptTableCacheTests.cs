using Ms2.Formats.Cache;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The npc script table read from its per-install cache file is the parsed one: every npc's scripts, the monologues and the
/// script texts equal, the setup step writes the file once, and the check mode rebuilds and finds no difference.
/// </summary>
[NonParallelizable]   // sets process-wide hooks and the cache mode the product reads
[DataFixture]
public class NpcScriptTableCacheTests
{
    [Test, GameData]
    public void CachedTableEqualsTheParsedOne()
    {
        var data = DataSets.Dir();
        using var parsedPacks = new PackSet(data);
        using var cachedPacks = new PackSet(data);
        var dir = Path.Combine(Path.GetTempPath(), "ms2-npcscripts-" + Guid.NewGuid().ToString("N"));
        var store = new CacheStore(dir);
        var all = new List<CacheStore.Outcome>();
        List<CacheStore.Outcome> Mine() => all.Where(o => o.Piece == "npcscripts").ToList();
        var (of, logged) = (CacheStore.Of, CacheStore.Logged);
        var mode = Environment.GetEnvironmentVariable("MS2_UICACHE");
        try
        {
            Environment.SetEnvironmentVariable("MS2_UICACHE", null);
            var parsed = new NpcScriptTable(parsedPacks, new GameStrings(parsedPacks, "en"), e => FeatureElements.IsAvailable(parsedPacks, e));
            CacheStore.Of = p => p == cachedPacks ? store : null;
            CacheStore.Logged = all.Add;
            Assert.That(NpcScriptTable.BuildCache(cachedPacks, "en", store), Is.True);
            Assert.That(NpcScriptTable.BuildCache(cachedPacks, "en", store), Is.False, "built once");
            var cached = NpcScriptTable.Load(cachedPacks, "en");
            var outcomes = Mine();
            Assert.That(outcomes.Select(o => o.Source), Is.EqualTo(new[] { "cache" }));
            TestContext.WriteLine($"{DataSets.Var}: {cached.Count} npcs, {cached.StringCount} texts, cache file {outcomes[0].Bytes / 1048576.0:F1} MB, read {outcomes[0].ReadMs:F0} ms");

            Assert.That(cached.Count, Is.EqualTo(parsed.Count).And.GreaterThan(100));
            Assert.That(cached.StringCount, Is.EqualTo(parsed.StringCount).And.GreaterThan(1000));
            Assert.That(Snapshot.Diff(parsed.AllNpcs().OrderBy(n => n.Id).ToList(), cached.AllNpcs().OrderBy(n => n.Id).ToList()), Is.Null);
            foreach (var n in parsed.AllNpcs())
            {
                Assert.That(Snapshot.Diff(parsed.Monologues(n.Id)?.ToList() ?? new(), cached.Monologues(n.Id)?.ToList() ?? new()), Is.Null, $"npc {n.Id} monologues");
                Assert.That(cached.NpcDisplayName(n.Id), Is.EqualTo(parsed.NpcDisplayName(n.Id)), $"npc {n.Id} title");
            }
            Assert.That(cached.ScriptTexts, Is.EqualTo(parsed.ScriptTexts));

            all.Clear();
            Environment.SetEnvironmentVariable("MS2_UICACHE", "check");
            var checkedTable = NpcScriptTable.Load(cachedPacks, "en");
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
