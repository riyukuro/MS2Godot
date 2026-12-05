using Ms2.Avm2;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// Dynamic properties keep insertion order through adds, overwrites and deletes, below and past the key index threshold,
/// and a small object literal's properties cost two small arrays instead of a dictionary plus an order list.
/// </summary>
public class DynamicPropertyTests
{
    static string[] Keys(AsObject o) => o.EnumKeys().Select(k => (string)k).ToArray();

    [TestCase(3)]
    [TestCase(20)]
    public void OrderAndValuesSurviveOverwriteAndDelete(int n)
    {
        var o = new AsObject();
        for (int i = 0; i < n; i++) o.SetDynamic("k" + i, i);
        o.SetDynamic("k1", "one");
        Assert.That(o.DeleteDynamic("k0"), Is.True);
        Assert.That(o.DeleteDynamic("k0"), Is.False);
        o.SetDynamic("k0", "back");
        var want = Enumerable.Range(1, n - 1).Select(i => "k" + i).Append("k0").ToArray();
        Assert.That(Keys(o), Is.EqualTo(want));
        Assert.That(o.DynamicKeys, Is.EqualTo(want));
        Assert.That((o.GetDynamic("k1"), o.GetDynamic("k0"), o.GetDynamic("k2"), o.HasDynamic("k0"), o.HasDynamic("x")),
            Is.EqualTo(("one", "back", 2, true, false)));
        Assert.That(o.GetDynamic("x"), Is.SameAs(Rt.Undef));
        Assert.That(o.HasDynamic(null), Is.False);
        Assert.Throws<ArgumentNullException>(() => o.SetDynamic(null, 1));
        for (int i = 1; i < n; i++) Assert.That(o.GetDynamic("k" + i), Is.EqualTo(i == 1 ? "one" : i), "k" + i);
    }

    /// <summary>AS3 o[null] names the property "null" (the key goes through ToString), on reads, writes, in and delete,
    /// as AVM2 does; a null key never reaches the dynamic table as null.</summary>
    [Test]
    public void NullKeyIsThePropertyNamedNull()
    {
        var rt = new Runtime();
        var o = new AsObject();
        var name = Gen.LName(Name.Public(""), null);
        rt.SetProperty(o, name, 5, Gen.LKey(null), Gen.LHas(null));
        Assert.That(o.GetDynamic("null"), Is.EqualTo(5));
        Assert.That(rt.GetProperty(o, Gen.LName(Name.Public(""), null), Gen.LKey(null), Gen.LHas(null)), Is.EqualTo(5));
        Assert.That(rt.HasProperty(o, name, Gen.LKey(null), Gen.LHas(null)), Is.True);
        Assert.That(o.DynamicKeys, Is.EqualTo(new[] { "null" }));
        Assert.That(rt.DeleteProperty(o, name, Gen.LKey(null), Gen.LHas(null)), Is.True);
        Assert.That(o.HasDynamic("null"), Is.False);
    }

    [Test]
    public void DeleteAndAddChangeTheEnumVersionButOverwritesDoNot()
    {
        var o = new AsObject();
        o.SetDynamic("a", 1);
        long v = o.EnumVersion;
        o.SetDynamic("a", 2);
        Assert.That(o.EnumVersion, Is.EqualTo(v));
        o.SetDynamic("b", 1);
        Assert.That(o.EnumVersion, Is.Not.EqualTo(v));
        v = o.EnumVersion;
        o.DeleteDynamic("a");
        Assert.That(o.EnumVersion, Is.Not.EqualTo(v));
    }

    [Test]
    public void ASmallLiteralCostsTwoSmallArrays()
    {
        var keys = new[] { "x", "y", "label" };
        long bytes = Alloc.Least(() =>
        {
            for (int i = 0; i < 100; i++)
            {
                var o = new AsObject();
                foreach (var k in keys) o.SetDynamic(k, k);
            }
        }) / 100;
        long obj = Alloc.Least(() => { for (int i = 0; i < 100; i++) _ = new AsObject(); }) / 100;
        Assert.That(bytes - obj, Is.LessThanOrEqualTo(2 * (24 + 4 * 8)), "a key array and a value array of 4 (was a Dictionary and a List: ~350 bytes)");
    }
}
