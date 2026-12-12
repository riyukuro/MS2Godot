using Ms2.Formats.Model;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The minimap's storm markers (survivalstormfx.cpp:124-215, UIMinimapEntityStorm uiminimapentity.cpp:998-1011).</summary>
public partial class HudTests
{
    [Test]
    [GameData]
    public void MinimapStormMarkerIsOnePerNameSizedByTheRadius()
    {
        var (c, h) = NpcMinimap();
        var at = new Vec3(100, 50, 0);
        c.AddStormMarker(SurvivalStormFx.MarkerStorm, 400, at);
        Assert.That(h.RT.Errors, Is.Empty);
        var m = c.StormMarkerOf(SurvivalStormFx.MarkerStorm);
        Assert.That(m, Is.Not.Null);
        var clip = m.Value.Clip;
        Assert.That(clip, Is.Not.Null);
        Assert.That(ClipShown(h, clip), Is.True);
        int size = c.StormMarkerSize(400, at);
        Assert.That(size, Is.GreaterThan(0).And.Not.EqualTo(100));
        // the clip gets width = height = size (SetWidthInt / SetHeightInt); the entity movie redraws on its own setters, so the
        // read-back bounds are not the set values: the size and the stored radius are what is checked here
        Assert.That(System.Convert.ToDouble(h.Get(clip, "height")), Is.EqualTo(size));
        Assert.That(c.StormMarkerSize(800, at), Is.InRange(2 * size - 2, 2 * size + 2), "the size is linear in the radius");

        // a second add under the name is ignored (0xd5e7f0 returns on a known name)
        c.AddStormMarker(SurvivalStormFx.MarkerStorm, 999, new Vec3(0, 0, 0));
        Assert.That(c.StormMarkerOf(SurvivalStormFx.MarkerStorm).Value.Clip, Is.SameAs(clip));
        Assert.That(c.StormMarkerOf(SurvivalStormFx.MarkerStorm).Value.Radius, Is.EqualTo(400));

        // update sets a new radius; refresh re-applies the stored one
        c.UpdateStormMarker(SurvivalStormFx.MarkerStorm, 200, new Vec3(110, 60, 0));
        Assert.That(c.StormMarkerOf(SurvivalStormFx.MarkerStorm).Value.Pos, Is.EqualTo(new Vec3(110, 60, 0)));
        c.RefreshStormMarker(SurvivalStormFx.MarkerStorm);
        Assert.That(c.StormMarkerOf(SurvivalStormFx.MarkerStorm).Value.Radius, Is.EqualTo(200));
        c.UpdateStormMarker(SurvivalStormFx.MarkerPreview, 10, at);
        Assert.That(c.StormMarkerOf(SurvivalStormFx.MarkerPreview), Is.Null, "update does not make a marker");

        // a rebuild of the entities (a new field minimap) does not reach the storm markers
        Assert.That(c.OnCallback("onFieldLoadComplete", new object[] { c.FieldClip }), Is.True);
        Assert.That(c.StormMarkerNames, Does.Contain(SurvivalStormFx.MarkerStorm));

        c.RemoveStormMarker(SurvivalStormFx.MarkerStorm);
        Assert.That(c.StormMarkerNames, Is.Empty);
        c.AddStormMarker(SurvivalStormFx.MarkerStorm, 400, at);
        Assert.That(c.StormMarkerOf(SurvivalStormFx.MarkerStorm).Value.Clip, Is.Not.SameAs(clip), "a removed name can be added again");
        Assert.That(h.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void MinimapStormMarkerWithoutAViewportIsSizeHundred()
    {
        var (c, h) = NpcMinimap();
        c.Viewport = null;
        Assert.That(c.StormMarkerSize(400, new Vec3(1, 2, 3)), Is.EqualTo(100));
        var unloaded = new MinimapController();
        unloaded.AddStormMarker(SurvivalStormFx.MarkerStorm, 400, default);
        Assert.That(unloaded.StormMarkerNames, Is.Empty, "no movie, no marker");
        Assert.That(h.RT.Errors, Is.Empty);
    }
}
