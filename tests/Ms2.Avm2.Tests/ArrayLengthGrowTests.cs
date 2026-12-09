using Ms2.Avm2;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// new Array(n) and a longer length (fl.motion's matrices make one per row of every colour filter) size the item list once:
/// one block of n, not the doublings 4, 8, 16, 32 that adding the holes one by one passed through. The holes stay
/// undefined, a shorter length still cuts, and writing past the end keeps the amortised growth.
/// </summary>
public class ArrayLengthGrowTests
{
    static (Runtime rt, AsClass arr) Arr()
    {
        var rt = new Runtime();
        Runtime.Current = rt;
        return (rt, rt.ArrayClass);
    }

    [Test]
    public void ArrayOfLengthIsSizedOnce()
    {
        var (rt, arr) = Arr();
        var a = (AsArray)rt.Construct(arr, new object[] { Rt.Box(20) });
        Assert.That(a.Length, Is.EqualTo(20));
        Assert.That(a.Items.Capacity, Is.EqualTo(20));
        Assert.That(a.Items, Has.All.SameAs(Rt.Undef));
        long bytes = Alloc.Least(() => { for (int i = 0; i < 1000; i++) rt.Construct(arr, new object[] { Rt.Box(20) }); });
        TestContext.WriteLine($"new Array(20): {bytes / 1000.0:F1} B");
    }

    [Test]
    public void LengthGrowsOnceAndCuts()
    {
        var (rt, arr) = Arr();
        var a = (AsArray)rt.Construct(arr, new object[] { Rt.Box(1), Rt.Box(2) });
        a.Length = 100;
        Assert.That(a.Items.Capacity, Is.EqualTo(100));
        Assert.That(a.Items[1], Is.EqualTo(2));
        Assert.That(a.Items[99], Is.SameAs(Rt.Undef));
        a.Length = 1;
        Assert.That(a.Items, Is.EqualTo(new object[] { 1 }));
        for (int i = 1; i < 1000; i++) rt.SetProperty(a, Name.Public(i.ToString()), Rt.Box(i));
        Assert.That(a.Length, Is.EqualTo(1000));
        Assert.That(a.Items.Capacity, Is.LessThan(2048), "writes past the end still double");
    }
}
