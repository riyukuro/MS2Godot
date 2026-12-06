using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// What a dropped movie leaves behind: an unloaded object's broadcast listeners of both phases go with it (an enterFrame
/// added with useCapture kept the object on the player's broadcast list), and each runtime keeps its own
/// ApplicationDomain.currentDomain (one shared one was made again at each switch between runtimes).
/// </summary>
public class ListenerReleaseTests
{
    static (Runtime Rt, Player P) Started()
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

    [Test]
    public void RemovingEveryListenerTakesTheObjectOffTheBroadcastsOfBothPhases()
    {
        var (rt, p) = Started();
        var bubble = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
        var capture = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
        var f = new AsPlainFunction(rt, new NativeMethod("f", (_, _) => Rt.Undef));
        bubble.addEventListener("enterFrame", f);
        capture.addEventListener("enterFrame", f, true);
        capture.addEventListener("render", f, true);
        Assert.That(p.Hears("enterFrame", bubble) && p.Hears("enterFrame", capture) && p.Hears("render", capture), Is.True);
        bubble.RemoveAllListeners();
        capture.RemoveAllListeners();
        Assert.That(p.Hears("enterFrame", bubble), Is.False);
        Assert.That(p.Hears("enterFrame", capture), Is.False, "a capture enterFrame listener kept the object on the broadcast");
        Assert.That(p.Hears("render", capture), Is.False);
    }

    [Test]
    public void EachRuntimeKeepsItsOwnCurrentDomain()
    {
        var (a, _) = Started();
        var domainA = AsApplicationDomain.currentDomain;
        var (b, _) = Started();
        var domainB = AsApplicationDomain.currentDomain;
        Assert.That(domainB, Is.Not.SameAs(domainA));
        Assert.That(domainB.Class.Runtime, Is.SameAs(b));
        Runtime.Current = a;
        Assert.That(AsApplicationDomain.currentDomain, Is.SameAs(domainA), "the first runtime's domain was made again");
        Runtime.Current = b;
        Assert.That(AsApplicationDomain.currentDomain, Is.SameAs(domainB));
    }
}
