using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>The flash classes' members are described once per process; each runtime still has its own classes, constants and errors.</summary>
public class SharedMembersTests
{
    static Runtime New() { var rt = new Runtime(); Player.InstallFlash(rt); return rt; }

    /// <summary>What one more movie's runtime holds: 833 KB while each had its own bindings, closures and tables.</summary>
    [Test]
    public void OneMoreRuntimeIsSmall()
    {
        static long Held() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); return GC.GetTotalMemory(true); }
        New();
        long before = Held();
        var kept = Enumerable.Range(0, 20).Select(_ => New()).ToArray();
        long each = (Held() - before) / kept.Length;
        GC.KeepAlive(kept);
        TestContext.Out.WriteLine($"one runtime with the flash classes: {each} B");
        Assert.That(each, Is.LessThan(260_000));
    }

    [Test]
    public void TwoRuntimesShareTheMembersNotTheClasses()
    {
        Runtime a = New(), b = New();
        AsClass sa = a.GetClass("flash.display.Sprite"), sb = b.GetClass("flash.display.Sprite");
        Assert.That(sa, Is.Not.SameAs(sb));
        Assert.That(sa.InstanceTraits.FindPublic("addChild"), Is.SameAs(sb.InstanceTraits.FindPublic("addChild")));
        Assert.That(sa.InstanceTraits.All.Count(), Is.EqualTo(sb.InstanceTraits.All.Count()));
        // a trait one of them gets later is its own
        Runtime.Method(sa.InstanceTraits, "onlyHere", (_, _) => null);
        Assert.That(sb.InstanceTraits.FindPublic("onlyHere"), Is.Null);
        Assert.That(New().GetClass("flash.display.Sprite").InstanceTraits.FindPublic("onlyHere"), Is.Null);
        foreach (var name in new[] { "flash.events.MouseEvent", "flash.events.Event" })
        {
            AsClass ca = a.GetClass(name), cb = b.GetClass(name);
            Assert.That(ca.Slots, Is.EqualTo(cb.Slots).And.Not.Empty.And.Not.SameAs(cb.Slots), name);
        }
        Assert.That(b.GetProperty(b.GetClass("flash.events.MouseEvent"), Name.Public("CLICK")), Is.EqualTo("click"));
    }

    /// <summary>A wrong argument or object raises the error of the runtime the object is of, not of the one that described the class.</summary>
    [Test]
    public void AnErrorIsOfTheCallingRuntime()
    {
        Runtime first = New(), second = New();
        foreach (var rt in new[] { second, first })
        {
            var sprite = rt.GetClass("flash.display.Sprite").Construct();
            var add = rt.GetClass("flash.display.Sprite").InstanceTraits.FindPublic("addChild").Method;
            var wrong = Assert.Throws<AsThrow>(() => add.Invoke(sprite, new object[] { "text" }));
            Assert.That(((AsObject)wrong.Value).Class, Is.SameAs(rt.GetClass("TypeError")));
            var foreign = Assert.Throws<AsThrow>(() => add.Invoke(rt.GetClass("Object").Construct(), new object[] { sprite }));
            Assert.That(((AsObject)foreign.Value).Class, Is.SameAs(rt.GetClass("TypeError")));
        }
    }

    /// <summary>No description keeps a runtime: a closed movie's goes.</summary>
    [Test]
    public void AClosedRuntimeGoes()
    {
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static List<WeakReference> Made() => Enumerable.Range(0, 3).Select(_ => new WeakReference(New())).ToList();
        var made = Made();
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.That(made.Count(w => w.IsAlive), Is.Zero);
    }
}
