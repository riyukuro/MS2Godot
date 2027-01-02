using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The build palette's list is what FUN_140df2250 and the sort predicates say, without a file for each item of the game.</summary>
[DataFixture]
public class CubePaletteListTests
{
    static CubePaletteContext Context(GameTables tables) => new()
    {
        Tables = tables, HasPc = () => true, InOwnersHouse = () => false, PcVip = () => 0, Field = () => new FieldData { Id = 1, IndoorMask = 2 },
        PlacedById = _ => 0, PlacedByIdAndOwner = (_, _) => 0, PlacedByUid = _ => 0,
    };

    static CubePaletteFilter Furnishings(int sort) => new() { Category = 1, Box = 100, SortType = sort };

    /// <summary>What the price table does not sell has no price in its row, so leaving it out before its files are read loses nothing.</summary>
    [Test, GameData]
    public void AnItemThatIsLeftOutHasNoPrice()
    {
        var tables = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");
        int at = 0, asked = 0;
        foreach (int id in tables.ItemNameIds())
        {
            if (at++ % 40 != 0 || tables.Housing.Get(id) is not { } row) continue;
            asked++;
            Assert.That(tables.Housing.IsSold(id), Is.EqualTo(row.HasPrice), id.ToString());
        }
        Assert.That(asked, Is.GreaterThan(50));
    }

    /// <summary>Every order holds from row to row, the rows are numbered from 1, and a row is found by its number.</summary>
    [Test, GameData]
    public void EachOrderHoldsFromRowToRow([Values(1, 2, 3, 4, 5)] int sort)
    {
        var holder = new CubeHolder(Context(GameTables.Shared(TestData.Packs(DataSets.Dir()), "en")));
        holder.LoadCubes(Furnishings(sort));
        Assert.That(holder.Cubes, Has.Count.GreaterThan(1000));
        for (int i = 0; i < holder.Cubes.Count; i++)
        {
            Assert.That(holder.Cubes[i].Index, Is.EqualTo(i + 1));
            if (i > 0) Assert.That(CubePalette.Before(sort, holder.Cubes[i], holder.Cubes[i - 1]), Is.False, $"row {i + 1}");
        }
        Assert.That((holder.FindByIndex(0), holder.FindByIndex(holder.Cubes.Count + 1), holder.FindByIndex(7)), Is.EqualTo(((UgcCube)null, (UgcCube)null, holder.Cubes[6])));
    }

    /// <summary>The global version finds the tags by their names (HasCommonCategory): what a category finds by its number is there, and what
    /// has a tag whose name holds the category's.</summary>
    [Test, GameData]
    public void ACategoryFindsItsTags()
    {
        var tables = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");
        var all = new CubePalette(Context(tables)).Load(Furnishings(5));
        int others = 0;
        foreach (var tab in tables.CubeCategories.GetTabs(1)[0].Children)
        {
            if (tab.Category == 0) continue;
            string name = tables.UgcCubeCategoryName(tab.Category);
            bool Has(UgcCube c) => c.HasCategoryTag(tab.Category)
                || tables.Global && c.CategoryTags.Any(t => tables.UgcCubeCategoryName(t).Contains(name, StringComparison.Ordinal));
            var filter = Furnishings(5);
            filter.Tag = tab.Category;
            var found = new CubePalette(Context(tables)).Load(filter);
            Assert.That(found.Select(c => c.ItemId), Is.EqualTo(all.Where(Has).Select(c => c.ItemId)), name);
            others += found.Count(c => !c.HasCategoryTag(tab.Category));
        }
        TestContext.Out.WriteLine($"{others} by the name alone");
        if (!tables.Global) Assert.That(others, Is.Zero);
    }

