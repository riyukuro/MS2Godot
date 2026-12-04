using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// addedToStage and removedFromStage come from the player's event pool, as the broadcasts do: a timeline that places and
/// removes listening children allocates no event for them. What the pool must not change: the phases and order a parent's
/// capture listener and the child's own listener see, a child placed by a listener getting its own event, a re-dispatch
/// being a new event, and the traces still showing the constructor call a new event makes.
/// </summary>
public class StageEventPoolTests
{
    /// <summary>Bytes one add and remove of a listening sprite may cost (the old shape made two events: 2 x ~200 B).</summary>
    const long MaxCycleBytes = 64;

    static (Runtime rt, Player p) Started()
    {
        var rt = new Runtime();
        var layout = new JsonObject
        {
            ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 },
            ["symbols"] = new JsonObject(), ["root"] = new JsonObject { ["frames"] = 1 },
        };
        var p = new Player(rt, layout);
        Runtime.Current = rt;
        Assert.That(p.Start(), Is.True);
        return (rt, p);
    }

    static AsPlainFunction Native(Runtime rt, string tag, Action<AsEvent> f) =>
        new(rt, new NativeMethod(tag, (_, a) => { f((AsEvent)a[0]); return Rt.Undef; }, (_, e) => { f((AsEvent)e); return Rt.Undef; }));

    static T Make<T>(Runtime rt, string cls) where T : AsObject => (T)rt.GetClass(cls).Construct();

    [Test]
    public void PlacingAListeningChildMakesNoEvent()
    {
        var (rt, p) = Started();
        var holder = Make<AsSprite>(rt, "flash.display.Sprite");
        p.Stage.addChild(holder);
        var kid = Make<AsSprite>(rt, "flash.display.Sprite");
        int added = 0, removed = 0;
        kid.addEventListener("addedToStage", Native(rt, "added", _ => added++));
        kid.addEventListener("removedFromStage", Native(rt, "removed", _ => removed++));
        void Cycle() { holder.addChild(kid); holder.removeChild(kid); }
        for (int i = 0; i < 20; i++) Cycle();
        const int n = 200;
        long bytes = Alloc.Least(() => { for (int i = 0; i < n; i++) Cycle(); });
        TestContext.WriteLine($"stage events: {bytes / (double)n:F1} B per add and remove of a listening child");
        Assert.That(added, Is.EqualTo(removed).And.GreaterThanOrEqualTo(20 + n), "every add and remove heard");
        Assert.That(bytes / n, Is.LessThan(MaxCycleBytes));
    }

    [Test]
    public void CaptureThenTargetInTheirOrder()
    {
        var (rt, p) = Started();
        var holder = Make<AsSprite>(rt, "flash.display.Sprite");
        var kid = Make<AsSprite>(rt, "flash.display.Sprite");
        holder.addChild(kid);
        var seen = new List<string>();
        string Who(AsObject o) => o == holder ? "holder" : o == kid ? "kid" : "?";
        string Show(string tag, AsEvent e) => $"{tag} {e.type} {Who(e.target)} {Who(e.currentTarget)} {e.eventPhase}";
        holder.addEventListener("addedToStage", Native(rt, "hc", e => seen.Add(Show("hc", e))), true);
        holder.addEventListener("addedToStage", Native(rt, "hb", e => seen.Add(Show("hb", e))));
        kid.addEventListener("addedToStage", Native(rt, "k", e => seen.Add(Show("k", e))));
        holder.addEventListener("removedFromStage", Native(rt, "hr", e => seen.Add(Show("hr", e))), true);
        kid.addEventListener("removedFromStage", Native(rt, "kr", e => seen.Add(Show("kr", e))));
        p.Stage.addChild(holder);
        p.Stage.removeChild(holder);
        Assert.That(seen, Is.EqualTo(new[]
        {
            "hb addedToStage holder holder 2",          // the holder's own; its capture listener does not hear itself
            "hc addedToStage kid holder 1", "k addedToStage kid kid 2",
            "hr removedFromStage kid holder 1", "kr removedFromStage kid kid 2",
        }));
    }

    [Test]
    public void AChildPlacedByAListenerGetsItsOwnEvent()
    {
        var (rt, p) = Started();
        var a = Make<AsSprite>(rt, "flash.display.Sprite");
        var b = Make<AsSprite>(rt, "flash.display.Sprite");
        var seen = new List<string>();
        AsEvent inner = null;
        a.addEventListener("addedToStage", Native(rt, "a", e =>
        {
            p.Stage.addChild(b);
            seen.Add($"a {e.type} {(e.target == a)} {(e == inner ? "shared" : "own")}");
        }));
        b.addEventListener("addedToStage", Native(rt, "b", e => { inner = e; seen.Add($"b {e.type} {(e.target == b)}"); }));
        p.Stage.addChild(a);
        Assert.That(seen, Is.EqualTo(new[] { "b addedToStage True", "a addedToStage True own" }));
    }

    [Test]
    public void ARedispatchIsANewEvent()
    {
        var (rt, p) = Started();
        var a = Make<AsSprite>(rt, "flash.display.Sprite");
        var other = Make<AsEventDispatcher>(rt, "flash.events.EventDispatcher");
        AsEvent first = null, copy = null, later = null;
        a.addEventListener("addedToStage", Native(rt, "a", e =>
        {
            if (first == null) { first = e; other.dispatchEvent(e); } else later = e;
        }));
        other.addEventListener("addedToStage", Native(rt, "o", e => copy = e));
        p.Stage.addChild(a);
        p.Stage.removeChild(a);
        p.Stage.addChild(a);
        Assert.That(copy, Is.Not.Null.And.Not.SameAs(first));
        Assert.That((copy.type, copy.target), Is.EqualTo(("addedToStage", (AsObject)other)));
        Assert.That(later, Is.Not.SameAs(copy));
    }

    [Test]
    public void TracedRunsStillSeeTheEventConstructor()
    {
        var (rt, p) = Started();
        var a = Make<AsSprite>(rt, "flash.display.Sprite");
        a.addEventListener("addedToStage", Native(rt, "a", _ => { }));
        a.addEventListener("removedFromStage", Native(rt, "r", _ => { }));
        p.Stage.addChild(a); p.Stage.removeChild(a);   // the pool holds an event now
        var quiet = Make<AsSprite>(rt, "flash.display.Sprite");
        var seen = new List<string>();
        NativeMethod.Observer = (m, self, args) => { if (m.Name == "flash.events.Event/ctor") seen.Add($"{args[0]} {args[1]} {self is AsEvent}"); };
        try { p.Stage.addChild(a); p.Stage.removeChild(a); p.Stage.addChild(quiet); }
        finally { NativeMethod.Observer = null; }
        Assert.That(seen, Is.EqualTo(new[] { "addedToStage False True", "removedFromStage False True" }), "none for a child nobody listens to");
    }
}
