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

    /// <summary>The build mode makes a palette each time a lift was put down: it does not go through the items again.</summary>
    [Test, GameData]
    public void ASecondPaletteDoesNotGoThroughTheItemsAgain()
    {
        var tables = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");
        int listed = new CubePalette(Context(tables)).Load(Furnishings(5)).Count;
        int again = 0;
        long took = Alloc.Least(() => again = new CubePalette(Context(tables)).Load(Furnishings(5)).Count);
        TestContext.Out.WriteLine($"{again} rows, {took / 1024} KB");
        Assert.That(again, Is.EqualTo(listed));
        Assert.That(took, Is.LessThan(2_500_000));
    }
}
