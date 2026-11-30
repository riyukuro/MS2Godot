using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>UICutSceneMovie::Play (@0x14190fef0, uicutscenemovie.cpp:386) hides the shell layers 0x23 (guide event, the key prompts)
/// and 0x24 (system text) through CUIService::FUN_141adb7b0 (@0x141adb7b0, uiservice.cpp:1789); vfunc_53 (:109) shows them again.</summary>
[NonParallelizable]
public class CutSceneMovieLayersTests
{
    static (CutSceneMovie movie, MovieLayers layers) Pane()
    {
        var layers = new MovieLayers();
        return (new CutSceneMovie(_ => { }) { Layers = layers }, layers);
    }

    [Test]
    public void ThePlayingMovieHidesTheGuideAndTheSystemTextLayersOnly()
    {
        var (movie, layers) = Pane();
        movie.Start("Common/MS2IntroStory.usm", 3);
        Assert.That(layers.IsVisible(CommonDepth.GuideEvent), Is.False);
        Assert.That(layers.IsVisible(CommonDepth.SystemText), Is.False);
        for (int l = 0; l < CommonDepth.Max; l++)
            if (l != CommonDepth.GuideEvent && l != CommonDepth.SystemText)
                Assert.That(layers.IsVisible(l), Is.True, $"layer {l}");
        movie.Stop();
        Assert.That(layers.IsVisible(CommonDepth.GuideEvent), Is.True);
        Assert.That(layers.IsVisible(CommonDepth.SystemText), Is.True);
    }

    [Test]
    public void TheLayerIdsAreTheClientsOwn()
    {
        Assert.That(CommonDepth.GuideEvent, Is.EqualTo(0x23));
        Assert.That(CommonDepth.SystemText, Is.EqualTo(0x24));
    }

    [Test]
    public void AnEmptyPathHidesNothing()
    {
        var (movie, layers) = Pane();
        movie.Start("", 3);
        Assert.That(layers.IsVisible(CommonDepth.GuideEvent), Is.True);
    }

    [Test]
    public void AStopShowsTheLayersEvenWhenNothingPlayed()
    {
        var (movie, layers) = Pane();
        layers.SetVisible(CommonDepth.GuideEvent, false);
        movie.Stop();
        Assert.That(layers.IsVisible(CommonDepth.GuideEvent), Is.True, "vfunc_53 shows them without a check");
    }

    [Test]
    public void ASecondMovieKeepsThemHidden()
    {
        var (movie, layers) = Pane();
        movie.Start("a.usm", 1);
        movie.Start("b.usm", 2);
        Assert.That(layers.IsVisible(CommonDepth.GuideEvent), Is.False);
        movie.StopIfCutScene(2);
        Assert.That(layers.IsVisible(CommonDepth.GuideEvent), Is.True);
    }

    [Test]
    public void TheChangedEventTellsEachLayerOnce()
    {
        var (movie, layers) = Pane();
        var seen = new List<(int, bool)>();
        layers.Changed += (l, on) => seen.Add((l, on));
        movie.Start("a.usm", 1);
        movie.Stop();
        Assert.That(seen, Is.EqualTo(new[] { (0x23, false), (0x24, false), (0x23, true), (0x24, true) }));
    }
}
