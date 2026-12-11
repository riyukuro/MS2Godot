using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The survey window's strings (common 0xc8d-0xc9b) in each data set.</summary>
[DataFixture]
public class SurveyDataTests
{
    static readonly PerDataSet<GameTables> tablesBySet = new();

    [Test]
    [GameData]
    public void TheSurveyStringsAreInTheCommonStrings()
    {
        var t = tablesBySet.Value ??= GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");
        var missing = Enumerable.Range(0xc8d, 0xc9b - 0xc8d + 1).Where(id => string.IsNullOrEmpty(t.Common(id))).Select(id => "0x" + id.ToString("x")).ToList();
        TestContext.Out.WriteLine($"{DataSets.Name} missing: {string.Join(" ", missing)}");
        Assert.That(missing, Is.Empty, DataSets.Name);
    }
}
