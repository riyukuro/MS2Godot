using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// A looping clip that shows a different shape each frame (a digit clip) places the shape it removed again when the
/// timeline comes back to that placement, as long as no script can hold it: a loop then makes no new objects. A shape a
/// script was handed (getChildAt, an event target) is left alone and the placement makes a new one, as before.
/// </summary>
public class TimelineShapeReuseTests
{
    // frames 0-2 each show one shape at depth 1, placed at x = the frame (frame 0's placement has no matrix)
    static (Player P, AsMovieClip Root, Runtime Rt) Clip()
    {
        JsonObject Pl(int id, int frame, double x)
        {
            var pl = new JsonObject { ["id"] = id, ["depth"] = 1, ["first"] = frame, ["last"] = frame };
            if (x != 0) pl["matrix"] = new JsonObject { ["x"] = x };
            return pl;
        }
        var layout = new JsonObject
        {
            ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 },
            ["symbols"] = new JsonObject
            {
                ["2"] = new JsonObject { ["kind"] = "shape" }, ["3"] = new JsonObject { ["kind"] = "shape" }, ["4"] = new JsonObject { ["kind"] = "shape" },
            },
            ["root"] = new JsonObject { ["frames"] = 3, ["children"] = new JsonArray(Pl(2, 0, 0), Pl(3, 1, 1), Pl(4, 2, 2)) },
        };
        var rt = new Runtime();
        var p = new Player(rt, layout);
        Runtime.Current = rt;
        Assert.That(p.Start(), Is.True);
        return (p, (AsMovieClip)p.Root, rt);
    }

    static AsDisplayObject Only(AsMovieClip root) { Assert.That(root.Children.Count, Is.EqualTo(1)); return root.Children[0]; }

    [Test]
    public void ALoopPlacesItsShapesAgain()
    {
        var (p, root, rt) = Clip();
        var first = new AsDisplayObject[3];
        for (int i = 0; i < 3; i++) { first[root.Frame] = Only(root); p.Tick(); }
        for (int loop = 0; loop < 3; loop++)
            for (int i = 0; i < 3; i++)
            {
                var s = Only(root);
                Assert.That(s, Is.SameAs(first[root.Frame]), $"frame {root.Frame}");
                Assert.That(s.Parent, Is.SameAs(root));
                Assert.That(s.Matrix.Tx, Is.EqualTo(root.Frame));
                Assert.That(s.Placement, Is.SameAs(root.TL.Placements[root.Frame]));
                for (int k = 0; k < 3; k++)                 // the shapes out of the list are kept by the clip (a view keeps their nodes)
                    Assert.That(((AsShape)first[k]).SpareOf, k == root.Frame ? Is.Null : Is.SameAs(root), $"kept {k} at frame {root.Frame}");
                p.Tick();
            }
        long bytes = Alloc.Least(() => { for (int i = 0; i < 6; i++) p.Tick(); });
        TestContext.WriteLine($"6 frames swapping shapes: {bytes} B");
        Assert.That(bytes, Is.Zero);
        Assert.That(rt.Errors, Is.Empty);
    }

    [Test]
    public void AShapeAScriptWasHandedIsNotPlacedAgain()
    {
        var (p, root, rt) = Clip();
        var held = root.getChildAt(0);      // frame 0's shape, as a script would get it
        Assert.That(root.Frame, Is.Zero);
        for (int i = 0; i < 3; i++) p.Tick();
        Assert.That(root.Frame, Is.Zero);
        var now = Only(root);
        Assert.That(now, Is.Not.SameAs(held));
        Assert.That(held.Parent, Is.Null);
        Assert.That(((AsShape)held).SpareOf, Is.Null, "a held shape is not kept");
        // the new one is not handed out, so the next loop places it again
        for (int i = 0; i < 3; i++) p.Tick();
        Assert.That(Only(root), Is.SameAs(now));
        Assert.That(rt.Errors, Is.Empty);
    }

    [Test]
    public void AShapeAnEventReachedIsNotPlacedAgain()
    {
        var (p, root, rt) = Clip();
        var s = Only(root);
        s.Dispatch((AsEvent)rt.GetClass("flash.events.Event").Construct("x", Rt.Box(false)));
        for (int i = 0; i < 3; i++) p.Tick();
        Assert.That(Only(root), Is.Not.SameAs(s));
        Assert.That(rt.Errors, Is.Empty);
    }

    [Test]
    public void ATimelineMoveIsUndoneWhenPlacedAgain()
    {
        var (p, root, rt) = Clip();
        var s = Only(root);
        s.Matrix = new Mat { A = 2, D = 2, Tx = 40 };     // as a timeline move would leave it (not a script move)
        s.Color = new Cx(0.5, 0.5, 0.5, 1, 0, 0, 0, 0);
        for (int i = 0; i < 3; i++) p.Tick();
        Assert.That(Only(root), Is.SameAs(s));
        Assert.That((s.Matrix.A, s.Matrix.D, s.Matrix.Tx), Is.EqualTo((1.0, 1.0, 0.0)));
        Assert.That(s.Color, Is.EqualTo(Cx.Identity));
        Assert.That(rt.Errors, Is.Empty);
    }
}
