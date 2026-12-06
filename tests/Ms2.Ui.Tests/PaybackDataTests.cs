using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>What the payback window reads from each data set: the payback table, and the strings of its lines.</summary>
[DataFixture]
public class PaybackDataTests
{
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static GameTables Tables() => tablesBySet.Value ??= new GameTables(TestData.Packs(DataSets.Dir()), "en");

    /// <summary>The KMS restore has the payback rows; the GMS2 client ships PaybackTable.xml with no rows (and no payback strings, no
    /// packet row), so the table is empty there and the window never opens.</summary>
    [Test]
    [GameData]
    public void ThePaybackTableLoadsItsRowsWhereThereAreSome()
    {
        var table = Tables().Payback;
        if (DataSets.Name == "kms")
        {
            Assert.That(table.Levels, Is.Not.Empty, DataSets.Name);
            Assert.That(table.TotalWeight, Is.GreaterThan(0u));
            Assert.That(table.Levels.Select(l => l.Level), Is.Ordered);
            Assert.That(table.MeratTotal(12345), Is.EqualTo(12345), "the shares add up to the whole amount");
        }
        else Assert.That(table.Levels, Is.Empty, DataSets.Name);
    }

    [Test]
    [GameData]
    public void TheWindowsStringsAreInTheStringTableWherePaybackIs()
    {
        if (Tables().Payback.Levels.Count == 0) { Assert.Pass($"{DataSets.Name}: no payback rows"); return; }
        foreach (var key in new[] { "s_payback_dialog_period", "s_payback_dialog_maret", "s_payback_error_uiopen_end_time" })
            Assert.That(Tables().Common(key), Is.Not.Null.And.Not.Empty, $"{DataSets.Name}: {key}");
    }
}
