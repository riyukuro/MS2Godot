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
}
