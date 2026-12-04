using System.Runtime.CompilerServices;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// A pack cache keeps one value per pack set for as long as the pack set lives, as the ConditionalWeakTable keyed on the pack set
/// did: the same value for every call, a separate one per pack set and per cache, the first of two racing creates kept, and the
/// value collected with its pack set even when it refers back to it. The pack set holds it strongly, so the background GC marks it
/// with the rest of the heap instead of through a dependent handle in its final pause.
/// </summary>
public class PackCacheTests
{
    sealed class Box { public PackSet Pack; public int N; }

    static string NewDataDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ms2-packcache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Resource"));
        return dir;
    }

    [Test]
    public void OneValuePerPackSetAndCache()
    {
        var dir = NewDataDir();
        try
        {
            using PackSet a = new(dir), b = new(dir);
            var cache = new PackCache<Box>();
            var other = new PackCache<Box>();
            int made = 0;
            var va = cache.GetValue(a, p => new Box { Pack = p, N = ++made });
            Assert.That(cache.GetValue(a, p => new Box { Pack = p, N = ++made }), Is.SameAs(va));
            Assert.That(made, Is.EqualTo(1));
            var vb = cache.GetValue(b, p => new Box { Pack = p, N = ++made });
            Assert.That(vb, Is.Not.SameAs(va));
            Assert.That(vb.Pack, Is.SameAs(b));
            Assert.That(other.TryGetValue(a, out _), Is.False);
            Assert.That(other.GetOrCreateValue(a), Is.Not.SameAs(va));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Test]
    public void AddTryAddAndAddOrUpdate()
    {
        var dir = NewDataDir();
        try
        {
            using PackSet a = new(dir);
            var cache = new PackCache<Box>();
            Box first = new() { N = 1 }, second = new() { N = 2 };
            Assert.That(cache.TryAdd(a, first), Is.True);
            Assert.That(cache.TryAdd(a, second), Is.False);
            Assert.Throws<ArgumentException>(() => cache.Add(a, second));
            Assert.That(cache.TryGetValue(a, out var got) && got == first, Is.True);
            cache.AddOrUpdate(a, second);
            Assert.That(cache.GetValue(a, _ => throw new InvalidOperationException()), Is.SameAs(second));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Test]
    public void RacingCreatesKeepTheFirstValue()
    {
        var dir = NewDataDir();
        try
        {
            using PackSet a = new(dir);
            var cache = new PackCache<Box>();
            using var go = new ManualResetEventSlim();
            var tasks = Enumerable.Range(0, 8).Select(i => Task.Run(() => { go.Wait(); return cache.GetValue(a, p => new Box { Pack = p, N = i }); })).ToArray();
            go.Set();
            Task.WaitAll(tasks);
            Assert.That(tasks.Select(t => t.Result).Distinct().Count(), Is.EqualTo(1));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Test]
    public void TheValueDiesWithItsPackSet()
    {
        var dir = NewDataDir();
        try
        {
            var cache = new PackCache<Box>();
            var (pack, value) = Make(cache, dir);
            for (int i = 0; i < 5 && (pack.IsAlive || value.IsAlive); i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
            Assert.That(pack.IsAlive, Is.False, "the cache must not keep its pack set alive");
            Assert.That(value.IsAlive, Is.False, "the value must be collected with its pack set, also when it refers back to it");
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>
    /// No weak table keyed on a pack set is left in src/ or game/: each of its entries is a dependent handle whose value the
    /// background GC marks in its final pause, so a per-pack-set cache is a <see cref="PackCache{T}"/>.
    /// </summary>
    [Test]
    public void NoWeakTableIsKeyedOnAPackSet()
    {
        string root = null;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null && root == null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "Ms2.Formats")) && File.Exists(Path.Combine(d.FullName, "game", "project.godot")))
                root = d.FullName;
        if (root == null) Assert.Ignore("source tree not found");
        var weakOnPack = new System.Text.RegularExpressions.Regex(@"ConditionalWeakTable\s*<\s*(Ms2\.Formats\.Pack\.)?PackSet\s*,");
        var found = new List<string>();
        foreach (var top in new[] { "src", "game" })
            foreach (var path in Directory.EnumerateFiles(Path.Combine(root, top), "*.cs", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
                if (rel.Contains("/.godot/") || rel.Contains("/obj/") || rel.Contains("/bin/")) continue;
                var text = File.ReadAllText(path);
                foreach (System.Text.RegularExpressions.Match m in weakOnPack.Matches(text))
                    found.Add(rel + ":" + (text[..m.Index].Count(c => c == '\n') + 1));
            }
        Assert.That(found, Is.Empty, "per-pack-set caches go through PackCache<T>");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static (WeakReference pack, WeakReference value) Make(PackCache<Box> cache, string dir)
    {
        var p = new PackSet(dir);
        var v = cache.GetValue(p, x => new Box { Pack = x });
        return (new WeakReference(p), new WeakReference(v));
    }
}
