using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// A display object keeps its bounds (AsDisplayObject.MemoBounds) until an input of them changes. The UI views point-test
/// the cursor several times a frame, and each test used to make the bounds of the whole display list again. These count
/// the bounds made (BoundsMemo.Made): none when nothing changed, only the changed path when one leaf changed, and check
/// that every input of the bounds ends the kept answer (the answer equals the one made with nothing kept).
/// </summary>
public class KeptBoundsTests
{
    static (Runtime rt, Player p) Empty()
    {
        var rt = new Runtime();
        var layout = new JsonObject { ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 }, ["symbols"] = new JsonObject(), ["root"] = new JsonObject() };
        var p = new Player(rt, layout);
        Runtime.Current = rt;
        return (rt, p);
    }

    static AsSprite Sprite(Runtime rt) => (AsSprite)rt.GetClass("flash.display.Sprite").Construct();

    /// <summary>Ten branches of stage / outer / inner / leaf, each leaf a 40 px square; returns the leaves.</summary>
    static List<AsSprite> Tree(Runtime rt, Player p)
    {
        var leaves = new List<AsSprite>();
        for (int i = 0; i < 10; i++)
        {
            var leaf = Sprite(rt);
            leaf.graphics.beginFill(0xffffff); leaf.graphics.drawRect(0, 0, 40, 40);
            AsSprite outer = Sprite(rt), inner = Sprite(rt);
            inner.addChild(leaf); outer.addChild(inner); outer.x = i * 60;
            p.Stage.addChild(outer);
            leaves.Add(leaf);
        }
        return leaves;
    }

    static RectD Fresh(AsDisplayObject o)
    {
        BoundsMemo.Off = true;
        try { return o.LocalBounds(); }
        finally { BoundsMemo.Off = false; }
    }

    [Test]
    public void RepeatedPointTestsMakeNoBoundsAgain()
    {
        var (rt, p) = Empty();
        Tree(rt, p);
        p.HitTestShapes(10, 10);
        long made = BoundsMemo.Made;
        for (int i = 0; i < 50; i++) p.HitTestShapes(10 + i, 10);
        TestContext.WriteLine($"bounds made in 50 point tests of an unchanged list: {BoundsMemo.Made - made}");
        Assert.That(BoundsMemo.Made - made, Is.EqualTo(0));
    }

    [Test]
    public void AChangeMakesOnlyItsPathAgain()
    {
        var (rt, p) = Empty();
        var leaves = Tree(rt, p);
        p.HitTestShapes(10, 10);
        long made = BoundsMemo.Made;
        leaves[3].x = 5;
        // inside the moved leaf, off its edge: the shape test does not count a point on a vertical edge (CrossProduct > 0)
        Assert.That(p.HitTestShapes(190, 10), Is.True);
        // the leaf, its inner and outer sprites and the stage; the other nine branches are kept
        TestContext.WriteLine($"bounds made after one leaf moved: {BoundsMemo.Made - made}");
        Assert.That(BoundsMemo.Made - made, Is.EqualTo(4));
        Assert.That(p.Stage.MemoBounds(), Is.EqualTo(Fresh(p.Stage)));
    }

    [Test]
    public void EveryInputEndsTheKeptBounds()
    {
        var (rt, p) = Empty();
        var leaves = Tree(rt, p);
        var shared = (AsBitmapData)rt.GetClass("flash.display.BitmapData").Construct(Rt.Box(30), Rt.Box(30));
        var bmp = (AsBitmap)rt.GetClass("flash.display.Bitmap").Construct(shared);
        ((AsContainer)leaves[0].Parent).addChild(bmp);
        var button = (AsSimpleButton)rt.GetClass("flash.display.SimpleButton").Construct();
        var up = Sprite(rt); var upLeaf = Sprite(rt); up.addChild(upLeaf);
        upLeaf.graphics.beginFill(0xff); upLeaf.graphics.drawRect(0, 0, 10, 10);
        button.upState = up;
        leaves[1].addChild(button);
        var text = (AsTextField)rt.GetClass("flash.text.TextField").Construct();
        leaves[2].addChild(text);

        var steps = new (string Name, Action Change)[]
        {
            ("matrix", () => leaves[0].x = 300),
            ("scale", () => leaves[5].scaleX = 3),
            ("drawn rect", () => { leaves[1].graphics.beginFill(0); leaves[1].graphics.drawRect(-50, -50, 10, 10); }),
            ("path only", () => { leaves[4].graphics.lineStyle(Rt.Box(2)); leaves[4].graphics.moveTo(0, 0); leaves[4].graphics.lineTo(-90, 500); }),
            ("graphics clear", () => leaves[4].graphics.clear()),
            ("child added", () => leaves[6].addChild(Sprite(rt)).Let(s => ((AsSprite)s).graphics.Let(g => { g.beginFill(0); g.drawRect(0, 0, 400, 1); }))),
            ("child removed", () => leaves[6].removeChildAt(0)),
            ("shared bitmap data size", () => shared.width = 900),
            ("bitmap data replaced", () => bmp.bitmapData = (AsBitmapData)rt.GetClass("flash.display.BitmapData").Construct(Rt.Box(5), Rt.Box(700))),
            ("button state child", () => upLeaf.x = -200),
            ("button hit state", () => button.hitTestState = leaves[9]),
            ("hit state that has a parent drawn", () => { leaves[9].graphics.beginFill(0); leaves[9].graphics.drawRect(0, 0, 1000, 1000); }),
            ("text width", () => text.width = 640),
            ("text height", () => text.height = 333),
            ("stage child removed", () => p.Stage.removeChildAt(0)),
        };
        foreach (var (name, change) in steps)
        {
            var before = p.Stage.MemoBounds();
            Assert.That(before, Is.EqualTo(Fresh(p.Stage)), name + " (before)");
            change();
            var kept = p.Stage.MemoBounds();
            var fresh = Fresh(p.Stage);
            TestContext.WriteLine($"{name}: {before} -> {kept}");
            Assert.That(kept, Is.EqualTo(fresh), name);
        }
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>
    /// A button's state object stays the button's (its changes reach the button) while it is still one of the states:
    /// one object given as both the up and the hit state keeps the hit state's bounds current after the up state is
    /// given another object.
    /// </summary>
    [Test]
    public void AStateKeptInAnotherSlotStaysTheButtons()
    {
        var (rt, p) = Empty();
        var button = (AsSimpleButton)rt.GetClass("flash.display.SimpleButton").Construct();
        var both = Sprite(rt);
        both.graphics.beginFill(0xff); both.graphics.drawRect(0, 0, 10, 10);
        button.upState = both; button.hitTestState = both;
        p.Stage.addChild(button);
        button.upState = Sprite(rt);
        Assert.That(p.Stage.MemoBounds(), Is.EqualTo(Fresh(p.Stage)), "before");
        both.x = 500;
        Assert.That(p.Stage.MemoBounds(), Is.EqualTo(Fresh(p.Stage)), "the hit state moved");
        Assert.That(p.HitTestShapes(505, 5), Is.True, "the point over the moved hit state");
        Assert.That(rt.Errors, Is.Empty);
    }
}

static class KeptBoundsTestsExt
{
    public static T Let<T>(this T v, Action<T> a) { a(v); return v; }
}
