using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// AvmDisplayObjContainer::RemoveChild / RemoveChildAt (@0x142522570, @0x1425226a0) take the entry off the display list
/// before AvmDisplayObj::OnRemoved sends "removed" and "removedFromStage", and clear the parent after them. A listener
/// so sees the container without the child while the child still names its parent and still reaches the stage.
/// The kill counter's "removed" handler hides its holder only when it is empty (numChildren 0), and that hide is what
/// later restarts the reused effect's particles when the holder is shown again.
/// </summary>
public class RemovedEventOrderTests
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

    [TestCase(false), TestCase(true)]
    public void ARemovedListenerSeesTheContainerWithoutTheChild(bool byIndex)
    {
        var (rt, p) = Started();
        var holder = Make<AsSprite>(rt, "flash.display.Sprite");
        p.Stage.addChild(holder);
        var kid = Make<AsSprite>(rt, "flash.display.Sprite");
        var other = Make<AsSprite>(rt, "flash.display.Sprite");
        holder.addChild(other);
        holder.addChild(kid);
        var seen = new List<string>();
        holder.addEventListener("removed", Native(rt, "hr", e =>
        {
            if (e.target != kid) return;
            seen.Add($"removed children {holder.numChildren} parent {(kid.parent == holder ? "holder" : "none")}");
        }));
        kid.addEventListener("removedFromStage", Native(rt, "kr", _ =>
            seen.Add($"removedFromStage children {holder.numChildren} parent {(kid.parent == holder ? "holder" : "none")} stage {kid.stage != null}")));
        if (byIndex) holder.removeChildAt(1); else holder.removeChild(kid);
        Assert.That(seen, Is.EqualTo(new[]
        {
            "removed children 1 parent holder",
            "removedFromStage children 1 parent holder stage True",
        }));
        Assert.That(kid.parent, Is.Null);
        Assert.That(holder.numChildren, Is.EqualTo(1));
    }

    [Test]
    public void ARemovedListenerThatEmptiesItsHolderCanHideIt()
    {
        var (rt, p) = Started();
        var holder = Make<AsSprite>(rt, "flash.display.Sprite");
        p.Stage.addChild(holder);
        var kid = Make<AsSprite>(rt, "flash.display.Sprite");
        holder.addChild(kid);
        holder.addEventListener("removed", Native(rt, "hide", _ => holder.visible = holder.numChildren > 0));
        holder.removeChild(kid);
        Assert.That(holder.visible, Is.False, "the last child gone: the handler reads an empty holder");
    }

    /// <summary>
    /// RemoveChild finds no index for a child that is not in the list and returns with no events (sfr_as3_18.cpp:3330-3405).
    /// The child still names its container while "removed" runs, so a listener that removes it again, or adds it to another
    /// container (which removes it from its old parent first), reaches the container with a child already gone: one
    /// "removed" only. The guard stops the listener after 5 calls so a repeat fails the test instead of the run.
    /// </summary>
    [TestCase(false), TestCase(true)]
    public void ARemovedListenerThatMovesTheChildAgainGetsOneEvent(bool toOther)
    {
        var (rt, p) = Started();
        var holder = Make<AsSprite>(rt, "flash.display.Sprite");
        var other = Make<AsSprite>(rt, "flash.display.Sprite");
        p.Stage.addChild(holder);
        p.Stage.addChild(other);
        var kid = Make<AsSprite>(rt, "flash.display.Sprite");
        holder.addChild(kid);
        int removed = 0;
        holder.addEventListener("removed", Native(rt, "again", e =>
        {
            if (e.target != kid || ++removed > 5) return;
            if (toOther) other.addChild(kid); else holder.removeChild(kid);
        }));
        holder.removeChild(kid);
        Assert.That(removed, Is.EqualTo(1));
        Assert.That(holder.numChildren, Is.EqualTo(0));
        Assert.That(other.numChildren, Is.EqualTo(toOther ? 1 : 0), "the moved child is in the other container's list");
    }
}
