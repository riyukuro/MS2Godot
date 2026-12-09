using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// The top-most walk skips a container whose kept bounds (MemoBounds) do not hold the point; the client walks every child
/// (DisplayObjContainer::GetTopMostMouseEntity, sfr_gfx_06d.cpp:298), so the skip must find what the full walk finds. These
/// changes are made by script after a walk kept the bounds: each mutator has to drop the kept bounds of what holds it, or the
/// skip walks past a hit that moved, grew or was added outside the old bounds.
/// </summary>
public class TopMostAfterScriptChangesTests
{
    Runtime rt;
    Player p;
    AsContainer root;

    [SetUp]
    public void Make()
    {
        rt = new Runtime();
        var layout = new JsonObject
        {
            ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 },
            ["symbols"] = new JsonObject(), ["root"] = new JsonObject { ["frames"] = 1 },
        };
        p = new Player(rt, layout);
        Runtime.Current = rt;
        Assert.That(p.Start(), Is.True);
        root = (AsContainer)p.Root;
    }

    AsSprite Sprite(double x, double y, bool button = true)
    {
        var s = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
        s.x = x; s.y = y; s.buttonMode = button;
        return s;
    }

    void Rect(AsSprite s, double x, double y, double w, double h)
    {
        var g = rt.GetProperty(s, Name.Public("graphics"));
        rt.CallProperty(g, Name.Public("beginFill"), new object[] { 0x202020u, 1.0 });
        rt.CallProperty(g, Name.Public("drawRect"), new object[] { x, y, w, h });
        rt.CallProperty(g, Name.Public("endFill"), Array.Empty<object>());
    }

    const int Step = 7;

    AsInteractiveObject[] Grid(bool testAll, bool skips)
    {
        Player.HitBoundsOff = !skips;
        try
        {
            var r = new List<AsInteractiveObject>();
            for (int y = 0; y < 600; y += Step)
                for (int x = 0; x < 800; x += Step) r.Add(p.GetTopMostEntity(x + 0.5, y + 0.5, testAll, null));
            return r.ToArray();
        }
        finally { Player.HitBoundsOff = false; }
    }

    int Same(string what)
    {
        int found = 0;
        foreach (var testAll in new[] { false, true })
        {
            var reference = Grid(testAll, false);
            var walked = Grid(testAll, true);
            for (int i = 0; i < reference.Length; i++)
            {
                if (reference[i] != null) found++;
                int cols = (800 + Step - 1) / Step;
                Assert.That(walked[i], Is.SameAs(reference[i]), $"{what} testAll {testAll} at ({i % cols * Step + 0.5}, {i / cols * Step + 0.5})");
            }
        }
        return found;
    }

    [Test]
    public void ScriptChangesAfterAWalkFindWhatTheFullWalkFinds()
    {
        long skips0 = Player.HitBoundsSkips;
        // A: a child moved out of its parent's kept bounds
        var a = Sprite(100, 100); root.addChild(a);
        var ak = Sprite(0, 0); Rect(ak, 0, 0, 20, 20); a.addChild(ak);
        // G: a grandchild moved
        var g = Sprite(50, 300, false); root.addChild(g);
        var gm = Sprite(0, 0, false); g.addChild(gm);
        var gg = Sprite(0, 0); Rect(gg, 0, 0, 15, 15); gm.addChild(gg);
        // D / H: text fields (autosize grows on new text; width set)
        var t = Sprite(400, 50); root.addChild(t);
        var tf = (AsTextField)rt.GetClass("flash.text.TextField").Construct();
        tf.autoSize = "left"; tf.text = "a"; t.addChild(tf);
        var t2 = Sprite(400, 150); root.addChild(t2);
        var tf2 = (AsTextField)rt.GetClass("flash.text.TextField").Construct();
        tf2.width = 20; tf2.height = 20; tf2.text = "b"; t2.addChild(tf2);
        // E: bitmap data that grows
        var e = Sprite(600, 300); root.addChild(e);
        var bm = p.NewBitmap("x.png", 10, 10); e.addChild(bm);
        // F: a button whose hit state moves, then is replaced
        var holder = Sprite(300, 400, false); root.addChild(holder);
        var btn = (AsSimpleButton)rt.GetClass("flash.display.SimpleButton").Construct();
        var hs = Sprite(0, 0, false); Rect(hs, 0, 0, 20, 20);
        btn.upState = hs; btn.hitTestState = hs; holder.addChild(btn);
        // J: a hit area elsewhere, hidden
        var j = Sprite(50, 500); Rect(j, 0, 0, 10, 10); root.addChild(j);
        var ha = Sprite(700, 500, false); Rect(ha, 0, 0, 40, 40); ha.visible = false; root.addChild(ha);
        j.hitArea = ha;
        // I: a child scaled
        var i = Sprite(200, 200); root.addChild(i);
        var ik = Sprite(0, 0); Rect(ik, 0, 0, 10, 10); i.addChild(ik);
        p.Tick();

        Same("start");
        ak.x = 300;                          Same("A child moved");
        var a2 = Sprite(400, 300); Rect(a2, 0, 0, 30, 30); a.addChild(a2); Same("A child added");
        Rect(a, 500, -80, 40, 40);           Same("A drawing added");
        gg.y = 120;                          Same("G grandchild moved");
        tf.text = "a much longer caption that grows the box"; Same("D autosize text");
        tf2.width = 300;                     Same("H text width");
        tf2.height = 90;                     Same("H text height");
        ((AsBitmapData)bm.bitmapData).width = 150; ((AsBitmapData)bm.bitmapData).height = 150; Same("E bitmap size");
        hs.x = 200;                          Same("F hit state moved");
        var hs2 = Sprite(-200, 0, false); Rect(hs2, 0, 0, 60, 60); btn.hitTestState = hs2; Same("F hit state replaced");
        Rect(hs2, 0, 100, 30, 30);           Same("F hit state drawn");
        ik.scaleX = 30;                      Same("I child scaled");
        ha.x = 600; ha.y = 20;               Same("J hit area moved");
        a.removeChild(ak); i.addChild(ak); ak.x = -150; Same("A child reparented");
        long skips = Player.HitBoundsSkips - skips0;
        Assert.That(skips, Is.GreaterThan(0));
    }
}
