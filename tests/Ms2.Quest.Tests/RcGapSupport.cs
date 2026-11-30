using System.Reflection;
using NUnit.Framework;

namespace Ms2.Quest.Tests;

/// <summary>
/// Helpers for the GMS2 data-gap tests: the data environment variables and a reader of a member a later change
/// still has to add. A member that does not exist at origin/main makes the test fail with the gap's reason, so the ignored test
/// compiles on main and passes once the member is added.
/// </summary>
static class RcGap
{
    const BindingFlags Members = BindingFlags.Public | BindingFlags.Instance;

    /// <summary>The running data test's data folder (<see cref="DataSets.Dir"/>); <paramref name="variable"/> names the set the test
    /// expects. A test that asks for one set's data while it runs on the other fails, not reads the other set's data under the
    /// name it asked for: a test of both sets passes <see cref="DataSets.Var"/>, a pair of cases is a pair of [DataCase]s.</summary>
    public static string Data(string variable)
    {
        if (DataSets.All.Any(s => s.Var == variable) && DataSets.Var != variable)
            Assert.Fail($"RcGap.Data(\"{variable}\") in a {DataSets.Name} build: use DataSets.Var, DataSets.DirOf, [DataCase] or [GameData] of that set");
        return DataSets.Dir();
    }

    /// <summary>True when <paramref name="packs"/> is KMS data (table/kr/ layout).</summary>
    public static bool IsKr(Ms2.Formats.Pack.PackSet packs)
    {
        ArgumentNullException.ThrowIfNull(packs);
        return Ms2.Formats.Pack.TablePath.Region(e => packs.Exists("Xml", e)) == "kr";
    }

    /// <summary>
    /// The KMS data for a KMS-only test: MS2_DATA when it is KMS data (TablePath.Region == "kr"), else MS2_KMS_DATA when
    /// set; otherwise inconclusive via Assume.That because these tests read KMS-only files or tables that GMS2 does not ship.
    /// </summary>
    public static string KmsData()
    {
        var d = DataSets.Dir();
        using (var packs = new Ms2.Formats.Pack.PackSet(d))
            if (IsKr(packs)) return d;
        var kms = Environment.GetEnvironmentVariable("MS2_KMS_DATA");
        if (!string.IsNullOrEmpty(kms) && Directory.Exists(kms)) return kms;
        Assume.That(false, "test needs the KMS data and MS2_KMS_DATA is unset");
        return null;
    }

    /// <summary>
    /// The data of a KMS case: MS2_DATA when it is KMS data, else MS2_KMS_DATA when set; otherwise the case is ignored (a gate
    /// run with MS2_DATA = the GMS2 data has its own GMS2 case).
    /// </summary>
    public static string KmsCaseData()
    {
        var d = Data("MS2_DATA");
        using (var packs = new Ms2.Formats.Pack.PackSet(d))
            if (IsKr(packs)) return d;
        var kms = Environment.GetEnvironmentVariable("MS2_KMS_DATA");
        if (!string.IsNullOrEmpty(kms) && Directory.Exists(kms)) return kms;
        Assert.Ignore("MS2_DATA is not KMS data and MS2_KMS_DATA is not set");
        return null;
    }

    public static object Member(object o, string name)
    {
        var t = o?.GetType() ?? throw new AssertionException("the reader returned no row");
        var p = t.GetProperty(name, Members);
        if (p != null) return p.GetValue(o);
        var f = t.GetField(name, Members);
        if (f != null) return f.GetValue(o);
        Assert.Fail($"{t.Name}.{name} is not read yet at origin/main");
        return null;
    }

    public static T Member<T>(object o, string name) => (T)Member(o, name);

    /// <summary>A private field of a reader (the BoldWords tables the gap's fixtures are read into).</summary>
    public static T Field<T>(object o, string name)
    {
        var f = o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
        if (f == null) Assert.Fail($"{o.GetType().Name}.{name} does not exist at origin/main");
        return (T)f.GetValue(o);
    }
}
