using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// The mouse target under a stage point in a scaled and moved container of isometric tiles, as on the world map: a tile is a
/// sprite holding a diamond shape, and neighbouring tiles' bounding rectangles overlap where the diamonds do not. The client
/// tests a shape from the movie data by its fills (GetTopMostMouseEntityDef, sfr_gfx_06.cpp:599), a script mask by its
/// shape and a hit area by its own shapes (DisplayObjContainer::GetTopMostMouseEntity, sfr_gfx_06d.cpp:318 and :425). The
/// expected answers below are that math: stage point to the layer's space through its matrix, then the diamond test.
/// </summary>
public class MouseShapeHitTests
{
    const double LayerX = 37, LayerY = 100, LayerScale = 0.5;

    // diamond: 200 x 100, corners at (100,0) (200,50) (100,100) (0,50); a square of the same bounds
    static JsonObject Shape(params double[] pts) => new()
    {
        ["kind"] = "shape", ["bounds"] = new JsonObject { ["x"] = 0, ["y"] = 0, ["w"] = 200, ["h"] = 100 },
        ["paths"] = new JsonArray(new JsonObject { ["pts"] = new JsonArray(pts.Select(v => (JsonNode)v).ToArray()) }),
    };

    static JsonObject Sprite(int shapeId) => new()
    {
        ["kind"] = "sprite",
        ["timeline"] = new JsonObject { ["frames"] = 1, ["children"] = new JsonArray(new JsonObject { ["id"] = shapeId, ["depth"] = 1, ["first"] = 0 }) },
    };

    static JsonObject Place(int id, int depth, string name, double x, double y) => new()
    {
        ["id"] = id, ["depth"] = depth, ["first"] = 0, ["name"] = name, ["matrix"] = new JsonObject { ["x"] = x, ["y"] = y },
    };

