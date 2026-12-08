using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>The mouse walk's read-once data: a child list's clip-depth check.</summary>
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

        Assert.That(holder.Children.HasClipDepth, Is.False);
        Assert.That(p.HitTestShapes(75, 50), Is.True, "no mask: the content hits");

        mask.ClipDepth = 2;
        Assert.That(holder.Children.HasClipDepth, Is.True);
        Assert.That(p.HitTestShapes(75, 50), Is.False, "outside the mask now");
        Assert.That(p.HitTestShapes(25, 50), Is.True, "inside the mask");

        holder.removeChild(mask);
        Assert.That(holder.Children.HasClipDepth, Is.False);
        Assert.That(p.HitTestShapes(75, 50), Is.True);
    }
}
