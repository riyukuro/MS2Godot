using Ms2.Avm2;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>Array rules of the client's AS3 VM that the movies depend on.</summary>
public class ArrayRuleTests
{
    /// <summary>The getproperty opcode (@0x142539be0) throws ReferenceError 1069 only for a primitive; an Array, and an instance of a
    /// sealed Array subclass (the CLIK DataProvider chain), reads through Array::GetProperty (@0x142416730), so a missing name or a
    /// negative index is undefined. A sealed class that is no Array keeps the error.</summary>
    [Test]
    public void ASealedArraySubclassReadsAMissingIndexAsUndefined()
    {
        var rt = new Runtime();
        Runtime.Current = rt;
        var provider = rt.NewNativeClass("t.Provider", rt.ArrayClass);
        var tree = rt.NewNativeClass("t.TreeProvider", provider);
        Assert.That(tree.InstancesDynamic, Is.False);
        var arr = new AsArray(rt, new object[] { "a", "b" }, tree);
        Assert.That(rt.GetProperty(arr, Name.Public("-1"), -1, true), Is.SameAs(Rt.Undef));
        Assert.That(rt.GetProperty(arr, Name.Public("-1"), -1.0, true), Is.SameAs(Rt.Undef));
        Assert.That(rt.GetProperty(arr, Name.Public("-1")), Is.SameAs(Rt.Undef));
        Assert.That(rt.GetProperty(arr, Name.Public("5"), 5, true), Is.SameAs(Rt.Undef));
        Assert.That(rt.GetProperty(arr, Name.Public("missing")), Is.SameAs(Rt.Undef));
        Assert.That(rt.GetProperty(arr, Name.Public("1"), 1, true), Is.EqualTo("b"));

        var sealedClass = rt.NewNativeClass("t.Sealed", rt.ObjectClass);
        var o = new AsObject();
        o.Init(sealedClass);
        Assert.That(() => rt.GetProperty(o, Name.Public("missing")), Throws.InstanceOf<AsThrow>());
    }

    static AsArray Records(Runtime rt, int n, Func<int, int> key)
    {
        var items = new object[n];
        for (int i = 0; i < n; i++) items[i] = Gen.NewObject(rt, new object[] { "k", key(i), "id", i });
        return new AsArray(rt, items, rt.ArrayClass);
    }

    static int[] Ids(Runtime rt, object arr) =>
        ((AsArray)arr).Items.Select(o => Rt.ToInt32(rt.GetProperty(o, Name.Public("id")))).ToArray();

    /// <summary>Array.sort and sortOn run the client's quicksort (Alg::QuickSortSafe, sf_alg.h; Array::AS3sort @0x1423ffba0,
    /// AS3sortOn @0x142400500): it is not stable, so above 9 elements equal keys end where its swaps put them.</summary>
    [Test]
    public void SortingMoreThanNineTiesKeepsTheClientOrder()
    {
        var rt = new Runtime();
        Runtime.Current = rt;
        var a = Records(rt, 12, i => i % 2);
        rt.CallProperty(a, Name.Public("sortOn"), new object[] { "k", 16 });
        Assert.That(Ids(rt, a), Is.EqualTo(new[] { 8, 6, 2, 10, 4, 0, 9, 1, 7, 5, 3, 11 }));

        a = Records(rt, 12, i => i % 2);
        rt.CallProperty(a, Name.Public("sortOn"), new object[] { "k", 16 | 2 });
        Assert.That(Ids(rt, a), Is.EqualTo(new[] { 5, 1, 9, 7, 11, 3, 4, 0, 8, 2, 10, 6 }));

        a = Records(rt, 14, i => i % 3);
        var byKey = new AsPlainFunction(rt, new NativeMethod("byKey", (_, args) =>
            Rt.ToNumber(rt.GetProperty(args[0], Name.Public("k"))) - Rt.ToNumber(rt.GetProperty(args[1], Name.Public("k")))));
        rt.CallProperty(a, Name.Public("sort"), new object[] { byKey });
        Assert.That(Ids(rt, a), Is.EqualTo(new[] { 0, 12, 3, 9, 6, 1, 10, 7, 4, 13, 8, 5, 11, 2 }));

        var letters = new object[] { "b", "A", "a", "B", "c", "C", "a", "A", "b", "B", "c", "a" };
        var s = new AsArray(rt, letters, rt.ArrayClass);
        var idx = (AsArray)rt.CallProperty(s, Name.Public("sort"), new object[] { 1 | 8 });
        Assert.That(idx.Items.Select(Rt.ToInt32), Is.EqualTo(new[] { 7, 1, 6, 2, 11, 3, 0, 8, 9, 4, 5, 10 }), "indexed: the original index of each place");
        Assert.That(s.Items, Is.EqualTo(letters), "an indexed sort leaves the array as it was");
        rt.CallProperty(s, Name.Public("sort"), new object[] { 1 });
        Assert.That(s.Items, Is.EqualTo(new object[] { "A", "A", "a", "a", "a", "B", "b", "b", "B", "c", "C", "c" }));
    }

    /// <summary>The string sort compares the String of every element, undefined included ("undefined" between "a" and "z"), and
    /// UniqueSort gives null when two neighbours are equal, before anything is written back.</summary>
    [Test]
    public void SortComparesUndefinedAsTextAndUniqueGivesNull()
    {
        var rt = new Runtime();
        Runtime.Current = rt;
        var a = new AsArray(rt, new object[] { "z", Rt.Undef, "a" }, rt.ArrayClass);
        rt.CallProperty(a, Name.Public("sort"), Array.Empty<object>());
        Assert.That(a.Items, Is.EqualTo(new object[] { "a", Rt.Undef, "z" }));

        var d = new AsArray(rt, new object[] { 3, 1, 3 }, rt.ArrayClass);
        Assert.That(rt.CallProperty(d, Name.Public("sort"), new object[] { 16 | 4 }), Is.Null);
        Assert.That(d.Items, Is.EqualTo(new object[] { 3, 1, 3 }), "the sorted copy is dropped, the array keeps its order");
    }
}
