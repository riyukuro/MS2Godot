using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>RcGap.Data names the data set the test expects: asking for one set's data in a test of the other set fails, instead
/// of handing out the running set's folder under the other name.</summary>
[DataFixture]
public class RcGapDataTests
{
    [Test, GameData("kms")]
    public void TheGms2DataIsRefusedInAKmsTest() =>
        Assert.That(() => RcGap.Data("MS2_GMS2_DATA"), Throws.TypeOf<AssertionException>().With.Message.Contains("MS2_GMS2_DATA"));

    [Test, GameData("gms2")]
    public void TheKmsDataIsRefusedInAGms2Test() =>
        Assert.That(() => RcGap.Data("MS2_DATA"), Throws.TypeOf<AssertionException>().With.Message.Contains("MS2_DATA"));

    [Test, GameData]
    public void TheRunningSetsVariableGetsItsFolder() =>
        Assert.That(RcGap.Data(DataSets.Var), Is.EqualTo(DataSets.Dir()));

    [Test, GameData("kms")]
    public void TheKmsTestGetsTheKmsFolder() =>
        Assert.That(RcGap.Data("MS2_DATA"), Is.EqualTo(DataSets.Dir()));

    [Test, GameData("gms2")]
    public void TheGms2TestGetsTheGms2Folder() =>
        Assert.That(RcGap.Data("MS2_GMS2_DATA"), Is.EqualTo(DataSets.Dir()));
}
