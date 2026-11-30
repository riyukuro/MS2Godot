using System.Reflection;
using System.Runtime.CompilerServices;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// A [DataFixture] class is built once per data set, and its statics live until every build of the class has ended
/// (FixtureRelease). A plain static that caches data ("if (packs == null) packs = ...") is filled by the first build and
/// handed to the other set's build, which then runs on the wrong data and still passes under its own set's name. Such a
/// static is a <see cref="PerDataSet{T}"/>; this lists every assignable static of a data fixture that is not one.
/// </summary>
public class DataFixtureStaticsTests
{
    /// <summary>Statics that hold no game data, with the reason.</summary>
    static readonly Dictionary<string, string> Allowed = new()
    {
        // the nif.xml format description of the source tree, the same for both sets
        ["Ms2.Ui.Tests.MountSweepTests.spec"] = "nif.xml",
    };

    static IEnumerable<Type> WithNested(Type t)
    {
        yield return t;
        foreach (var n in t.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
            if (!n.IsDefined(typeof(CompilerGeneratedAttribute), false))
                foreach (var x in WithNested(n))
                    yield return x;
    }

    [Test]
    public void NoDataFixtureCachesDataInAPlainStatic()
    {
        var bad = new List<string>();
        int fixtures = 0;
        foreach (var t in typeof(DataFixtureStaticsTests).Assembly.GetTypes().Where(t => t.IsDefined(typeof(DataFixtureAttribute), false)))
        {
            fixtures++;
            foreach (var type in WithNested(t))
                foreach (var f in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (f.IsLiteral || f.IsInitOnly || f.Name.StartsWith("<>", StringComparison.Ordinal)) continue;
                    if (f.FieldType.IsGenericType && f.FieldType.GetGenericTypeDefinition() == typeof(PerDataSet<>)) continue;
                    if (f.IsDefined(typeof(ThreadStaticAttribute), false)) continue;
                    var name = $"{type.FullName!.Replace('+', '.')}.{f.Name}";
                    if (!Allowed.ContainsKey(name)) bad.Add($"{name} ({f.FieldType.Name})");
                }
        }
        Assert.That(fixtures, Is.GreaterThan(100));
        Assert.That(bad, Is.Empty, "plain statics of [DataFixture] classes (make them PerDataSet<T>):\n" + string.Join("\n", bad));
    }
}
