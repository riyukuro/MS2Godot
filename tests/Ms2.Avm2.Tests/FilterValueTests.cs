using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// DisplayObject.filters and ColorMatrixFilter.matrix keep values as Flash does: the set stores copies, the get hands back
/// copies, the placement's filters read back as filter objects before script set any, and filters = null clears the
/// placement's filters too (Common.deleteAllFilters).
/// </summary>
[TestFixture]
public class FilterValueTests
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

    static AsArray Gray(Runtime rt) => new(rt, new object[] { 0.3, 0.6, 0.1, 0.0, 0.0, 0.3, 0.6, 0.1, 0.0, 0.0, 0.3, 0.6, 0.1, 0.0, 0.0, 0.0, 0.0, 0.0, 1.0, 0.0 });

    [Test]
    public void SetAndGetCopy()
    {
        var rt = Started();
        var s = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
        var shadow = (AsDropShadowFilter)rt.GetClass("flash.filters.DropShadowFilter").Construct();
        shadow.blurX = 4;
        var list = new AsArray(rt, new object[] { shadow });
        s.filters = list;
        shadow.blurX = 9;
        list.Items.Clear();
        var got = (AsArray)s.filters;
        Assert.That(got.Items, Has.Count.EqualTo(1));
        var stored = (AsDropShadowFilter)got.Items[0];
        Assert.That(stored, Is.Not.SameAs(shadow));
        Assert.That(stored.blurX, Is.EqualTo(4));
        stored.blurX = 7;
        got.Items.Clear();
        Assert.That(((AsDropShadowFilter)((AsArray)s.filters).Items[0]).blurX, Is.EqualTo(4));
        Assert.That(s.filters, Is.Not.SameAs(s.filters));
    }

    [Test]
    public void MatrixIsCopied()
    {
        var rt = Started();
        var f = (AsColorMatrixFilter)rt.GetClass("flash.filters.ColorMatrixFilter").Construct();
        var m = Gray(rt);
        f.matrix = m;
        m.Items[0] = 5.0;
        Assert.That(f.matrix.Items[0], Is.EqualTo(0.3));
        f.matrix.Items[0] = 5.0;
        Assert.That(f.matrix.Items[0], Is.EqualTo(0.3));
        var c = (AsColorMatrixFilter)f.clone();
        Assert.That(c, Is.Not.SameAs(f));
        Assert.That(c.matrix.Items, Is.EqualTo(f.matrix.Items));
    }

    [Test]
    public void PlacementFiltersReadBackAndNullClearsThem()
    {
        var rt = Started();
        var s = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
        var jm = new JsonArray();
        foreach (var v in Gray(rt).Items) jm.Add((double)v);
        s.PlaceFilters = new JsonArray(
            new JsonObject { ["type"] = "colorMatrix", ["matrix"] = jm },
            new JsonObject { ["type"] = "glow", ["color"] = "#ff800080", ["blurX"] = 3.0, ["blurY"] = 2.0, ["strength"] = 2.0, ["passes"] = 2.0 });
        var got = (AsArray)s.filters;
        Assert.That(got.Items, Has.Count.EqualTo(2));
        Assert.That(((AsColorMatrixFilter)got.Items[0]).matrix.Items[1], Is.EqualTo(0.6));
        var glow = (AsGlowFilter)got.Items[1];
        Assert.That((glow.color, glow.alpha, glow.blurX, glow.quality), Is.EqualTo((0xff8000u, 128 / 255.0, 3.0, 2)));
        Assert.That(s.Filters, Is.Null, "reading the placement's filters set nothing");

        s.filters = got;
        Assert.That(((AsArray)s.Filters).Items, Has.Count.EqualTo(2), "read and set back keeps them");

        s.filters = null;
        Assert.That(((AsArray)s.filters).Items, Is.Empty, "filters = null clears the placement's too");
    }
}
