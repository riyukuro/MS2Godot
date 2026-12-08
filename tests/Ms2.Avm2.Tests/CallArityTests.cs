using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Swf.Abc;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// A compiled call site with two or three arguments passes them to an ABC body in a reused array (one per arity and call
/// depth), as a one-argument call does. The body still sees its own arguments, a native body still gets an array it may
/// keep, and a property call takes the same route as the general one: a method trait directly, anything else through the
/// property value.
/// </summary>
public class CallArityTests
{
    /// <summary>For two and three parameters: a method that returns nothing and one that returns its arguments array.</summary>
    static (Runtime rt, AbcMethod plain2, AbcMethod args2, AbcMethod plain3, AbcMethod args3) Bodies()
    {
        static MethodInfo M(int i, int pars, bool args, byte[] code) => new()
        {
            Index = i, ParamCount = pars, ParamTypes = new int[pars], Flags = args ? 1 : 0,
            Body = new MethodBody { Method = i, MaxStack = 1, LocalCount = pars + (args ? 2 : 1), MaxScopeDepth = 1, Code = code },
        };
        var abc = new AbcFile
        {
            Ints = new int[1], Uints = new uint[1], Doubles = new double[1], Strings = new[] { "" },
            Namespaces = new[] { new Namespace { Name = "*" } }, NsSets = new[] { Array.Empty<int>() },
            Multinames = new[] { new Multiname { Kind = 0, Name = "*" } },
            Methods = new[]
            {
                M(0, 2, false, new byte[] { 0x47 }),
                M(1, 2, true, new byte[] { 0xD3, 0x48 }),          // getlocal3 (arguments), returnvalue
                M(2, 3, false, new byte[] { 0x47 }),
                M(3, 3, true, new byte[] { 0x62, 0x04, 0x48 }),    // getlocal 4 (arguments), returnvalue
            },
            Instances = Array.Empty<InstanceInfo>(), Classes = Array.Empty<ClassInfo>(), Scripts = Array.Empty<ScriptInfo>(),
            Hash = "invoke23-pool-test",
        };
        var rt = new Runtime();
        Runtime.Current = rt;
        var ctx = new AbcContext(rt, abc, "test");
        AbcMethod At(int i) => (AbcMethod)ctx.Method(i, null, null);
        return (rt, At(0), At(1), At(2), At(3));
    }

    [Test]
    public void TwoAndThreeArgumentCallsIntoABodyAllocateNoArray()
    {
        var (_, plain2, _, plain3, _) = Bodies();
        object a = "x", b = "y", c = "z";
        var two = new[] { a, b };
        var three = new[] { a, b, c };
        plain2.Invoke(null, two); plain2.Invoke2(null, a, b);
        plain3.Invoke(null, three); plain3.Invoke3(null, a, b, c);
        const int n = 1000;
        long held2 = Alloc.Least(() => { for (int i = 0; i < n; i++) plain2.Invoke(null, two); });
        long call2 = Alloc.Least(() => { for (int i = 0; i < n; i++) plain2.Invoke2(null, a, b); });
        long held3 = Alloc.Least(() => { for (int i = 0; i < n; i++) plain3.Invoke(null, three); });
        long call3 = Alloc.Least(() => { for (int i = 0; i < n; i++) plain3.Invoke3(null, a, b, c); });
        TestContext.WriteLine($"per call: held 2 {held2 / (double)n:F1} B, Invoke2 {call2 / (double)n:F1} B, held 3 {held3 / (double)n:F1} B, Invoke3 {call3 / (double)n:F1} B");
        // a new array per call is 40 B (two) and 48 B (three) more than the held one
        Assert.That(call2, Is.LessThanOrEqualTo(held2));
        Assert.That(call3, Is.LessThanOrEqualTo(held3));
    }

    [Test]
    public void ArgumentsArraysAreTheBodysOwn()
    {
        var (_, _, args2, _, args3) = Bodies();
        var a = (AsArray)args2.Invoke2(null, "a", "b");
        var b = (AsArray)args2.Invoke2(null, "c", "d");
        var c = (AsArray)args3.Invoke3(null, "e", "f", "g");
        var d = (AsArray)args3.Invoke3(null, "h", "i", "j");
        Assert.That(a.Items, Is.EqualTo(new object[] { "a", "b" }), "a later call does not reach an array an earlier one made");
        Assert.That(b.Items, Is.EqualTo(new object[] { "c", "d" }));
        Assert.That(c.Items, Is.EqualTo(new object[] { "e", "f", "g" }));
        Assert.That(d.Items, Is.EqualTo(new object[] { "h", "i", "j" }));
    }

