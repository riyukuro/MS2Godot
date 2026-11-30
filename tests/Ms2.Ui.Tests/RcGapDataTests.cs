using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>RcGap.Data names the data set the test expects: asking for the GMS2 data in a KMS-set test fails, instead of
/// handing out the KMS folder under the GMS2 name.</summary>
[DataFixture]
public class RcGapDataTests
{
    [Test, GameData("kms")]
    public void TheGms2DataIsRefusedInAKmsTest() =>
        Assert.That(() => RcGap.Data("MS2_GMS2_DATA"), Throws.TypeOf<AssertionException>().With.Message.Contains("MS2_GMS2_DATA"));

    [Test, GameData("kms")]
    public void TheKmsTestGetsTheKmsFolder() =>
        Assert.That(RcGap.Data("MS2_DATA"), Is.EqualTo(DataSets.Dir()));

    [Test, GameData("gms2")]
    public void TheGms2TestGetsTheGms2Folder() =>
        Assert.That(RcGap.Data("MS2_GMS2_DATA"), Is.EqualTo(DataSets.Dir()));
}
