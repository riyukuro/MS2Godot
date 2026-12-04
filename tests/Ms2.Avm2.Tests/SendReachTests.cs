using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// A native event (addedToStage, removedFromStage, added ...) is made only when a listener hears it: an ancestor's capture
/// listener, the object's own listener, or an ancestor's bubble listener of a bubbling event. An ancestor that listens to a
/// non-bubbling event in the bubble phase (a clip's own addedToStage handler) does not make an event for every child a
/// timeline places under it; who hears what, and in which phase, stays the same.
/// </summary>
public class SendReachTests
{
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
    public void AnAncestorsBubbleListenerOfANonBubblingEventMakesNoEvent()
    {
        var (rt, p) = Started();
        var parent = Make<AsSprite>(rt, "flash.display.Sprite");
        p.Stage.addChild(parent);
        var heard = new List<string>();
        parent.addEventListener("addedToStage", Native(rt, "parent", e => heard.Add($"parent {e.eventPhase}")));
        var shape = Make<AsShape>(rt, "flash.display.Shape");
        parent.addChild(shape);
        Assert.That(heard, Is.Empty, "a bubble listener does not hear a child's addedToStage");
        long bytes = Alloc.Least(() =>
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) shape.Send("flash.events.Event", "addedToStage");
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
        TestContext.WriteLine($"100 addedToStage sends nobody hears: {bytes} B");
        Assert.That(bytes, Is.Zero);
        Assert.That(heard, Is.Empty);
        Assert.That(rt.Errors, Is.Empty);
    }

    [Test]
    public void TheListenersThatHearAnEventStillHearIt()
    {
        var (rt, p) = Started();
        var parent = Make<AsSprite>(rt, "flash.display.Sprite");
        p.Stage.addChild(parent);
        var shape = Make<AsShape>(rt, "flash.display.Shape");
        parent.addChild(shape);
        var heard = new List<string>();
        string Who(AsObject o) => o == shape ? "shape" : o == parent ? "parent" : "?";
        AsPlainFunction L(string tag) => Native(rt, tag, e => heard.Add($"{tag} {e.type} {Who(e.target)} {e.eventPhase}"));
        var cap = L("parent-capture");
        parent.addEventListener("addedToStage", cap, true);
        shape.Send("flash.events.Event", "addedToStage");
        Assert.That(heard, Is.EqualTo(new[] { "parent-capture addedToStage shape 1" }), "an ancestor's capture listener");
        heard.Clear();
        parent.removeEventListener("addedToStage", cap, true);
        var own = L("own");
        shape.addEventListener("removedFromStage", own);
        shape.Send("flash.events.Event", "removedFromStage");
        Assert.That(heard, Is.EqualTo(new[] { "own removedFromStage shape 2" }), "the object's own listener");
        heard.Clear();
        shape.removeEventListener("removedFromStage", own);
        shape.addEventListener("removedFromStage", L("own-capture"), true);
        shape.Send("flash.events.Event", "removedFromStage");
        Assert.That(heard, Is.Empty, "a capture listener on the target does not hear the target phase");
        parent.addEventListener("added", L("parent-bubble"));
        shape.Send("flash.events.Event", "added", true);
        Assert.That(heard, Is.EqualTo(new[] { "parent-bubble added shape 3" }), "an ancestor's bubble listener of a bubbling event");
        Assert.That(rt.Errors, Is.Empty);
    }
}
