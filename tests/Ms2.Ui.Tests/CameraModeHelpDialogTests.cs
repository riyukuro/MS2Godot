using Ms2.Avm2;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>UICameraModeHelpDialog (uicameramodehelpdialog.cpp) on its movie (needs MS2_DATA).</summary>
[DataFixture]
public class CameraModeHelpDialogTests
{
    [Test]
    [GameData]
    public void TheMovieLoadsAndItsEntityIsFound()
    {
        var d = DataSets.Dir();
        var packs = TestData.Packs(d);
        var src = TestData.Movies(packs);
        var tables = GameTables.Shared(packs, "en");
        var c = new CameraModeHelpDialogController();
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, new UiModel(tables));
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors) + " missing: " + string.Join("; ", rt.Missing.Keys));
        for (int i = 0; i < 5; i++) p.Tick();
        Assert.That(c.FindEntity(), Is.Not.Null, "the UICameraHelpDialog class is in the movie");
        Assert.That(c.TypeName, Is.EqualTo("CameraModeHelpDialog"));
        Assert.That(CameraModeHelpDialogController.UiId, Is.EqualTo(0x4f3e));
    }

    // vfunc_43 (@0x140e05360, :40-46): UIDialog's layout, then vfunc_2(6, -300, 0): mode 6 is (stage width - width, 0), plus (-300, 0)
    [Test]
    [GameData]
    public void TheDialogIsPlacedTopRightLess300()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var c = new CameraModeHelpDialogController();
        var (rt, p) = TestData.Movies(packs).Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, new UiModel(GameTables.Shared(packs, "en")));
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors));
        int w = (int)Rt.ToNumber(h.Get(h.Entity, "width"));
        // the movie's show tween slides the dialog in from 25 below its place; it settles on the placed y
        for (int i = 0; i < 30; i++) p.Tick();
        Assert.That(w, Is.GreaterThan(0), "the dialog has a size");
        Assert.That(Rt.ToNumber(h.Get(h.Entity, "x")), Is.EqualTo(1920 - w - 300), "placed by the load's layout");
        Assert.That(Rt.ToNumber(h.Get(h.Entity, "y")), Is.EqualTo(0), "top, once the show tween ends");
        h.Set(h.Entity, "x", 5.0); h.Set(h.Entity, "y", 7.0);
        p.StageW = 1280;
        c.Layout(p.StageW, p.StageH);
        Assert.That(Rt.ToNumber(h.Get(h.Entity, "x")), Is.EqualTo(1280 - w - 300), "and again on each layout");
        Assert.That(Rt.ToNumber(h.Get(h.Entity, "y")), Is.EqualTo(0));
    }
}
