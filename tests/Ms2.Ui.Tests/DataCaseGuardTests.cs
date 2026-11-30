using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;

namespace Ms2.Ui.Tests;

/// <summary>
/// A [DataCase] is built only inside a data set's fixture, so one on a test without [GameData] or in a class without
/// [DataFixture] was built for no set and the test silently never ran. It is now a test that cannot run, which the run reports.
/// </summary>
public class DataCaseGuardTests
{
    public static void Sample(string variable, int expected) { }

    static IEnumerable<TestMethod> Build(params object[] arguments) =>
        ((ITestBuilder)new DataCaseAttribute(arguments)).BuildFrom(new NUnit.Framework.Internal.MethodWrapper(typeof(DataCaseGuardTests), nameof(Sample)), new TestSuite("guard"));

    [Test]
    public void ACaseBuiltOutsideADataSetIsATestThatCannotRun()
    {
        var built = Build("MS2_DATA", 1).ToList();
        Assert.That(built, Has.Count.EqualTo(1), "the case is not dropped");
        Assert.That(built[0].RunState, Is.EqualTo(RunState.NotRunnable));
        Assert.That((string)built[0].Properties.Get(PropertyNames.SkipReason), Does.Contain("[GameData]"));
    }

    [Test]
    public void ACaseWithoutAVariableIsATestThatCannotRun()
    {
        DataSets.Building = "kms";
        try
        {
            var built = Build().ToList();
            Assert.That(built, Has.Count.EqualTo(1));
            Assert.That(built[0].RunState, Is.EqualTo(RunState.NotRunnable));
        }
        finally { DataSets.Building = null; }
    }

    [Test]
    public void ACaseOfTheOtherSetIsLeftOut()
    {
        DataSets.Building = "kms";
        try
        {
            Assert.That(Build("MS2_GMS2_DATA", 1), Is.Empty);
            var own = Build("MS2_DATA", 1).ToList();
            Assert.That(own, Has.Count.EqualTo(1));
            Assert.That(own[0].RunState, Is.EqualTo(RunState.Runnable));
        }
        finally { DataSets.Building = null; }
    }
}
