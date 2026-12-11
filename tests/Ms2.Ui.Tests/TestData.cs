using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;

namespace Ms2.Ui.Tests;

/// <summary>
/// One pack set per data folder for the whole run, as the game keeps them (PackSet.Shared), so the per-pack-set caches (archive
/// indexes, tables keyed by pack set) are built once. Movies: one source per pack set for the whole run keeps the shared library
/// movies (the ones others import) with their code and layouts, and each fixture gets a source of its own over it
/// (<see cref="MovieSource.Scoped"/>) that keeps the movies the fixture opens and goes when the fixture ends. With a whole
/// source per fixture the suite held ~90 copies of the library layouts and fonts and peaked near 12 GB; with one run-long
/// source for everything it kept every movie the suite opened (~1.5 GB per data set by the middle of the run) and ran into
/// the heap limit. For fixtures that keep their pack set for the run; a test that disposes its pack set or needs fresh caches
/// opens its own.
/// </summary>
static class TestData
{
    static readonly ConcurrentDictionary<string, Lazy<PackSet>> packs = new(StringComparer.Ordinal);
    static readonly ConditionalWeakTable<PackSet, MovieSource> movies = new();
    static readonly ConcurrentDictionary<(ITest Fixture, PackSet Packs), MovieSource> fixtureMovies = new();

    static TestData() => DataFixtureAttribute.Ended += f =>   // parallel-ok: subscribed once by the static constructor; the handler only touches a ConcurrentDictionary
    {
        foreach (var k in fixtureMovies.Keys)
            if (k.Fixture == f) fixtureMovies.TryRemove(k, out _);
    };

    public static PackSet Packs(string dataDir) => packs.GetOrAdd(dataDir, d => new Lazy<PackSet>(() => new PackSet(d))).Value;

    /// <summary>The calling fixture's movie source over <paramref name="p"/>: the same one for every call from that fixture,
    /// gone when it ends; the libraries come from the run-long source of the pack set.</summary>
    public static MovieSource Movies(PackSet p)
    {
        var run = Run(p);
        return Fixture() is { } f ? fixtureMovies.GetOrAdd((f, p), _ => run.Scoped()) : run.Scoped();
    }

    static MovieSource Run(PackSet p) => movies.GetValue(p,
        k => new MovieSource(n => k.FindByFileName("Resource/Gfx", n + ".gfx") is { } e ? k.Read("Resource/Gfx", e) : null));

    // the fixture of the running test or setup; null outside one (a test case source being built)
    static ITest Fixture()
    {
        for (ITest t = TestExecutionContext.CurrentContext?.CurrentTest; t != null; t = t.Parent)
            if (t is TestFixture) return t;
        return null;
    }

    /// <summary>
    /// A source for one movie of a sweep over every movie: the movie itself, its code and layouts go with the source; the movies it
    /// imports (the shared libraries) come from the pack set's run-long source.
    /// </summary>
    public static MovieSource SweepSource(PackSet p, string movie) => Run(p).Scoped();
}
