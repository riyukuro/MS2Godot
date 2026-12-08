using Ms2.Avm2;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>An object whose valueOf notes each call.</summary>
[AsClass("test.ValueOfProbe")]
public class ValueOfProbe : AsObject
{
    public string Tag; public double Value; public List<string> Seen;
    [As] public double valueOf() { Seen.Add(Tag); return Value; }
}

/// <summary>
/// Math.max and Math.min: a two argument call (a guild member row's colour filter makes thousands per frame) passes its
/// values without an argument array or an iterator, and every call keeps the AS3 answer: each argument converted in order,
/// NaN when any is NaN, +0 above -0, and the infinities for no arguments.
/// </summary>
public class MathMinMaxTests
{
    static (Runtime rt, AsObject math) Math0()
    {
        var rt = new Runtime();
        Runtime.Current = rt;
        return (rt, (AsObject)rt.GetGlobal("Math"));
    }

    static double Call(Runtime rt, AsObject math, string n, params object[] a) =>
        Rt.ToNumber(a.Length switch
        {
            1 => rt.CallProperty1(math, Name.Public(n), a[0]),
            2 => rt.CallProperty2(math, Name.Public(n), a[0], a[1]),
            3 => rt.CallProperty3(math, Name.Public(n), a[0], a[1], a[2]),
            _ => rt.CallProperty(math, Name.Public(n), a),
        });

    [Test]
    public void TwoArgumentCallAllocatesNothing()
    {
        var (rt, math) = Math0();
        var max = Name.Public("max"); var min = Name.Public("min");
        object a = Rt.Box(3), b = Rt.Box(7);
        Assert.That(rt.CallProperty2(math, max, a, b), Is.EqualTo(7));
        Assert.That(rt.CallProperty2(math, min, a, b), Is.EqualTo(3));
        long bytes = Alloc.Least(() => { for (int i = 0; i < 10_000; i++) { rt.CallProperty2(math, max, a, b); rt.CallProperty2(math, min, a, b); } });
        TestContext.WriteLine($"Math.max/min(a, b): {bytes / 20_000.0:F1} B per call");
        Assert.That(bytes, Is.EqualTo(0));
    }

    [Test]
    public void AnswersKeepAs3Rules()
    {
        var (rt, math) = Math0();
        foreach (int arity in new[] { 0, 1, 2, 3 })
        {
            object[] Args(params object[] v) => v.Take(arity).ToArray();
            if (arity == 0)
            {
                Assert.That(Call(rt, math, "max"), Is.EqualTo(double.NegativeInfinity));
                Assert.That(Call(rt, math, "min"), Is.EqualTo(double.PositiveInfinity));
                continue;
            }
            Assert.That(Call(rt, math, "max", Args(double.NaN, 1.0, 2.0)), Is.NaN, $"NaN first, {arity} args");
            Assert.That(Call(rt, math, "min", Args("x", 1.0, 2.0)), Is.NaN, $"a string that is no number, {arity} args");
            Assert.That(Call(rt, math, "max", Args(Rt.Undef, 1.0, 2.0)), Is.NaN, $"undefined, {arity} args");
            Assert.That(Call(rt, math, "max", Args("5", 2.0, 1.0)), Is.EqualTo(5), $"a numeric string, {arity} args");
        }
        Assert.That(Call(rt, math, "max", 1.0, double.NaN), Is.NaN);
        Assert.That(Call(rt, math, "min", 1.0, 2.0, double.NaN), Is.NaN);
        Assert.That(Call(rt, math, "max", null, -1.0), Is.EqualTo(0), "null is 0");
        Assert.That(double.IsNegative(Call(rt, math, "max", -0.0, 0.0)), Is.False, "max(-0, +0) is +0");
        Assert.That(double.IsNegative(Call(rt, math, "max", 0.0, -0.0)), Is.False, "max(+0, -0) is +0");
        Assert.That(double.IsNegative(Call(rt, math, "min", 0.0, -0.0)), Is.True, "min(+0, -0) is -0");
        Assert.That(double.IsNegative(Call(rt, math, "min", -0.0, 0.0)), Is.True, "min(-0, +0) is -0");
        Assert.That(double.IsNegative(Call(rt, math, "max", -0.0)), Is.True, "one argument comes back as it is");
        Assert.That(Call(rt, math, "max", 1.5, 4.0, 2.5, -9.0), Is.EqualTo(4));
        Assert.That(Call(rt, math, "min", 1.5, 4.0, 2.5, -9.0), Is.EqualTo(-9));
    }

    /// <summary>valueOf runs on every argument, left to right, also after an earlier one gave NaN.</summary>
    [Test]
    public void EveryArgumentIsConvertedInOrder()
    {
        var (rt, math) = Math0();
        var seen = new List<string>();
        var cls = rt.Bind(typeof(ValueOfProbe));
        AsObject V(string tag, double v)
        {
            var o = (ValueOfProbe)rt.Construct(cls, Array.Empty<object>());
            o.Tag = tag; o.Value = v; o.Seen = seen;
            return o;
        }
        foreach (int arity in new[] { 1, 2, 3, 4 })
            foreach (string n in new[] { "max", "min" })
            {
                seen.Clear();
                var args = new object[] { V("a", double.NaN), V("b", 2), V("c", 3), V("d", 4) }.Take(arity).ToArray();
                Assert.That(Call(rt, math, n, args), Is.NaN);
                Assert.That(seen, Is.EqualTo(new[] { "a", "b", "c", "d" }.Take(arity)), $"{n} with {arity} args");
            }
    }
}
