using System.Runtime.CompilerServices;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>What the tables every field keeps for the session hold, in heap bytes.</summary>
[DataFixture]
[NonParallelizable]          // measures what the process holds
public class FieldTablesHeldTests
{
    /// <summary>The flat models are found by the archive's own names; a dictionary of the 13,000 names took 3 MB.</summary>
    [Test, GameData]
    public void TheFlatLibraryKeepsNoNamesOfItsOwn()
    {
        using var packs = new PackSet(DataSets.Dir());
        Flats(packs);
        var (lib, held) = Held(() => Flats(packs));
        TestContext.Out.WriteLine($"{held / 1048576.0:f2} MB held");
        Assert.That(held, Is.LessThan(200_000));
        string entry = packs.List(XBlock.Archive).First(e => e.EndsWith(".flat", StringComparison.Ordinal)), name = Path.GetFileNameWithoutExtension(entry);
        Assert.That(lib.Get(name.ToUpperInvariant()), Is.Not.Null, "found ignoring case");
        Assert.That(new[] { lib.Get("flat/" + name), lib.Get("a\\" + name), lib.Get(name + ".flat"), lib.Get("") }, Is.All.Null, "a model is named by its file name alone");
    }

    /// <summary>The region spawn rows are plain values with their tag lists shared; objects with a list each took 2.7 MB.</summary>
    [Test, GameData]
    public void TheRegionSpawnsArePlainValues()
    {
        using var packs = new PackSet(DataSets.Dir());
        Spawns(packs);
        var (table, held) = Held(() => Spawns(packs));
        TestContext.Out.WriteLine($"{held / 1048576.0:f2} MB held");
        Assert.That(held, Is.LessThan(1_300_000));
        Assert.That((table.HasRegions(int.MinValue), table.HasRegions(int.MaxValue), table.Find(int.MaxValue, 1)), Is.EqualTo((false, false, (RegionSpawnTable.Region)null)));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static FlatLibrary Flats(PackSet packs) { var lib = new FlatLibrary(packs); lib.Get("no such model"); return lib; }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static RegionSpawnTable Spawns(PackSet packs) => new(packs);

    [MethodImpl(MethodImplOptions.NoInlining)]
    static (T, long) Held<T>(Func<T> make)
    {
        long before = Live();
        var made = make();
        return (made, Live() - before);
    }

    static long Live() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); return GC.GetTotalMemory(true); }
}
