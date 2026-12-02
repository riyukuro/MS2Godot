using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>GitHub issue #61: the HUD stayed drawn at the telescope. The cinematic sub scene (0x6200041) hides the field's layers
/// (UISceneGamePlay::vfunc_49, uiscenegame.cpp:1067-1080) and its way back shows them (vfunc_48, :1042-1064); every start kind of
/// the key group is that sub scene change: the telescope, the KeyMode, Opening and Intro packets.</summary>
[NonParallelizable]
public class CutSceneHudHideTests
{
    CutSceneCinematic made;

    (CutSceneCinematic pane, MovieLayers layers) Make()
    {
        var layers = new MovieLayers();
        return (made = new CutSceneCinematic { Clock = () => 0, Layers = layers }, layers);
    }

    /// <summary>The key group is shared state: a test that ends in the sub scene gives the move channel back.</summary>
    [TearDown]
    public void Unlock()
    {
        made?.SetSubScene(0x620001d);
        made = null;     // one fixture instance serves every test: the next test starts with no pane of this one's
    }

    [Test]
    public void TheTelescopesSubSceneHidesTheHudAndLeavingItShowsIt()
    {
        var (pane, layers) = Make();
        pane.SetSubScene(CutSceneCinematic.CinematicSubScene);
        Assert.That(layers.IsVisible(CommonDepth.HpBar), Is.False);
        Assert.That(layers.IsVisible(CommonDepth.Dialog), Is.False);
        Assert.That(layers.IsVisible(CommonDepth.Cinematic), Is.True, "the pane's own layer");
        pane.SetSubScene(0x620001d);
        Assert.That(layers.IsVisible(CommonDepth.HpBar), Is.True);
        Assert.That(layers.IsVisible(CommonDepth.Dialog), Is.True);
    }

    [Test]
    public void TheKeyModePacketHidesTheHudAndItsOffShowsIt()
    {
        var (pane, layers) = Make();
        pane.Apply(new CinematicPacket.KeyMode(true));
        Assert.That(layers.IsVisible(CommonDepth.HpBar), Is.False);
        pane.Apply(new CinematicPacket.KeyMode(false));
        Assert.That(layers.IsVisible(CommonDepth.HpBar), Is.True);
    }

    [Test]
    public void AnOpeningAndAnIntroHideTheHud()
    {
        var (pane, layers) = Make();
        pane.Apply(new CinematicPacket.Opening("a", true));
        Assert.That(layers.IsVisible(CommonDepth.HpBar), Is.False);
        pane.Apply(new CinematicPacket.KeyMode(false));
        Assert.That(layers.IsVisible(CommonDepth.HpBar), Is.True);
        pane.Apply(new CinematicPacket.Intro("b"));
        Assert.That(layers.IsVisible(CommonDepth.HpBar), Is.False);
    }

    [Test]
    public void TheFieldsUnloadInTheSubSceneShowsTheHudAgain()
    {
        var (pane, layers) = Make();
        pane.SetSubScene(CutSceneCinematic.CinematicSubScene);
        pane.FieldUnloaded();
        Assert.That(layers.IsVisible(CommonDepth.HpBar), Is.True);
    }
}