    /// <summary>The layer (tiles a at 0,0 and b at 100,50, b on top) and, off to the right, a square sprite with a diamond
    /// hit area and a square sprite with a diamond mask.</summary>
    static (Runtime rt, Player p, AsContainer root) Movie()
    {
        var layout = new JsonObject
        {
            ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 1280, ["height"] = 720 },
            ["symbols"] = new JsonObject
            {
                ["1"] = Shape(100, 0, 200, 50, 100, 100, 0, 50),
                ["2"] = Shape(0, 0, 200, 0, 200, 100, 0, 100),
                ["3"] = Sprite(1),        // tile / diamond
                ["4"] = Sprite(2),        // square
                ["5"] = new JsonObject
                {
                    ["kind"] = "sprite",
                    ["timeline"] = new JsonObject { ["frames"] = 1, ["children"] = new JsonArray(Place(3, 1, "a", 0, 0), Place(3, 2, "b", 100, 50)) },
                },
                ["6"] = new JsonObject    // a diamond under a square
                {
                    ["kind"] = "sprite",
                    ["timeline"] = new JsonObject { ["frames"] = 1, ["children"] = new JsonArray(Place(1, 1, "diamond", 0, 0), Place(2, 2, "square", 0, 0)) },
                },
            },
            ["root"] = new JsonObject
            {
                ["frames"] = 1,
                ["children"] = new JsonArray(
                    Place(5, 1, "layer", 0, 0),
                    Place(4, 2, "holder", 600, 100), Place(3, 3, "area", 600, 100),
                    Place(3, 4, "maskShape", 600, 400), Place(4, 5, "masked", 600, 400),
                    Place(4, 6, "holder2", 900, 100), Place(6, 7, "area2", 900, 100)),
            },
        };
        var rt = new Runtime();
        var p = new Player(rt, layout);
        Assert.That(p.Start(), Is.True);
        var root = (AsContainer)p.Root;
        var layer = Child(root, "layer");
        layer.scaleX = layer.scaleY = LayerScale;
        layer.x = LayerX; layer.y = LayerY;
        // the holders act as buttons, so a hit in their hit areas is theirs (sfr_gfx_06d.cpp:381-388)
        ((AsSprite)Child(root, "holder")).buttonMode = true;
        ((AsSprite)Child(root, "holder2")).buttonMode = true;
        ((AsSprite)Child(root, "holder")).hitArea = (AsSprite)Child(root, "area");
        Child(root, "area").visible = false;
        Child(root, "masked").mask = Child(root, "maskShape");
        ((AsSprite)Child(root, "holder2")).hitArea = (AsSprite)Child(root, "area2");
        Child(root, "area2").visible = false;
        p.Tick();
        return (rt, p, root);
    }

    static AsDisplayObject Child(AsContainer c, string name) => c.Children.Single(k => k.InstanceName == name);

    static bool InDiamond(double lx, double ly) => Math.Abs(lx - 100) / 100 + Math.Abs(ly - 50) / 50 <= 1;

    /// <summary>The client's answer at a stage point: the layer's space, then b (on top) before a.</summary>
    static string Expected(double gx, double gy)
    {
        double lx = (gx - LayerX) / LayerScale, ly = (gy - LayerY) / LayerScale;
        if (InDiamond(lx - 100, ly - 50)) return "b";
        if (InDiamond(lx, ly)) return "a";
        return null;
    }

    static readonly (double lx, double ly)[] LayerPoints =
    {
        (150, 60),    // inside a's diamond, inside b's rectangle but not its diamond
        (10, 10),     // a's rectangle corner: no diamond
        (290, 140),   // b's rectangle corner: no diamond
        (200, 100),   // b's centre
        (60, 50),     // a's left half
        (199, 51),    // the shared edge, b's side
    };

    [Test]
    public void TilesInAScaledMovedLayerHitByTheirDiamondsAndTheLocalMouseIsTheLayersMatrix()
    {
        var (rt, p, root) = Movie();
        var layer = Child(root, "layer");
        foreach (var (lx, ly) in LayerPoints)
        {
            double gx = LayerX + lx * LayerScale, gy = LayerY + ly * LayerScale;
            var t = p.MouseTarget(gx, gy);
            string got = t is AsDisplayObject d && d.Parent == layer ? d.InstanceName : null;
            Assert.That(got, Is.EqualTo(Expected(gx, gy)), $"stage ({gx},{gy}), layer ({lx},{ly})");
            p.MouseMove(gx, gy);
            Assert.That(layer.mouseX, Is.EqualTo(lx).Within(1e-9), "mouseX");
            Assert.That(layer.mouseY, Is.EqualTo(ly).Within(1e-9), "mouseY");
        }
        Assert.That(rt.Errors, Is.Empty);
    }

    [Test]
    public void AHitAreaAndAScriptMaskHitByTheirShapes()
    {
        var (rt, p, root) = Movie();
        var holder = Child(root, "holder");
        var masked = Child(root, "masked");
        // the squares' corners are outside the diamonds
        Assert.That(p.MouseTarget(600 + 100, 100 + 50), Is.SameAs(holder), "hit area centre");
        Assert.That(p.MouseTarget(600 + 10, 100 + 10), Is.Not.SameAs(holder), "hit area corner");
        Assert.That(p.MouseTarget(600 + 100, 400 + 50), Is.SameAs(masked), "mask centre");
        Assert.That(p.MouseTarget(600 + 190, 400 + 90), Is.Not.SameAs(masked), "mask corner");
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>
    /// A hidden hit area still counts, but its hidden children do not: the client tests a hit area with a full topmost walk
    /// (DisplayObjContainer::GetTopMostMouseEntity, sfr_gfx_06d.cpp:425), where hidden containers other than a hit area drop
    /// out (:303) and a shape tests its own visibility first (GetTopMostMouseEntityDef, sfr_gfx_06.cpp:602). A mask is tested
    /// with PointTestLocal without HitTest_IgnoreInvisible (:338, :508), so its hidden children still count.
    /// </summary>
    [Test]
    public void HiddenChildrenOfAHitAreaTakeNoPartButHiddenChildrenOfAMaskDo()
    {
        var (rt, p, root) = Movie();
        var holder2 = Child(root, "holder2");
        var square = Child((AsContainer)Child(root, "area2"), "square");
        square.visible = false;
        p.Tick();
        Assert.That(p.MouseTarget(900 + 100, 100 + 50), Is.SameAs(holder2), "hidden hit area, visible diamond");
        Assert.That(p.MouseTarget(900 + 10, 100 + 10), Is.Not.SameAs(holder2), "hidden square of the hit area");
        square.visible = true;
        p.Tick();
        Assert.That(p.MouseTarget(900 + 10, 100 + 10), Is.SameAs(holder2), "visible square of the hit area");

        var masked = Child(root, "masked");
        ((AsContainer)Child(root, "maskShape")).Children[0].visible = false;
        p.Tick();
        Assert.That(p.MouseTarget(600 + 100, 400 + 50), Is.SameAs(masked), "hidden diamond of the mask");
        Assert.That(rt.Errors, Is.Empty);
    }

    [Test]
    public void StaticTextAndMorphShapeHitTheirParentSprite()
    {
        // StaticTextCharacter::GetTopMostMouseEntity (sfr_gfx_05d.cpp:544-548) goes to GetTopMostMouseEntityDef
        // (sfr_gfx_06.cpp:599-625), whose point test for static text is its bounds (StaticTextDef::DefPointTestLocal,
        // sfr_gfx_05d.cpp:361-365); a morph shape takes the same route. The layout keeps only their bounds, so the bounds
        // are the test: a hit gives the parent sprite (every object counts on the mouse path).
        static JsonObject Holder(int id) => new()
        {
            ["kind"] = "sprite",
            ["timeline"] = new JsonObject { ["frames"] = 1, ["children"] = new JsonArray(new JsonObject { ["id"] = id, ["depth"] = 1, ["first"] = 0 }) },
        };
        static JsonObject Box() => new() { ["x"] = 0, ["y"] = 0, ["w"] = 100, ["h"] = 30 };
        var layout = new JsonObject
        {
            ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 },
            ["symbols"] = new JsonObject
            {
                ["1"] = new JsonObject { ["kind"] = "staticText", ["bounds"] = Box() },
                ["2"] = new JsonObject { ["kind"] = "morph", ["bounds"] = Box() },
                ["3"] = Holder(1),
                ["4"] = Holder(2),
            },
            ["root"] = new JsonObject
            {
                ["frames"] = 1,
                ["children"] = new JsonArray(
                    new JsonObject { ["id"] = 3, ["depth"] = 1, ["first"] = 0, ["name"] = "text", ["matrix"] = new JsonObject { ["x"] = 10, ["y"] = 10 } },
                    new JsonObject { ["id"] = 4, ["depth"] = 2, ["first"] = 0, ["name"] = "morph", ["matrix"] = new JsonObject { ["x"] = 10, ["y"] = 60 } }),
            },
        };
        var rt = new Runtime();
        var p = new Player(rt, layout);
        Assert.That(p.Start(), Is.True);
        p.Tick();
        var root = (AsContainer)p.Root;
        Assert.That(p.MouseTarget(50, 25), Is.SameAs(Child(root, "text")), "static text");
        Assert.That(p.MouseTarget(50, 75), Is.SameAs(Child(root, "morph")), "morph shape");
        Assert.That(p.MouseTarget(150, 25), Is.Null, "right of the text");
        Assert.That(rt.Errors, Is.Empty);
    }
}