    [Test]
    public void ANativeBodyGetsItsOwnTwoAndThreeArgumentArrays()
    {
        // a method the movie declares native (no body): the native may keep its argument array
        var abc = new AbcFile
        {
            Ints = new int[1], Uints = new uint[1], Doubles = new double[1], Strings = new[] { "" },
            Namespaces = new[] { new Namespace { Name = "*" } }, NsSets = new[] { Array.Empty<int>() },
            Multinames = new[] { new Multiname { Kind = 0, Name = "*" } },
            Methods = new[]
            {
                new MethodInfo { Index = 0, ParamCount = 2, ParamTypes = new int[2] },
                new MethodInfo { Index = 1, ParamCount = 3, ParamTypes = new int[3] },
            },
            Instances = Array.Empty<InstanceInfo>(), Classes = Array.Empty<ClassInfo>(), Scripts = Array.Empty<ScriptInfo>(),
            Hash = "invoke23-native-test",
        };
        var rt = new Runtime();
        Runtime.Current = rt;
        var ctx = new AbcContext(rt, abc, "test");
        var m2 = (AbcMethod)ctx.Method(0, null, null);
        var m3 = (AbcMethod)ctx.Method(1, null, null);
        var kept = new List<object[]>();
        foreach (var m in new[] { m2, m3 }) rt.Natives[m.Name] = new NativeMethod(m.Name, (_, a) => { kept.Add(a); return Rt.Undef; });
        for (int i = 0; i < 2; i++)
        {
            m2.Invoke2(null, "a" + i, "b");
            m3.Invoke3(null, "c" + i, "d", "e");
        }
        Assert.That(kept.Select(a => a[0]), Is.EqualTo(new[] { "a0", "c0", "a1", "c1" }));
        Assert.That(kept.Distinct().Count(), Is.EqualTo(4), "each call's array is the native's own");
    }

    [Test]
    public void APropertyCallOfEachArityMatchesTheGeneralCall()
    {
        var (rt, _, _, _, _) = Bodies();
        // a method trait (Array.push) takes the arguments directly
        var x = (AsArray)rt.GetClass("Array").Construct();
        var y = (AsArray)rt.GetClass("Array").Construct();
        var push = Name.Public("push");
        Assert.That(rt.CallProperty1(x, push, 1), Is.EqualTo(rt.CallProperty(y, push, new object[] { 1 })));
        Assert.That(rt.CallProperty2(x, push, 2, 3), Is.EqualTo(rt.CallProperty(y, push, new object[] { 2, 3 })));
        Assert.That(rt.CallProperty3(x, push, 4, 5, 6), Is.EqualTo(rt.CallProperty(y, push, new object[] { 4, 5, 6 })));
        Assert.That(x.Items, Is.EqualTo(y.Items));

        // a dynamic property holding a function goes through the property value, with the object as this
        var o = rt.GetClass("Object").Construct();
        var seen = new List<string>();
        var f = new AsPlainFunction(rt, new NativeMethod("f", (self, a) =>
        {
            seen.Add($"{ReferenceEquals(self, o)} {string.Join(",", a)}");
            return a.Length;
        }));
        rt.SetProperty(o, Name.Public("f"), f);
        var fn = Name.Public("f");
        Assert.That((rt.CallProperty1(o, fn, "p"), rt.CallProperty2(o, fn, "p", "q"), rt.CallProperty3(o, fn, "p", "q", "r")), Is.EqualTo((1, 2, 3)));
        Assert.That(seen, Is.EqualTo(new[] { "True p", "True p,q", "True p,q,r" }));

        // a null object is the same error
        var e1 = Assert.Throws<AsThrow>(() => rt.CallProperty(null, push, new object[] { 1, 2 }));
        var e2 = Assert.Throws<AsThrow>(() => rt.CallProperty2(null, push, 1, 2));
        Assert.That(e2.Message, Is.EqualTo(e1.Message));
    }
}
