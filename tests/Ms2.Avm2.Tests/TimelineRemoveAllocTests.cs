using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// A frame whose timeline removes objects (a placement's last frame passed) keeps the removed objects by depth and their next
/// siblings for a replacing placement later in the same frame. Those maps are reused: a frame that only removes allocates
/// nothing, every time it runs.
/// </summary>
public class TimelineRemoveAllocTests
{
    static JsonObject Pl(int depth, int first, int last, string name)
    {
        var pl = new JsonObject { ["id"] = 2, ["depth"] = depth, ["first"] = first, ["name"] = name };
        if (last >= 0) pl["last"] = last;
        return pl;
    }

    [Test]
    public void AFrameThatRemovesObjectsAllocatesNothing()
    {
        // frame 2 removes a and b (shown on frames 0-1); c stays
        var layout = new JsonObject
        {
            ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 },
            ["symbols"] = new JsonObject { ["2"] = new JsonObject { ["kind"] = "sprite", ["timeline"] = new JsonObject { ["frames"] = 1 } } },
            ["root"] = new JsonObject { ["frames"] = 3, ["children"] = new JsonArray(Pl(1, 0, 1, "a"), Pl(2, 0, 1, "b"), Pl(3, 0, -1, "c")) },
        };
        var rt = new Runtime();
        var p = new Player(rt, layout);
        Runtime.Current = rt;
        Assert.That(p.Start(), Is.True);
        var root = (AsMovieClip)p.Root;
        root.stop();
        string Names() => string.Join(",", root.Children.Select(k => k.InstanceName));
        Assert.That(Names(), Is.EqualTo("a,b,c"));
        p.GotoFrame(root, 2);
        Assert.That(Names(), Is.EqualTo("c"));
        long bytes = Alloc.Least(() =>
        {
            p.GotoFrame(root, 0);   // back: a and b are made again (outside the count)
            p.GotoFrame(root, 1);
            long before = GC.GetAllocatedBytesForCurrentThread();
            p.GotoFrame(root, 2);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
        TestContext.WriteLine($"a frame removing 2 objects: {bytes} B");
        Assert.That(Names(), Is.EqualTo("c"));
        Assert.That(bytes, Is.Zero);
        Assert.That(rt.Errors, Is.Empty);
    }
}
