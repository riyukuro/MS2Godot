using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>Array and property lookup rules of the client's AS3 VM that the movies depend on.</summary>
public class ArrayRuleTests
{
    /// <summary>The getproperty opcode (Sfr31ExecGetProp @0x142539be0, sfr_as3_19.cpp:5473-5487) throws ReferenceError 1069
    /// only for a primitive; an Array, an instance of a sealed Array subclass (the CLIK DataProvider chain), and any other
    /// non-primitive object leave the result undefined when a property is missing.</summary>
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
        Assert.That(rt.GetProperty(o, Name.Public("missing")), Is.SameAs(Rt.Undef));
    }

    /// <summary>Sfr31ExecGetProp (@0x142539be0, sfr_as3_19.cpp:5473-5487) -> FUN_14250d2f0 (sfr_as3_18.cpp:6397):
    /// reading a missing property on any sealed non-Array object (including flash.text.TextField, e.g. ScrollIndicator.set_scrollTarget
    /// checking l2.scrollBar) returns undefined, while SetProperty still throws ReferenceError and CallProperty still throws TypeError.</summary>
    [Test]
    public void ASealedNonArrayObjectReadsAMissingPropertyAsUndefined()
    {
        var rt = new Runtime();
        var layout = new JsonObject { ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 }, ["symbols"] = new JsonObject(), ["root"] = new JsonObject() };
        _ = new Player(rt, layout);
        Runtime.Current = rt;

        var sealedClass = rt.NewNativeClass("t.SealedNonArray", rt.ObjectClass);
        Assert.That(sealedClass.InstancesDynamic, Is.False);
        var o = new AsObject();
        o.Init(sealedClass);
        Assert.That(rt.GetProperty(o, Name.Public("missing")), Is.SameAs(Rt.Undef));

        var tf = (AsTextField)rt.GetClass("flash.text.TextField").Construct();
        Assert.That(tf.Class.InstancesDynamic, Is.False);
        Assert.That(rt.GetProperty(tf, Name.Public("scrollBar")), Is.SameAs(Rt.Undef));

        var setErr = Assert.Throws<AsThrow>(() => rt.SetProperty(o, Name.Public("missing"), 1));
        Assert.That((setErr.Value as AsObject)?.Class?.Name, Is.EqualTo("ReferenceError"));
        var tfSetErr = Assert.Throws<AsThrow>(() => rt.SetProperty(tf, Name.Public("scrollBar"), null));
        Assert.That((tfSetErr.Value as AsObject)?.Class?.Name, Is.EqualTo("ReferenceError"));

        var callErr = Assert.Throws<AsThrow>(() => rt.CallProperty(o, Name.Public("missingMethod"), Array.Empty<object>()));
        Assert.That((callErr.Value as AsObject)?.Class?.Name, Is.EqualTo("TypeError"));
        var tfCallErr = Assert.Throws<AsThrow>(() => rt.CallProperty(tf, Name.Public("missingMethod"), Array.Empty<object>()));
        Assert.That((tfCallErr.Value as AsObject)?.Class?.Name, Is.EqualTo("TypeError"));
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

    /// <summary>Array.sortOn (@0x142400500, sfr_as3_03.cpp:2350) with a single field allocates only the SortEntry[] buffer (no
    /// intermediate string[], int[], or Name[] arrays and no LINQ).</summary>
    [Test]
    public void SortOnSingleFieldAllocatesOnlyEntries()
    {
        var rt = new Runtime();
        Runtime.Current = rt;
        var sortOn = Name.Public("sortOn");
        var args = new object[] { "k", 16 };
        var warm = Records(rt, 12, i => i % 2);
        rt.CallProperty(warm, sortOn, args);

        var a = Records(rt, 12, i => i % 2);
        long before = GC.GetAllocatedBytesForCurrentThread();
        rt.CallProperty(a, sortOn, args);
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.That(Ids(rt, a), Is.EqualTo(new[] { 8, 6, 2, 10, 4, 0, 9, 1, 7, 5, 3, 11 }));
        Assert.That(alloc, Is.LessThanOrEqualTo(432), "12-item single-field sortOn should allocate only SortEntry[12] (~408 B)");
    }

    /// <summary>Array.sortOn (@0x142400500, sfr_as3_03.cpp:2350): multi-field tie-breaking and options-array length mismatch falling
    /// back to default (0 = string ascending) for all fields.</summary>
    [Test]
    public void SortOnMultiFieldAndOptionLengthMismatch()
    {
        var rt = new Runtime();
        Runtime.Current = rt;
        var sortOn = Name.Public("sortOn");

        // Primary key k numeric asc, secondary key id numeric desc.
        var a = Records(rt, 12, i => i % 2);
        var fields = new AsArray(rt, new object[] { "k", "id" }, rt.ArrayClass);
        var opts = new AsArray(rt, new object[] { 16, 16 | 2 }, rt.ArrayClass);
        rt.CallProperty(a, sortOn, new object[] { fields, opts });
        Assert.That(Ids(rt, a), Is.EqualTo(new[] { 10, 8, 6, 4, 2, 0, 11, 9, 7, 5, 3, 1 }));

        // Options array length mismatch (1 option for 2 fields) ignores options -> string ascending on both ("10" < "2").
        var b = Records(rt, 12, i => i % 2);
        var badOpts = new AsArray(rt, new object[] { 16 }, rt.ArrayClass);
        rt.CallProperty(b, sortOn, new object[] { fields, badOpts });
        Assert.That(Ids(rt, b), Is.EqualTo(new[] { 0, 10, 2, 4, 6, 8, 1, 11, 3, 5, 7, 9 }));

        // Single-field with matching 1-element options array vs mismatched 2-element options array.
        var items = new object[]
        {
            Gen.NewObject(rt, new object[] { "k", 10, "id", 10 }),
            Gen.NewObject(rt, new object[] { "k", 2, "id", 2 }),
        };
        var c1 = new AsArray(rt, items, rt.ArrayClass);
        rt.CallProperty(c1, sortOn, new object[] { "k", new AsArray(rt, new object[] { 16 }, rt.ArrayClass) });
        Assert.That(Ids(rt, c1), Is.EqualTo(new[] { 2, 10 }));

        var c2 = new AsArray(rt, items, rt.ArrayClass);
        rt.CallProperty(c2, sortOn, new object[] { "k", new AsArray(rt, new object[] { 16, 2 }, rt.ArrayClass) });
        Assert.That(Ids(rt, c2), Is.EqualTo(new[] { 10, 2 }), "mismatched options array falls back to string ascending");
    }

    /// <summary>CompareValuePtr::Compare (@0x142406e70, sfr_as3_03.cpp:1923-1927): passes undefined as this and reuses a single
    /// 2-element argument array per sort call instead of allocating per comparison.</summary>
    [Test]
    public void SortByFunctionReusesCompareArgsAndPassesUndefinedThis()
    {
        var rt = new Runtime();
        Runtime.Current = rt;
        var sort = Name.Public("sort");
        var kName = Name.Public("k");
        bool allThisUndef = true;
        var byKey = new AsPlainFunction(rt, new NativeMethod("byKey", (self, pair) =>
        {
            if (!Rt.IsUndef(self)) allThisUndef = false;
            return Rt.Box(Rt.ToInt32(rt.GetProperty(pair[0], kName)) - Rt.ToInt32(rt.GetProperty(pair[1], kName)));
        }));
        var args = new object[] { byKey };

        var warm = Records(rt, 12, i => i % 2);
        rt.CallProperty(warm, sort, args);

        var a = Records(rt, 12, i => i % 2);
        long before = GC.GetAllocatedBytesForCurrentThread();
        rt.CallProperty(a, sort, args);
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Multiple(() =>
        {
            Assert.That(alloc, Is.LessThanOrEqualTo(512), "12-item sort(fn) should allocate only SortEntry[12] + one object[2] (~448 B)");
            Assert.That(allThisUndef, Is.True, "CompareValuePtr::Compare passes undefined as this");
            Assert.That(Ids(rt, a), Is.EqualTo(new[] { 8, 6, 2, 10, 4, 0, 9, 1, 7, 5, 3, 11 }));
        });
    }

    /// <summary>A nested sort(fn) invoked inside a compare callback builds its own ByFunction and does not clobber the outer sort's
    /// argument buffer.</summary>
    [Test]
    public void SortByFunctionSupportsNestedSortInComparator()
    {
        var rt = new Runtime();
        Runtime.Current = rt;
        var sort = Name.Public("sort");
        var kName = Name.Public("k");
        var innerCmp = new AsPlainFunction(rt, new NativeMethod("innerCmp", (_, pair) =>
            Rt.Box(Rt.ToInt32(pair[0]) - Rt.ToInt32(pair[1]))));
        var innerArgs = new object[] { innerCmp };
        bool argsPreserved = true;
        int nestedRuns = 0;

        var outerCmp = new AsPlainFunction(rt, new NativeMethod("outerCmp", (_, pair) =>
        {
            object x = pair[0], y = pair[1];
            var inner = new AsArray(rt, new object[] { 4, 1, 3, 2 }, rt.ArrayClass);
            rt.CallProperty(inner, sort, innerArgs);
            nestedRuns++;
            if (!ReferenceEquals(pair[0], x) || !ReferenceEquals(pair[1], y)) argsPreserved = false;
            if (Rt.ToInt32(inner.Items[0]) != 1 || Rt.ToInt32(inner.Items[3]) != 4) argsPreserved = false;
            return Rt.Box(Rt.ToInt32(rt.GetProperty(pair[0], kName)) - Rt.ToInt32(rt.GetProperty(pair[1], kName)));
        }));

        var a = Records(rt, 14, i => i % 3);
        rt.CallProperty(a, sort, new object[] { outerCmp });

        Assert.That(nestedRuns, Is.GreaterThan(0));
        Assert.That(argsPreserved, Is.True, "nested sort must not clobber the outer comparator's pair array");
        Assert.That(Ids(rt, a), Is.EqualTo(new[] { 0, 12, 3, 9, 6, 1, 10, 7, 4, 13, 8, 5, 11, 2 }));
    }

    /// <summary>Array::AS3sort (@0x1423ffba0, sfr_as3_03.cpp:2073) replaces the backing array with the sorted snapshot, so mutating
    /// the receiver's length inside a compare callback neither throws ArgumentOutOfRangeException nor leaves stale elements.</summary>
    [Test]
    public void SortCopyBackHandlesLengthChangeInComparator()
    {
        var rt = new Runtime();
        Runtime.Current = rt;
        var sort = Name.Public("sort");
        var pop = Name.Public("pop");
        var push = Name.Public("push");

        // Shrinking receiver via pop() during compare must not throw.
        var shrunk = new AsArray(rt, new object[] { 4, 1, 3, 2 }, rt.ArrayClass);
        bool popped = false;
        var popCmp = new AsPlainFunction(rt, new NativeMethod("popCmp", (_, pair) =>
        {
            if (!popped) { popped = true; rt.CallProperty(shrunk, pop, Array.Empty<object>()); }
            return Rt.Box(Rt.ToInt32(pair[0]) - Rt.ToInt32(pair[1]));
        }));
        rt.CallProperty(shrunk, sort, new object[] { popCmp });
        Assert.That(shrunk.Items.Select(Rt.ToInt32), Is.EqualTo(new[] { 1, 2, 3, 4 }));

        // Growing receiver via push() during compare must not leave stale trailing elements.
        var grown = new AsArray(rt, new object[] { 4, 1, 3, 2 }, rt.ArrayClass);
        bool pushed = false;
        var pushCmp = new AsPlainFunction(rt, new NativeMethod("pushCmp", (_, pair) =>
        {
            if (!pushed) { pushed = true; rt.CallProperty(grown, push, new object[] { 99 }); }
            return Rt.Box(Rt.ToInt32(pair[0]) - Rt.ToInt32(pair[1]));
        }));
        rt.CallProperty(grown, sort, new object[] { pushCmp });
        Assert.That(grown.Items.Select(Rt.ToInt32), Is.EqualTo(new[] { 1, 2, 3, 4 }));
    }
}
