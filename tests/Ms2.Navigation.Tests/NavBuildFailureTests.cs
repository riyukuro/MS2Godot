using System.Diagnostics;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Navigation.Tests;

/// <summary>
/// Recast refuses a few fields' geometry (three bonus maps: more than 62 layers in a cell). Their build ran on every visit,
/// up to tens of seconds of CPU and some 500 MB of allocations thrown away, and the loading screen waits for the navmesh. A
/// failed build is recorded with the load's inputs: a later load with the same inputs fails at once.
/// </summary>
[DataFixture]
public class NavBuildFailureTests
{
    const string Field = "80000022_bonus";

    [Test]
    [GameData]
    public void AFailedBuildIsNotRunAgain()
    {
        var data = DataSets.Dir();
        var xml = Environment.GetEnvironmentVariable("MS2_NIFXML");
        if (string.IsNullOrEmpty(data)) Assert.Ignore("MS2_DATA is not set");
        if (string.IsNullOrEmpty(xml) || !File.Exists(xml)) Assert.Ignore("MS2_NIFXML is not set");
        var packs = new PackSet(data);
        if (FieldData.FindByXBlock(packs, Field) == null) Assert.Ignore($"{Field} is not in this data");
        var spec = new NifSpec(xml);
        var assets = AssetIndex.For(packs);
        var flats = new FlatLibrary(packs);
        var dir = Path.Combine(Path.GetTempPath(), "ms2nav-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var sw = Stopwatch.StartNew();
            Assert.That(() => FieldNavigation.Load(packs, assets, spec, flats, Field, dir, default, "test-inputs"), Throws.Exception,
                $"{Field}: Recast builds it now; pick another field Recast refuses for this test");
            var first = sw.Elapsed.TotalMilliseconds;
            Assert.That(File.Exists(Path.Combine(dir, Field + ".inputs")), Is.True, "the failure is recorded");
            sw.Restart();
            Assert.That(() => FieldNavigation.Load(packs, assets, spec, flats, Field, dir, default, "test-inputs"),
                Throws.InvalidOperationException.With.Message.Contains("not built again"));
            var again = sw.Elapsed.TotalMilliseconds;
            TestContext.Out.WriteLine($"{Field}: failed build {first:0} ms, recorded failure {again:0} ms");
            Assert.That(again, Is.LessThan(1000), "the second load reads the record, not the geometry and Recast");
            Assert.That(FieldNavigation.Current(Field, dir, "test-inputs"), Is.True);
            Assert.That(FieldNavigation.Current(Field, dir, "other-inputs"), Is.False, "other inputs (a data patch) build again");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}
