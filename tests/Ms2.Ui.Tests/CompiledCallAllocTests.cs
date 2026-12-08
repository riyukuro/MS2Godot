using Ms2.Avm2;
using Ms2.Swf.Abc;
using Ms2.UiGen;
using NUnit.Framework;

namespace Ms2Godot.Tests;

/// <summary>
/// Translated UI code at the shipped generator version passes the arguments of a short call without a new array per call:
/// a one-argument call (0x41) on a function, and a two-argument property call (callpropvoid 0x4F) on an object whose
/// method trait has a body. Each is measured against the callee invoked alone.
/// </summary>
public class CompiledCallAllocTests
{
    static MethodInfo M(int i, int pars, int stack, byte[] code) => new()
    {
        Index = i, ParamCount = pars, ParamTypes = new int[pars],
        Body = new MethodBody { Method = i, MaxStack = stack, LocalCount = pars + 1, MaxScopeDepth = 1, Code = code },
    };

    /// <summary>An ABC with the given methods: namespace 1 is the public package, multiname 1 the public name "m".</summary>
    static AbcFile Abc(string hash, params MethodInfo[] methods) => new()
    {
        Ints = new int[1], Uints = new uint[1], Doubles = new double[1], Strings = new[] { "", "m" },
        Namespaces = new[] { new Namespace { Name = "*" }, new Namespace { Kind = 0x16, Name = "" } },
        NsSets = new[] { System.Array.Empty<int>() },
        Multinames = new[] { new Multiname { Kind = 0, Name = "*" }, new Multiname { Kind = 0x07, Name = "m", NsIndex = 1 } },
        Methods = methods,
        Instances = System.Array.Empty<InstanceInfo>(), Classes = System.Array.Empty<ClassInfo>(), Scripts = System.Array.Empty<ScriptInfo>(),
        Hash = hash,
    };

    [Test]
    public void ACompiledOneArgumentCallPassesNoArray()
    {
        var abc = Abc("compiled-call1-alloc",
            M(0, 2, 3, new byte[] { 0xD1, 0xD0, 0xD2, 0x41, 0x01, 0x29, 0x47 }),   // getlocal1 getlocal0 getlocal2 call(1) pop returnvoid
            M(1, 1, 1, new byte[] { 0x47 }));                                      // returnvoid
        var build = UiGenerator.LoadInMemory(new[] { abc });
        try
        {
            Assert.That(build.Ok, Is.True, string.Join("; ", build.Errors));
            var rt = new Runtime();
            Runtime.Current = rt;
            var ctx = new AbcContext(rt, abc, "test");
            var caller = (AbcMethod)ctx.Method(0, null, null);
            var callee = (AbcMethod)ctx.Method(1, null, null);
            Assert.That(caller.Compiled, Is.Not.Null, "the caller runs translated code");
            var f = new AsPlainFunction(rt, callee);
            var args = new object[] { f, "x" };
            var held = new object[] { "x" };
            callee.Invoke(null, held); caller.Invoke(null, args);
            const int n = 1000;
            long direct = Alloc.Least(() => { for (int i = 0; i < n; i++) callee.Invoke(null, held); });
            long via = Alloc.Least(() => { for (int i = 0; i < n; i++) caller.Invoke(null, args); });
            TestContext.WriteLine($"v{UiGenerator.Version}: callee alone {direct / (double)n:F1} B/call, through the compiled call {via / (double)n:F1} B/call");
            Assert.That(via, Is.LessThanOrEqualTo(direct + n * 8), "a new object[1] per call is 32 B");
        }
        finally { GeneratedCode.Remove(abc.Hash); }
    }

    [Test]
    public void ACompiledTwoArgumentPropertyCallPassesNoArray()
    {
        var abc = Abc("compiled-callprop2-alloc",
            M(0, 3, 3, new byte[] { 0xD1, 0xD2, 0xD3, 0x4F, 0x01, 0x02, 0x47 }),   // getlocal1 getlocal2 getlocal3 callpropvoid(m, 2) returnvoid
            M(1, 2, 1, new byte[] { 0x47 }));                                      // returnvoid
        var build = UiGenerator.LoadInMemory(new[] { abc });
        try
        {
            Assert.That(build.Ok, Is.True, string.Join("; ", build.Errors));
            var rt = new Runtime();
            Runtime.Current = rt;
            var ctx = new AbcContext(rt, abc, "test");
            var caller = (AbcMethod)ctx.Method(0, null, null);
            var callee = (AbcMethod)ctx.Method(1, null, null);
            Assert.That(caller.Compiled, Is.Not.Null, "the caller runs translated code");
            // an object whose own trait table holds the method trait m
            var o = new AsObject { Traits = new TraitTable() };
            o.Traits.Set(new Binding { Ns = Ns.Public, Local = "m", Kind = BindingKind.Method, Method = callee });
            var args = new object[] { o, "x", "y" };
            var held = new object[] { "x", "y" };
            callee.Invoke(o, held); caller.Invoke(null, args);
            const int n = 1000;
            long direct = Alloc.Least(() => { for (int i = 0; i < n; i++) callee.Invoke(o, held); });
            long via = Alloc.Least(() => { for (int i = 0; i < n; i++) caller.Invoke(null, args); });
            TestContext.WriteLine($"v{UiGenerator.Version}: callee alone {direct / (double)n:F1} B/call, through the compiled property call {via / (double)n:F1} B/call");
            Assert.That(via, Is.LessThanOrEqualTo(direct + n * 8), "a new object[2] per call is 40 B");
        }
        finally { GeneratedCode.Remove(abc.Hash); }
    }
}
