using Ms2.Avm2;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// A subclass's trait table starts as a copy of its base's, and every dialog open builds the flash classes again, so the
/// copy is paid on each open. The copy shares the base's binding arrays; an override or a new trait on either side must
/// still leave the other table as it was.
/// </summary>
public class TraitTableCopyTests
{
    static Binding Method(Ns ns, string local) => new() { Ns = ns, Local = local, Kind = BindingKind.Method };

    static TraitTable Base(int traits)
    {
        var t = new TraitTable();
        for (int i = 0; i < traits; i++) t.Set(Method(Ns.Public, "m" + i));
        t.AddSlot(Ns.Public, "s", 0, 1, null, false);
        return t;
    }

    [Test]
    public void AnOverrideOrANewTraitOnOneSideLeavesTheOtherAsItWas()
    {
        var other = Ns.Get(NsKind.Private, "p");
        var b = Base(3);
        var inherited = b.FindPublic("m1");
        var d = new TraitTable(b);
        var over = Method(Ns.Public, "m1");
        d.Set(over);                          // override in the subclass
        d.Set(Method(other, "m2"));           // a second namespace under an inherited local name
        d.AddSlot(Ns.Public, "t", 0, 2, null, false);
        Assert.That(d.FindPublic("m1"), Is.SameAs(over));
        Assert.That(b.FindPublic("m1"), Is.SameAs(inherited));
        Assert.That(b.Find(new Name("m2", new[] { other })), Is.Null);
        Assert.That(d.Find(new Name("m2", new[] { other })), Is.Not.Null);
        Assert.That(b.FindPublic("t"), Is.Null);
        Assert.That((b.SlotCount, d.SlotCount), Is.EqualTo((1, 2)));

        var later = Method(Ns.Public, "m0");
        b.Set(later);                         // the base changed after the copy
        Assert.That(d.FindPublic("m0"), Is.Not.SameAs(later));
        Assert.That(d.All.Count(), Is.EqualTo(6));
        Assert.That(b.All.Count(), Is.EqualTo(4));
    }

    [Test]
    public void ACopyDoesNotCopyEachBindingArray()
    {
        var b = Base(500);
        new TraitTable(b);
        long bytes = Alloc.Least(() => new TraitTable(b));
        TestContext.WriteLine($"copy of a 501-trait table: {bytes} B");
        // 14896 B (Release); a new array per local name and a growing map was 64352 B
        Assert.That(bytes, Is.LessThan(20_000));
    }
}
