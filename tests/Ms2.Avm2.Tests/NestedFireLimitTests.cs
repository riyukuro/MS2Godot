using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// A listener that dispatches its own event type on the same object runs inside the outer call of that object's listeners. A
/// chain that ends by itself (a formatter that sets the text it was sent, a list that skips a disabled row) runs to its end up
/// to <see cref="AsEventDispatcher.MaxNestedFires"/> deep with no error; a chain that never ends gets the VM's stack overflow
/// error once, output and ignored like any listener error (EventDispatcher::DispatchSingleEvent, sfr_as3_09.cpp), and the
/// outer calls go on.
/// </summary>
public class NestedFireLimitTests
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

    static AsEvent Event(Runtime rt, string type, bool bubbles) => (AsEvent)rt.GetClass("flash.events.Event").Construct(type, bubbles);

    /// <summary>A parent and its child; the parent's listener re-dispatches a bubbling event on the child, which bubbles back to
    /// it, until <paramref name="limit"/> runs (int.MaxValue: never stops). Returns the listener's runs and returns.</summary>
    static (int runs, int returned, AsSprite parent, AsSprite child, Runtime rt) Chain(int limit)
    {
        var (rt, p) = Started();
        var parent = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
        var child = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
        p.Stage.addChild(parent); parent.addChild(child);
        int runs = 0, returned = 0;
        parent.addEventListener("ping", new AsPlainFunction(rt, new NativeMethod("again", (_, a) =>
        {
            if (++runs < limit) child.dispatchEvent(Event(rt, "ping", true));
            returned++;
            return Rt.Undef;
        })));
        child.dispatchEvent(Event(rt, "ping", true));
        return (runs, returned, parent, child, rt);
    }

    [Test]
    public void AChainThatEndsAtTheLimitRunsWithoutAnError()
    {
        var (runs, returned, parent, _, rt) = Chain(AsEventDispatcher.MaxNestedFires);
        Assert.That(runs, Is.EqualTo(AsEventDispatcher.MaxNestedFires));
        Assert.That(returned, Is.EqualTo(runs));
        Assert.That(rt.Errors, Is.Empty);
        Assert.That(parent.ExecutionAborted, Is.False);
    }

    [Test]
    public void AChainThatNeverEndsGetsOneStackOverflowAndTheOuterCallsReturn()
    {
        var (runs, returned, parent, child, rt) = Chain(int.MaxValue);
        Assert.That(runs, Is.EqualTo(AsEventDispatcher.MaxNestedFires));
        Assert.That(returned, Is.EqualTo(runs), "every listener call that ran also returned");
        Assert.That(rt.Errors, Has.Count.EqualTo(1));
        Assert.That(rt.Errors[0], Does.Contain("Error #1023"));
        Assert.That(parent.ExecutionAborted, Is.True, "the object whose listener call overflowed is marked");
        Assert.That(child.ExecutionAborted, Is.False);
    }

    [Test]
    public void TheLimitCountsOneObjectAndOneType()
    {
        // the same depth over different objects or different types is not a re-entry of one listener list
        var (rt, p) = Started();
        var objs = new AsSprite[AsEventDispatcher.MaxNestedFires * 3];
        int runs = 0;
        for (int i = 0; i < objs.Length; i++)
        {
            objs[i] = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
            p.Stage.addChild(objs[i]);
        }
        for (int i = 0; i < objs.Length; i++)
        {
            int k = i;
            foreach (var type in new[] { "a", "b" })
                objs[k].addEventListener(type, new AsPlainFunction(rt, new NativeMethod("next", (_, a) =>
                {
                    runs++;
                    if (type == "a") objs[k].dispatchEvent(Event(rt, "b", false));
                    else if (k + 1 < objs.Length) objs[k + 1].dispatchEvent(Event(rt, "a", false));
                    return Rt.Undef;
                })));
        }
        objs[0].dispatchEvent(Event(rt, "a", false));
        Assert.That(runs, Is.EqualTo(objs.Length * 2));
        Assert.That(rt.Errors, Is.Empty);
    }
}
