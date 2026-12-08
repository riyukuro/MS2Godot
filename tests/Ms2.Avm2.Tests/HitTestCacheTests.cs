using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>The mouse walk's read-once data: a child list's clip-depth check and a shape symbol's hit paths.</summary>
public class HitTestCacheTests
{
    static (Runtime rt, Player p) Make()
    {
        var rt = new Runtime();
        var layout = new JsonObject { ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 }, ["symbols"] = new JsonObject(), ["root"] = new JsonObject() };
        return (rt, new Player(rt, layout));
    }

    static JsonObject Square(double x, double y, double w, double h, int layer = 0) => new()
    {
        ["kind"] = "shape",
        ["bounds"] = new JsonObject { ["x"] = x, ["y"] = y, ["w"] = w, ["h"] = h },
        ["paths"] = new JsonArray { new JsonObject { ["layer"] = layer, ["pts"] = new JsonArray(x, y, x + w, y, x + w, y + h, x, y + h) } },
    };

    [Test]
    public void AClipDepthSetAfterTheListWasReadStillMasks()
    {
        var (rt, p) = Make();
        var holder = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
        var mask = (AsShape)rt.GetClass("flash.display.Shape").Construct();
        mask.Symbol = Square(0, 0, 50, 100);
        var content = (AsShape)rt.GetClass("flash.display.Shape").Construct();
        content.Symbol = Square(0, 0, 100, 100);
        holder.addChild(mask);
        holder.addChild(content);
        mask.Depth = 1; content.Depth = 2;
        p.Stage.addChild(holder);

        Assert.That(p.HitTestShapes(75, 50), Is.True, "no mask: the content hits");
        Assert.That(holder.Children.HasClipDepth, Is.False);

        mask.ClipDepth = 2;
        Assert.That(p.HitTestShapes(75, 50), Is.False, "outside the mask now");
        Assert.That(p.HitTestShapes(25, 50), Is.True, "inside the mask");
        Assert.That(holder.Children.HasClipDepth, Is.True);

        holder.removeChild(mask);
        Assert.That(p.HitTestShapes(75, 50), Is.True);
        Assert.That(holder.Children.HasClipDepth, Is.False);
    }

    [Test]
    public void AClipDepthSetAfterAMoveMasksInTheNewParent()
    {
        var (rt, p) = Make();
        var first = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
        var second = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
        var mask = (AsShape)rt.GetClass("flash.display.Shape").Construct();
        mask.Symbol = Square(0, 0, 50, 100);
        var content = (AsShape)rt.GetClass("flash.display.Shape").Construct();
        content.Symbol = Square(0, 0, 100, 100);
        first.addChild(mask);
        second.addChild(content);
        p.Stage.addChild(first);
        p.Stage.addChild(second);
        Assert.That(p.HitTestShapes(75, 50), Is.True, "both lists read, no mask yet");

        // moved, read again, and only then made a mask: the new parent's list must see it
        second.addChildAt(mask, 0);
        mask.Depth = 1; content.Depth = 2;
        Assert.That(p.HitTestShapes(75, 50), Is.True, "still no mask after the move");
        mask.ClipDepth = 2;
        Assert.That(p.HitTestShapes(75, 50), Is.False, "outside the mask in the new parent");
        Assert.That(p.HitTestShapes(25, 50), Is.True, "inside the mask in the new parent");
    }

    [Test]
    public void ShapeHitReadsBoundsPathsLayersAndBitmaps()
    {
        var sym = Square(0, 0, 10, 10);
        Assert.That(Player.ShapeDefHit(sym, 5, 5, true), Is.True);
        Assert.That(Player.ShapeDefHit(sym, 5, 5, true), Is.True, "the second read comes from the cache");
        Assert.That(Player.ShapeDefHit(sym, 15, 5, true), Is.False, "outside the bounds");

        // inside the bounds, outside the path: only the bounds answer when shapes are not asked
        var tri = new JsonObject
        {
            ["bounds"] = new JsonObject { ["x"] = 0, ["y"] = 0, ["w"] = 10, ["h"] = 10 },
            ["paths"] = new JsonArray
            {
                new JsonObject { ["layer"] = 0, ["pts"] = new JsonArray(0.0, 0.0, 10.0, 0.0, 0.0, 10.0) },
                new JsonObject { ["layer"] = 0 },
                new JsonObject { ["layer"] = 1, ["pts"] = new JsonArray(0.0, 0.0, 10.0, 0.0, 0.0, 10.0) },
                new JsonObject { ["layer"] = 1, ["pts"] = new JsonArray(0.0, 0.0, 10.0, 0.0, 0.0, 10.0) },
            },
        };
        Assert.That(Player.ShapeDefHit(tri, 2, 2, true), Is.True, "inside layer 0's path");
        Assert.That(Player.ShapeDefHit(tri, 9, 9, true), Is.False);
        Assert.That(Player.ShapeDefHit(tri, 9, 9, false), Is.True);

        var bmp = new JsonObject { ["bounds"] = new JsonObject { ["x"] = 0, ["y"] = 0, ["w"] = 10, ["h"] = 10 }, ["bitmaps"] = new JsonArray(1) };
        Assert.That(Player.ShapeDefHit(bmp, 9, 9, true), Is.True, "a bitmap fill hits by its bounds");
        Assert.That(Player.ShapeDefHit(new JsonObject { ["bounds"] = new JsonObject { ["x"] = 0, ["y"] = 0, ["w"] = 10, ["h"] = 10 } }, 5, 5, true), Is.False, "no paths");
    }
}
