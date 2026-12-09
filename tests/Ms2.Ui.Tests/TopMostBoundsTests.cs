using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Player.GetTopMostEntity, the walk every mouse move makes in every movie view above the one under the pointer, skips a
/// container whose kept bounds do not hold the point. Its answers must be the full walk's (the reference, skips off) on every
/// movie of Resource/Gfx at every point of a 16 px grid, for mouse targets and for every object, while the movies play; and
/// a walk over the large dialogs must enter far fewer objects than the full walk.
/// </summary>
[DataFixture]
public class TopMostBoundsTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();

    static void Packs()
    {
        if (packs != null) return;
        packs = TestData.Packs(DataSets.Dir());
    }

    static Player Open(string key)
    {
        try
        {
            var (_, p) = TestData.SweepSource(packs, key).Open(key, r => r.Budget = 20_000_000);
            p.StageW = 1280; p.StageH = 720;
            if (!p.Start()) return null;
            for (int i = 0; i < 10; i++) p.Tick();
            return p;
        }
        catch (Exception) { return null; }
    }

    const int Step = 16, W = 1280 / Step, H = 720 / Step;

    /// <summary>The walk's answer at every grid point, and the objects it entered.</summary>
    static (AsInteractiveObject[] Found, long Visits) Grid(Player p, bool testAll, bool skips)
    {
        Player.HitBoundsOff = !skips;
        long before = Player.TopMostVisits;
        try
        {
            var r = new AsInteractiveObject[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++) r[y * W + x] = p.GetTopMostEntity(x * Step + 0.5, y * Step + 0.5, testAll, null);
            return (r, Player.TopMostVisits - before);
        }
        finally { Player.HitBoundsOff = false; }
    }

    static IEnumerable<string> Movies() =>
        packs.List("Resource/Gfx").Where(n => n.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase))
             .Select(n => Path.GetFileNameWithoutExtension(n)).Distinct(StringComparer.OrdinalIgnoreCase);

    [Test]
    [GameData]
    public void EveryMovieFindsWhatTheFullWalkFinds()
    {
        Packs();
        int movies = 0, failed = 0, found = 0;
        long full = 0, skipped = 0;
        foreach (var key in Movies())
        {
            var p = Open(key);
            if (p == null) { failed++; continue; }
            for (int frame = 0; frame < 3; frame++)
            {
                foreach (var testAll in new[] { false, true })
                {
                    var (reference, vr) = Grid(p, testAll, false);
                    var (walked, vw) = Grid(p, testAll, true);
                    for (int i = 0; i < reference.Length; i++)
                        if (!ReferenceEquals(walked[i], reference[i]))
                            Assert.Fail($"{key} frame {frame} testAll {testAll}: ({i % W * Step + 0.5}, {i / W * Step + 0.5}) " +
                                        $"{walked[i]?.DefaultString()} vs {reference[i]?.DefaultString()}");
                    full += vr; skipped += vw;
                    found += reference.Count(o => o != null);
                }
                p.Tick();
            }
            movies++;
        }
        TestContext.WriteLine($"movies {movies} (not started {failed}), points with a result {found}, objects entered {skipped} vs {full} without skips");
        Assert.That(movies, Is.GreaterThan(100));
        Assert.That(found, Is.GreaterThan(0));
    }

    /// <summary>The dialogs whose walks cost the most per mouse move in the game: the walks enter at most half of
    /// the objects the full walk enters, summed over the grid.</summary>
    [Test]
    [GameData]
    public void WalksOverTheLargeDialogsEnterOnlyWhatHoldsThePoint()
    {
        Packs();
        int movies = 0;
        foreach (var key in new[] { "uiskillbooktreedialog", "uiinventorydialog", "uimyinfodialog", "uimainplayerinfo", "uigamemenudialog" })
        {
            var p = Open(key);
            if (p == null) continue;
            var (_, full) = Grid(p, false, false);
            var (_, walked) = Grid(p, false, true);
            TestContext.WriteLine($"{key}: objects entered {walked} vs {full} without skips");
            Assert.That(walked * 2, Is.LessThanOrEqualTo(full), key);
            movies++;
        }
        Assert.That(movies, Is.GreaterThanOrEqualTo(4));
    }
}