    /// <summary>In the owner's house the pieces of the field's tabs are left out; the global version knows them by the names of their tags
    /// (IsOutsideTabs).</summary>
    [Test, GameData]
    public void TheFieldsPiecesStayOutOfTheHouse()
    {
        var tables = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");
        var all = new CubePalette(Context(tables)).Load(Furnishings(5));
        var filter = Furnishings(5);
        filter.IncludeTagged = false;
        var inside = new CubePalette(Context(tables)).Load(filter).Select(c => c.ItemId).ToHashSet();
        string[] tabs = tables.CubeCategories.FieldTabs.Select(tables.UgcCubeCategoryName).ToArray();
        int byName = 0;
        foreach (var c in all)
        {
            bool number = tables.CubeCategories.HasAnyField(c.CategoryTags);
            bool field = number || tables.Global && c.CategoryTags.Any(t => tables.UgcCubeCategoryName(t) is { Length: > 0 } name && tabs.Any(b => b.Contains(name, StringComparison.Ordinal)));
            Assert.That(inside.Contains(c.ItemId), Is.EqualTo(!field), $"{c.ItemId} {c.Name}");
            if (field && !number) byName++;
        }
        TestContext.Out.WriteLine($"{all.Count} pieces, {inside.Count} in the house, {byName} left out by the name alone, {tabs.Length} tabs");
        Assert.That(inside, Is.Not.Empty);
    }

    /// <summary>The build mode makes a palette each time a lift was put down: it does not go through the items again.</summary>
    [Test, GameData]
    public void ASecondPaletteDoesNotGoThroughTheItemsAgain()
    {
        var tables = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");
        int listed = new CubePalette(Context(tables)).Load(Furnishings(5)).Count;
        int again = 0;
        long took = Alloc.Least(() => { again = new CubePalette(Context(tables)).Load(Furnishings(5)).Count; });
        TestContext.Out.WriteLine($"{again} rows, {took / 1024} KB");
        Assert.That(again, Is.EqualTo(listed));
        Assert.That(took, Is.LessThan(2_500_000));
    }

    /// <summary>The first palette of a session reads its tables in play: it holds no file whole and opens no item's file twice (it was 24 MB,
    /// and 130 MB where every item has a file of its own).</summary>
    [Test, GameData]
    public void TheFirstPaletteReadsLittle()
    {
        // Each window reads for the first time: packs and tables of its own, a second palette of the same ones finds their lists made.
        // The least of three counts: the large read buffers are kept weakly, so a full collection another test brings makes them anew (+14 MB).
        int listed = 0;
        long took = long.MaxValue;
        for (int i = 0; i < 3; i++)
        {
            using var packs = new PackSet(DataSets.Dir());
            var tables = new GameTables(packs, "en");
            long before = GC.GetAllocatedBytesForCurrentThread();    // alloc-window: a first read, see above
            listed = new CubePalette(Context(tables)).Load(Furnishings(5)).Count;
            took = Math.Min(took, GC.GetAllocatedBytesForCurrentThread() - before);    // alloc-window: as above
        }
        TestContext.Out.WriteLine($"{listed} rows, {took / 1024} KB");
        Assert.That(listed, Is.GreaterThan(1000));
        Assert.That(took, Is.LessThan(DataSets.Name == "gms2" ? 30_000_000 : 15_000_000));
    }

    /// <summary>The housing row an item's file gives along with its item is the one the file gives alone.</summary>
    [Test, GameData]
    public void ARowReadWithItsItemIsTheSame()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var (tables, alone) = (new GameTables(packs, "en"), new HousingTable(packs));
        int asked = 0;
        foreach (int id in tables.ItemNameIds().Where(alone.IsSold).Where((_, i) => i % 10 == 0))
        {
            tables.Housing.HasPriceRow(1);
            tables.Items.Get(id);
            var (with, own) = (tables.Housing.Get(id), alone.Get(id));
            Assert.That(with == null, Is.EqualTo(own == null), id.ToString());
            if (own == null) continue;
            asked++;
            Assert.That(with with { CategoryTags = own.CategoryTags }, Is.EqualTo(own), id.ToString());
            Assert.That(with.CategoryTags, Is.EqualTo(own.CategoryTags), id.ToString());
        }
        Assert.That(asked, Is.GreaterThan(50));
    }
}
