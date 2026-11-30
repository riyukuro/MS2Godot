using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Swf.Abc;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// The broadcast events (enterFrame, frameConstructed, exitFrame, render) a player sends to each listener object come from a
/// pool, and a one-argument call into an ABC body passes its argument in a reused array. A frame with native listeners
/// allocates nothing; what the pool must not change: a dispatch inside a handler gets its own event, a stop does not reach
/// the next object, a clone or a re-dispatch is a new event, and a pooled event holds no object once its dispatch is over.
/// </summary>
public class FrameEventPoolTests
{
    static (Runtime rt, Player p) Started()
    {
        var rt = new Runtime();
        var layout = new JsonObject
        {
            ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 },
            ["symbols"] = new JsonObject(), ["root"] = new JsonObject { ["frames"] = 4 },
        };
        var p = new Player(rt, layout);
        Runtime.Current = rt;
        Assert.That(p.Start(), Is.True);
        ((AsMovieClip)p.Root).stop();
        return (rt, p);
    }

    static AsPlainFunction Native(Runtime rt, string tag, Action<AsEvent> f) =>
        new(rt, new NativeMethod(tag, (_, a) => { f((AsEvent)a[0]); return Rt.Undef; }, (_, e) => { f((AsEvent)e); return Rt.Undef; }));

    static T Make<T>(Runtime rt, string cls) where T : AsObject => (T)rt.GetClass(cls).Construct();

    [Test]
    public void BroadcastFrameAllocatesNothing()
    {
        var (rt, p) = Started();
        int heard = 0;
        var f = Native(rt, "heard", _ => heard++);
        for (int i = 0; i < 4; i++)
        {
            var sp = Make<AsSprite>(rt, "flash.display.Sprite");
            p.Stage.addChild(sp);
            foreach (var t in new[] { "enterFrame", "frameConstructed", "exitFrame", "render" }) sp.addEventListener(t, f);
        }
        p.Frame(false);
        Assert.That(heard, Is.EqualTo(12), "enterFrame, frameConstructed and exitFrame to 4 objects");
        p.Stage.invalidate();
        p.Frame(false);
        Assert.That(heard, Is.EqualTo(28), "and render once the stage is invalidated");
        const int n = 200;
        long bytes = Alloc.Least(() => { for (int i = 0; i < n; i++) p.Frame(false); });
        TestContext.WriteLine($"frame: {bytes / (double)n:F1} B per frame to 4 objects x 3 broadcast events");
        Assert.That(bytes, Is.EqualTo(0));
    }

    [Test]
    public void NestedDispatchKeepsItsOwnEvent()
    {
        // an enterFrame handler that runs a goto (BaseSlot.updateCooldownData) sends frameConstructed and exitFrame inside
        // it; a frameConstructed handler that runs a goto sends frameConstructed again inside it
        var (rt, p) = Started();
        var mc = Make<AsMovieClip>(rt, "flash.display.MovieClip");
        var other = Make<AsSprite>(rt, "flash.display.Sprite");
        p.Stage.addChild(mc); p.Stage.addChild(other);
        var outer = new List<string>();
        var inner = new List<AsEvent>();
        int depth = 0;
        string Show(AsEvent e) => $"{e.type} {(e.target == mc ? "mc" : e.target == other ? "other" : "?")} {(e.currentTarget == e.target ? "cur" : "-")} {e.eventPhase}";
        void Goto(AsEvent e)
        {
            inner.Clear();
            depth++;
            p.Call(mc, "gotoAndStop", new object[] { 1 });
            depth--;
            outer.Add(Show(e) + (inner.Contains(e) ? " shared" : ""));
        }
        other.addEventListener("enterFrame", Native(rt, "cross", Goto));
        mc.addEventListener("frameConstructed", Native(rt, "same", e =>
        {
            if (depth > 0) { inner.Add(e); outer.Add("in " + Show(e)); return; }
            Goto(e);
        }));
        mc.addEventListener("exitFrame", Native(rt, "exit", e => { if (depth > 0) { inner.Add(e); outer.Add("in " + Show(e)); } }));
        p.Frame(false);
        Assert.That(outer, Is.EqualTo(new[]
        {
            "in frameConstructed mc cur 2", "in exitFrame mc cur 2", "enterFrame other cur 2",      // the goto in enterFrame
            // the goto in frameConstructed: the frame's own exitFrame (the queue is shared, so the goto drains it), then
            // the goto's frameConstructed and exitFrame
            "in exitFrame mc cur 2", "in frameConstructed mc cur 2", "in exitFrame mc cur 2", "frameConstructed mc cur 2",
        }));
    }

    [Test]
    public void StopImmediatePropagationStaysWithItsObject()
    {
        var (rt, p) = Started();
        var a = Make<AsSprite>(rt, "flash.display.Sprite");
        var b = Make<AsSprite>(rt, "flash.display.Sprite");
        p.Stage.addChild(a); p.Stage.addChild(b);
        var seen = new List<string>();
        a.addEventListener("enterFrame", Native(rt, "a1", e => { seen.Add("a1"); e.stopImmediatePropagation(); }));
        a.addEventListener("enterFrame", Native(rt, "a2", _ => seen.Add("a2")));
        b.addEventListener("enterFrame", Native(rt, "b", _ => seen.Add("b")));
        p.Frame(false);
        p.Frame(false);
        Assert.That(seen, Is.EqualTo(new[] { "a1", "b", "a1", "b" }));
    }

    [Test]
    public void CloneAndRedispatchAreNewEvents()
    {
        var (rt, p) = Started();
        var a = Make<AsSprite>(rt, "flash.display.Sprite");
        var b = Make<AsSprite>(rt, "flash.display.Sprite");
        p.Stage.addChild(a); p.Stage.addChild(b);
        AsEvent first = null, clone = null, redispatched = null, second = null;
        bool inside = false;
        a.addEventListener("enterFrame", Native(rt, "a", e =>
        {
            if (first == null) first = e; else second = e;
            if (clone != null) return;
            clone = (AsEvent)rt.CallProperty(e, Name.Public("clone"), Array.Empty<object>());
            inside = true;
            b.dispatchEvent(e);
            inside = false;
        }));
        b.addEventListener("enterFrame", Native(rt, "b", e => { if (inside) redispatched = e; }));
        p.Frame(false);
        p.Frame(false);
        Assert.That(clone, Is.Not.SameAs(first));
        Assert.That(redispatched, Is.Not.Null.And.Not.SameAs(first).And.Not.SameAs(clone));
        Assert.That(second, Is.Not.SameAs(clone).And.Not.SameAs(redispatched));
        Assert.That((clone.type, clone.target), Is.EqualTo(("enterFrame", (AsObject)null)), "a clone is not dispatched");
        Assert.That((redispatched.type, redispatched.target), Is.EqualTo(("enterFrame", (AsObject)b)), "the re-dispatched copy keeps its target");
    }

    [Test]
    public void PooledEventHoldsNoDispatcher()
    {
        var (rt, p) = Started();
        var gone = ListenOnceThenDrop(rt, p);
        for (int i = 0; i < 3 && gone.IsAlive; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        Assert.That(gone.IsAlive, Is.False, "the pooled event let go of the object it was sent to");
        GC.KeepAlive(p);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference ListenOnceThenDrop(Runtime rt, Player p)
    {
        var d = Make<AsEventDispatcher>(rt, "flash.events.EventDispatcher");
        var f = Native(rt, "f", _ => { });
        d.addEventListener("enterFrame", f);
        p.Frame(false);
        d.removeEventListener("enterFrame", f);
        return new WeakReference(d);
    }

    [Test]
    public void TracedRunsStillSeeTheEventConstructor()
    {
        // the equivalence traces list every native call; a pooled event shows the constructor call a new one makes
        var (rt, p) = Started();
        var sp = Make<AsSprite>(rt, "flash.display.Sprite");
        p.Stage.addChild(sp);
        sp.addEventListener("enterFrame", Native(rt, "f", _ => { }));
        var seen = new List<string>();
        NativeMethod.Observer = (m, self, a) => { if (m.Name == "flash.events.Event/ctor") seen.Add($"{a[0]} {a[1]} {self is AsEvent}"); };
        try { for (int i = 0; i < 3; i++) p.Frame(false); }
        finally { NativeMethod.Observer = null; }
        Assert.That(seen, Is.EqualTo(Enumerable.Repeat("enterFrame False True", 3)));
    }

    // ---- one argument into an ABC body ----------------------------------------------------------------------------------

    /// <summary>Two methods of one parameter: 0 returns nothing, 1 returns its arguments array.</summary>
    static (Runtime rt, AbcMethod plain, AbcMethod args) Bodies()
    {
        var abc = new AbcFile
        {
            Ints = new int[1], Uints = new uint[1], Doubles = new double[1], Strings = new[] { "" },
            Namespaces = new[] { new Namespace { Name = "*" } }, NsSets = new[] { Array.Empty<int>() },
            Multinames = new[] { new Multiname { Kind = 0, Name = "*" } },
            Methods = new[]
            {
                new MethodInfo { Index = 0, ParamCount = 1, ParamTypes = new[] { 0 },
                    Body = new MethodBody { Method = 0, MaxStack = 1, LocalCount = 2, MaxScopeDepth = 1, Code = new byte[] { 0x47 } } },
                new MethodInfo { Index = 1, ParamCount = 1, ParamTypes = new[] { 0 }, Flags = 1,
                    Body = new MethodBody { Method = 1, MaxStack = 1, LocalCount = 3, MaxScopeDepth = 1, Code = new byte[] { 0xD2, 0x48 } } },
            },
            Instances = Array.Empty<InstanceInfo>(), Classes = Array.Empty<ClassInfo>(), Scripts = Array.Empty<ScriptInfo>(),
            Hash = "invoke1-pool-test",
        };
        var rt = new Runtime();
        Runtime.Current = rt;
        var ctx = new AbcContext(rt, abc, "test");
        return (rt, (AbcMethod)ctx.Method(0, null, null), (AbcMethod)ctx.Method(1, null, null));
    }

    [Test]
    public void OneArgumentCallIntoABodyAllocatesNoArray()
    {
        var (rt, plain, _) = Bodies();
        var f = new AsPlainFunction(rt, plain);
        object arg = "x";
        var one = new object[] { arg };
        f.Call1(null, arg); f.Call(null, one);
        const int n = 1000;
        long call = Alloc.Least(() => { for (int i = 0; i < n; i++) f.Call(null, one); });
        long call1 = Alloc.Least(() => { for (int i = 0; i < n; i++) f.Call1(null, arg); });
        TestContext.WriteLine($"Call with a held array: {call / (double)n:F1} B, Call1: {call1 / (double)n:F1} B per call");
        Assert.That(call1, Is.LessThanOrEqualTo(call));
    }

    [Test]
    public void ArgumentsArrayIsTheBodysOwn()
    {
        var (rt, _, args) = Bodies();
        var f = new AsPlainFunction(rt, args);
        var a1 = (AsArray)f.Call1(null, "first");
        var a2 = (AsArray)f.Call1(null, "second");
        Assert.That((a1.Items[0], a2.Items[0]), Is.EqualTo(("first", "second")));
        Assert.That(a1.Items.Count, Is.EqualTo(1), "a later call does not reach an array an earlier one made");
    }

    [Test]
    public void ANativeBodyStillGetsItsOwnArray()
    {
        // a method the movie declares native (no body) and a scaleform.gfx body the runtime replaces: either native may
        // keep its argument array, so neither may get the reused one
        var abc = new AbcFile
        {
            Ints = new int[1], Uints = new uint[1], Doubles = new double[1], Strings = new[] { "" },
            Namespaces = new[] { new Namespace { Name = "*" } }, NsSets = new[] { Array.Empty<int>() },
            Multinames = new[] { new Multiname { Kind = 0, Name = "*" } },
            Methods = new[]
            {
                new MethodInfo { Index = 0, ParamCount = 1, ParamTypes = new[] { 0 } },
                new MethodInfo { Index = 1, ParamCount = 1, ParamTypes = new[] { 0 },
                    Body = new MethodBody { Method = 1, MaxStack = 1, LocalCount = 2, MaxScopeDepth = 1, Code = new byte[] { 0x47 } } },
            },
            Instances = Array.Empty<InstanceInfo>(), Classes = Array.Empty<ClassInfo>(), Scripts = Array.Empty<ScriptInfo>(),
            Hash = "invoke1-native-test",
        };
        var rt = new Runtime();
        Runtime.Current = rt;
        var ctx = new AbcContext(rt, abc, "test");
        var gfx = new AsClass { Runtime = rt, Name = "scaleform.gfx.Probe", LocalName = "Probe", Ns = Ns.Public };
        var declared = (AbcMethod)ctx.Method(0, null, null);
        var replaced = (AbcMethod)ctx.Method(1, null, gfx);
        var kept = new List<object[]>();
        foreach (var m in new[] { declared, replaced }) rt.Natives[m.Name] = new NativeMethod(m.Name, (_, a) => { kept.Add(a); return Rt.Undef; });
        foreach (var m in new[] { declared, replaced })
        {
            var f = new AsPlainFunction(rt, m);
            f.Call1(null, "first");
            f.Call1(null, "second");   // the second call resolves the native once more, past the first-call path
        }
        Assert.That(kept.Select(a => a[0]), Is.EqualTo(new[] { "first", "second", "first", "second" }));
        Assert.That(kept.Distinct().Count(), Is.EqualTo(4), "each call's array is the native's own");
    }
}
