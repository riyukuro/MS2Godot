using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>UICameraModeHelpDialog (uicameramodehelpdialog.cpp) on its movie (needs MS2_DATA).</summary>
public class CameraModeHelpDialogTests
{
    [Test]
    public void TheMovieLoadsAndItsEntityIsFound()
    {
        var d = Environment.GetEnvironmentVariable("MS2_DATA");
        if (string.IsNullOrEmpty(d) || !Directory.Exists(d)) Assert.Ignore("MS2_DATA is not set");
        var packs = TestData.Packs(d);
        var src = TestData.Movies(packs);
        var tables = new GameTables(packs, "en");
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
}
