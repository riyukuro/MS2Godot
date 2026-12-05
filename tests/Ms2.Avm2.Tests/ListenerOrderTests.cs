using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// Listeners run by priority, highest first, and in the order they were added within one priority; adding the same listener
/// again keeps its first place (flash.events.EventDispatcher.addEventListener). A call from script that leaves out
/// useCapture and priority adds at priority 0. Rectangles compare by their four values and whether they are set.
/// </summary>
public class ListenerOrderTests
{
    static Runtime Started()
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
        return rt;
    }

    [Test]
    public void ListenersRunByPriorityThenByOrderAdded()
    {
        var rt = Started();
        var s = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
        var ran = new List<string>();
        AsFunction F(string tag) => new AsPlainFunction(rt, new NativeMethod(tag, (_, _) => { ran.Add(tag); return Rt.Undef; }));
        var a = F("a0"); var b = F("b5"); var c = F("c0"); var d = F("d-1"); var e = F("e5"); var g = F("g0");
        s.addEventListener("ping", a);
        s.addEventListener("ping", b, false, 5);
        s.addEventListener("ping", c);
        s.addEventListener("ping", d, false, -1);
        s.addEventListener("ping", e, false, 5);
        rt.CallProperty(s, Name.Public("addEventListener"), new object[] { "ping", g });
        s.addEventListener("ping", a, false, 9);
        s.dispatchEvent((AsEvent)rt.GetClass("flash.events.Event").Construct("ping"));
        Assert.That(ran, Is.EqualTo(new[] { "b5", "e5", "a0", "c0", "g0", "d-1" }));
        Assert.That(rt.Errors, Is.Empty);
    }

    [Test]
    public void RectanglesCompareByValue()
    {
        Assert.That(new RectD(1, 2, 3, 4).Equals(new RectD(1, 2, 3, 4)), Is.True);
        Assert.That(new RectD(1, 2, 3, 4).Equals((object)new RectD(1, 2, 3, 4)), Is.True);
        Assert.That(new RectD(1, 2, 3, 4).Equals(new RectD(1, 2, 3, 5)), Is.False);
        Assert.That(new RectD(0, 0, 0, 0).Equals(RectD.None), Is.False, "a set empty rectangle is not the unset one");
        Assert.That(RectD.None.Equals(default(RectD)), Is.True);
        Assert.That(new RectD(double.NaN, 0, 1, 1).Equals(new RectD(double.NaN, 0, 1, 1)), Is.True, "as the field-by-field compare it replaces");
        Assert.That(new RectD(1, 2, 3, 4).GetHashCode(), Is.EqualTo(new RectD(1, 2, 3, 4).GetHashCode()));
        RectD r = new(1, 2, 3, 4), q = new(1, 2, 3, 4);
        bool all = true;
        long bytes = Alloc.Least(() => { for (int i = 0; i < 1000; i++) all &= r.Equals(q); });
        Assert.That(all, Is.True);
        Assert.That(bytes, Is.EqualTo(0), "a compare does not box the values (a text field's size setters compare on every set)");
    }
}
