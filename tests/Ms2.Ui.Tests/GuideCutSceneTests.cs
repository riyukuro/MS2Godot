using System.Xml.Linq;
using Ms2.Net.Packets;
using Ms2.Ui.Guide;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A guide step with isUseCinematicCutScene (CGuideActionSequenceCamera::vfunc_3 @0x141385770 and vfunc_4 @0x141385a40,
/// guideaction.cpp:1155-1200) enters the cinematic sub scene: the field's HUD layers hide, the pane starts cinematic 3 with the skip
/// prompt in state 3, and the step leaves the sub scene when it ends. The key mode packet ends an open npc talk first
/// (SetCinematicKeyMode @0x141908040, uicutscenecinematic.cpp:273-285).</summary>
[NonParallelizable]
public class GuideCutSceneTests
{
    sealed class World : GuideWorld
    {
        public readonly CutSceneCinematic Pane;
        public readonly MovieLayers Layers = new();
        public int Mode;
        public World() { Pane = new CutSceneCinematic { Clock = () => 0, Layers = Layers }; }
        public override CutSceneCinematic Cinematic => Pane;
        public override string CommonString(int id) => id switch { 0x666 => "key cap", 0x667 => "key label", _ => "" };
        public override int CameraMode => Mode;
    }

    World made;

    // One fixture instance serves every test of the class: the pane is dropped here, so a test that makes none does not
    // tear down the previous test's pane.
    [TearDown]
    public void Unlock()
    {
        made?.Pane.SetSubScene(0x620001d);
        made = null;
    }

    (World w, GuideManager g, SequenceCameraAction a) Step(int useCutScene = 1)
    {
        var w = made = new World();
        var g = new GuideManager(w);
        var a = new SequenceCameraAction();
        a.Load(new XElement("action", new XAttribute("isUseCinematicCutScene", useCutScene),
            new XElement("triggerCameraId", new XAttribute("v", 1)), new XElement("triggerCameraId", new XAttribute("v", 2))));
        return (w, g, a);
    }

    [Test]
    public void ACameraStepWithTheCutSceneHidesTheHudAndShowsTheSkipPrompt()
    {
        var (w, g, a) = Step();
        a.Start(g);
        Assert.That(w.Pane.KeyMode, Is.True);
        Assert.That(w.Layers.InCutScene, Is.True);
        Assert.That(w.Layers.IsVisible(CommonDepth.HpBar), Is.False);
        Assert.That(w.Layers.IsVisible(CommonDepth.Dialog), Is.False);
        Assert.That(w.Layers.IsVisible(CommonDepth.Cinematic), Is.True, "the pane's own layer");
        Assert.That((w.Pane.Mode, w.Pane.Id), Is.EqualTo((1, 3)));
        Assert.That(w.Pane.SkipState, Is.EqualTo(3));
        a.Stop(g);
    }

    [Test]
    public void TheStepsEndShowsTheHudAgain()
    {
        var (w, g, a) = Step();
        a.Start(g);
        w.Mode = 2;
        Assert.That(a.IsDone(g), Is.True);
        a.Stop(g);
        Assert.That(w.Pane.KeyMode, Is.False);
        Assert.That(w.Layers.InCutScene, Is.False);
        Assert.That(w.Layers.IsVisible(CommonDepth.HpBar), Is.True);
        Assert.That(w.Layers.IsVisible(CommonDepth.Dialog), Is.True);
    }

    [Test]
    public void ASkipEndsTheStepAndTheSkipIsNoLongerHeardAfterIt()
    {
        var (w, g, a) = Step();
        a.Start(g);
        Assert.That(a.IsDone(g), Is.False);
        w.Pane.RequestSkip();
        Assert.That(a.IsDone(g), Is.True);
        a.Stop(g);
        Assert.That(w.Layers.IsVisible(CommonDepth.HpBar), Is.True);
        // a later skip of another cinematic does not reach the finished step
        a.Start(g);
        a.Stop(g);
        w.Pane.SetSkip(3, "k", "l");
        w.Pane.RequestSkip();
        Assert.That(a.IsDone(g), Is.False, "the skip of the stopped step is not heard");
    }

    [Test]
    public void AStepWithoutTheCutSceneLeavesTheHudAlone()
    {
        var (w, g, a) = Step(0);
        a.Start(g);
        Assert.That(w.Pane.KeyMode, Is.False);
        Assert.That(w.Layers.IsVisible(CommonDepth.HpBar), Is.True);
        a.Stop(g);
    }

    [Test]
    public void TheKeyModePacketEndsAnOpenTalkFirst()
    {
        var pane = new CutSceneCinematic { Clock = () => 0 };
        var order = new List<string>();
        bool talking = true;
        pane.Talking = () => talking;
        pane.EndTalk = () => { order.Add("talk ended"); talking = false; };
        pane.KeyModeChanged += on => order.Add(on ? "scene on" : "scene off");
        try
        {
            pane.Apply(new CinematicPacket.KeyMode(true));
            Assert.That(order, Is.EqualTo(new[] { "talk ended", "scene on" }));
            pane.Apply(new CinematicPacket.KeyMode(false));
            Assert.That(order, Is.EqualTo(new[] { "talk ended", "scene on", "scene off" }));
            // an opening and an intro turn the key group on the same way (:771, :785)
            talking = true; order.Clear();
            pane.Apply(new CinematicPacket.Opening("a", true));
            Assert.That(order, Is.EqualTo(new[] { "talk ended", "scene on" }));
        }
        finally { pane.SetSubScene(0x620001d); }
    }

    [Test]
    public void ACameraStepOverAnOpenTalkKeepsTheTalkScene()
    {
        // SetSubScene alone ends no talk: the talk window stays open, so the talk keeps its scene and the field's shortcut keys
        // stay off until the talk ends
        var (w, g, a) = Step();
        w.Layers.EnterTalk();
        a.Start(g);
        Assert.That((w.Layers.InTalk, w.Layers.InCutScene, w.Layers.InFieldScene), Is.EqualTo((true, true, false)));
        Assert.That(w.Layers.IsVisible(CommonDepth.HpBar), Is.False);
        a.Stop(g);
        Assert.That((w.Layers.InTalk, w.Layers.InFieldScene), Is.EqualTo((true, false)));
        Assert.That(w.Layers.IsVisible(CommonDepth.HpBar), Is.False, "the talk scene's layers, not the field's");
        w.Layers.LeaveTalk();
        Assert.That(w.Layers.InFieldScene, Is.True);
        Assert.That(w.Layers.IsVisible(CommonDepth.HpBar), Is.True);
    }

    [Test]
    public void TheKeyModePacketLeavesOnlyTheCutSceneAndThenTheField()
    {
        // the live talk end closes the talk window (its scene with it) before the key group goes on
        var layers = new MovieLayers();
        var pane = new CutSceneCinematic { Clock = () => 0, Layers = layers };
        layers.EnterTalk();
        pane.Talking = () => layers.InTalk;
        pane.EndTalk = layers.LeaveTalk;
        try
        {
            pane.Apply(new CinematicPacket.KeyMode(true));
            Assert.That((layers.InTalk, layers.InCutScene), Is.EqualTo((false, true)));
            Assert.That(new[] { CommonDepth.Tooltip, CommonDepth.Emoticon, CommonDepth.HpBar }.Select(layers.IsVisible), Is.All.False);
            pane.Apply(new CinematicPacket.KeyMode(false));
            Assert.That(layers.InFieldScene, Is.True);
            Assert.That(layers.IsVisible(CommonDepth.HpBar), Is.True);
        }
        finally { pane.SetSubScene(0x620001d); }
    }

    [Test]
    public void ASubSceneChangeOutsideThePaneEndsNoTalk()
    {
        var pane = new CutSceneCinematic { Clock = () => 0 };
        int ended = 0;
        pane.Talking = () => true;
        pane.EndTalk = () => ended++;
        try
        {
            pane.SetSubScene(CutSceneCinematic.CinematicSubScene);   // the telescope and the guide call SetSubScene themselves
            Assert.That(ended, Is.EqualTo(0));
        }
        finally { pane.SetSubScene(0x620001d); }
    }
}
