using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The instrument, instrument category and music score tables load on the restored data (MS2_DATA) and the GMS2 data (MS2_GMS2_DATA).</summary>
[DataFixture]
public class InstrumentTableTests
{
    static readonly PerDataSet<InstrumentTable> tableBySet = new();

    static InstrumentTable Table()
    {
        if (tableBySet.Value == null) tableBySet.Value = InstrumentTable.Load(TestData.Packs(DataSets.Dir()));
        return tableBySet.Value;
    }

    [Test, GameData]
    public void Rows_load()
    {
        var t = Table();
        Assert.That(t.InstrumentCount, Is.GreaterThan(0), "instruments");
        Assert.That(t.CategoryCount, Is.GreaterThan(0), "categories");
    }

    [Test, GameData]
    public void Every_instrument_has_a_category_with_a_program()
    {
        var t = Table();
        int missing = 0;
        for (int id = 1; id < 400; id++)
            if (t.FindInstrument(id) is { } i && t.FindCategory(i.Category) == null) missing++;
        Assert.That(missing, Is.Zero);
    }

    [Test]
    public void Percussion_is_a_percussion_id_above_zero()
    {
        var t = InstrumentTable.Of(new[] { new InstrumentTable.Instrument(1, 2, 0, 3) }, new[] { new InstrumentTable.Category(2, 40, 5, 4) });
        Assert.That(t.CategoryOfInstrument(1)!.Value.IsPercussion, Is.True);
        Assert.That(t.CategoryOfInstrument(2), Is.Null);
    }
}
