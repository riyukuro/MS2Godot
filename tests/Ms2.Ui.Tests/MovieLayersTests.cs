using Ms2.Ui;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public class MovieLayersTests
{
    [Test]
    public void TheTalkHidesTheFieldLayersAndKeepsItsOwn()
    {
        var layers = new MovieLayers();
        layers.EnterTalk();
        foreach (var hidden in new[] { CommonDepth.NameTag, CommonDepth.HpBar, CommonDepth.Damage, CommonDepth.Dialog,
                     CommonDepth.ExpBar, CommonDepth.Default, CommonDepth.ChatBalloon, CommonDepth.UpperHud })
            Assert.That(layers.IsVisible(hidden), Is.False, $"layer {hidden}");
        foreach (var shown in new[] { CommonDepth.SystemText, CommonDepth.Tooltip, CommonDepth.Cutscene, CommonDepth.Cinematic,
                     CommonDepth.ScreenMask, CommonDepth.DamageEffect, CommonDepth.CinematicDialog, CommonDepth.Emoticon,
                     CommonDepth.MouseCursor, CommonDepth.AdventureLevelExpBar })
            Assert.That(layers.IsVisible(shown), Is.True, $"layer {shown}");
    }

    [Test]
    public void LeavingTheTalkShowsTheFieldLayersAgain()
    {
        var layers = new MovieLayers();
        var changes = 0;
        layers.Changed += (_, _) => changes++;
        layers.EnterTalk();
        layers.LeaveTalk();
        Assert.That(layers.IsVisible(CommonDepth.NameTag), Is.True);
        Assert.That(layers.IsVisible(CommonDepth.HpBar), Is.True);
        // The talk scene hides the emoticon layer as it closes, and the field shows it again as one of its own.
        Assert.That(layers.IsVisible(CommonDepth.Emoticon), Is.True);
        Assert.That(layers.IsVisible(CommonDepth.CinematicDialog), Is.True, "the field list leaves the talk's layer alone");
        Assert.That(changes, Is.GreaterThan(0));
    }

    [Test]
    public void TheAdventureLevelBarFollowsTheFieldOnlyWithItsFeature()
    {
        var layers = new MovieLayers { FeatureEnabled = id => id == Feature.AdventureLevel };
        layers.SetFieldLayersVisible(false);
        Assert.That(layers.IsVisible(CommonDepth.AdventureLevelExpBar), Is.False);
        var off = new MovieLayers();
        off.SetFieldLayersVisible(false);
        Assert.That(off.IsVisible(CommonDepth.AdventureLevelExpBar), Is.True);
    }

    /// <summary>GitHub issue #61: the telescope's sub scene (0x6200041) hides the field's layers, as UISceneGamePlay::vfunc_49 does.</summary>
    [Test]
    public void TheCutSceneHidesTheFieldLayersAndKeepsTheSystemTextAndBalloons()
    {
        var layers = new MovieLayers();
        layers.EnterCutScene();
        foreach (var hidden in new[] { CommonDepth.NameTag, CommonDepth.HpBar, CommonDepth.Damage, CommonDepth.Dialog,
                     CommonDepth.ExpBar, CommonDepth.Default, CommonDepth.UpperHud, CommonDepth.Tooltip, CommonDepth.Emoticon,
                     CommonDepth.HeadUpDisplay, CommonDepth.PopupDialog })
            Assert.That(layers.IsVisible(hidden), Is.False, $"layer {hidden}");
        foreach (var shown in new[] { CommonDepth.SystemText, CommonDepth.ChatBalloon, CommonDepth.Cinematic, CommonDepth.MouseCursor })
            Assert.That(layers.IsVisible(shown), Is.True, $"layer {shown}");
        Assert.That((layers.InCutScene, layers.InFieldScene), Is.EqualTo((true, false)));
    }

    [Test]
    public void LeavingTheCutSceneShowsTheFieldLayersAgain()
    {
        var layers = new MovieLayers();
        layers.EnterCutScene();
        layers.LeaveCutScene();
        foreach (var back in new[] { CommonDepth.NameTag, CommonDepth.HpBar, CommonDepth.Dialog, CommonDepth.UpperHud, CommonDepth.ExpBar })
            Assert.That(layers.IsVisible(back), Is.True, $"layer {back}");
        Assert.That((layers.InCutScene, layers.InFieldScene), Is.EqualTo((false, true)));
    }

    [Test]
    public void ATalkEndedInsideTheCutSceneLeavesTheFieldHiddenUntilTheCutSceneEnds()
    {
        var layers = new MovieLayers();
        layers.EnterTalk();
        layers.EnterCutScene();
        layers.LeaveTalk();
        Assert.That(layers.IsVisible(CommonDepth.HpBar), Is.False);
        layers.LeaveCutScene();
        Assert.That(layers.IsVisible(CommonDepth.HpBar), Is.True);
    }

    [Test]
    public void ACutSceneEndedInsideTheTalkLeavesTheFieldHiddenUntilTheTalkEnds()
    {
        var layers = new MovieLayers();
        layers.EnterCutScene();
        layers.EnterTalk();
        layers.LeaveCutScene();
        Assert.That(layers.IsVisible(CommonDepth.HpBar), Is.False);
        layers.LeaveTalk();
        Assert.That(layers.IsVisible(CommonDepth.HpBar), Is.True);
    }

    [Test]
    public void ATalkThatOutlivesTheCutSceneGetsItsOwnLayersBack()
    {
        var layers = new MovieLayers();
        layers.EnterTalk();
        layers.EnterCutScene();
        layers.LeaveCutScene();
        Assert.That(new[] { CommonDepth.Tooltip, CommonDepth.ScreenMask, CommonDepth.DamageEffect, CommonDepth.Emoticon }
            .Select(layers.IsVisible), Is.All.True);
        Assert.That(layers.IsVisible(CommonDepth.HpBar), Is.False);
    }

    [Test]
    public void ATalkEndedInsideTheCutSceneLeavesOnlyTheCutScenesLayersShown()
    {
        var layers = new MovieLayers();
        layers.EnterCutScene();
        layers.EnterTalk();
        layers.LeaveTalk();
        Assert.That(new[] { CommonDepth.Tooltip, CommonDepth.ScreenMask, CommonDepth.DamageEffect, CommonDepth.Emoticon }
            .Select(layers.IsVisible), Is.All.False);
        Assert.That(new[] { CommonDepth.SystemText, CommonDepth.ChatBalloon }.Select(layers.IsVisible), Is.All.True);
    }

    [TestCase(SubSceneId.BeautyShop)]
    [TestCase(SubSceneId.UiHidden)]
    [TestCase(SubSceneId.MiniGame)]
    [TestCase(SubSceneId.InstanceEntry)]
    public void AnOtherSubSceneLeavesTheFieldsSceneForTheEpGaugeOnly(int subScene)
    {
        var layers = new MovieLayers();
        Assert.That((layers.InFieldSubScene, layers.OtherSubScene), Is.EqualTo((true, 0)));
        layers.EnterSubScene(subScene);
        Assert.That((layers.InFieldSubScene, layers.InFieldScene), Is.EqualTo((false, true)), "no layer or key effect here");
        layers.LeaveSubScene(SubSceneId.Talk);      // another scene's leave does not end it
        Assert.That(layers.InFieldSubScene, Is.False);
        layers.LeaveSubScene(subScene);
        Assert.That(layers.InFieldSubScene, Is.True);
    }

    [Test]
    public void TheTalkAndTheCutSceneStillLeaveTheEpGaugeScene()
    {
        var layers = new MovieLayers();
        layers.EnterTalk();
        Assert.That(layers.InFieldSubScene, Is.False);
        layers.LeaveTalk();
        layers.EnterCutScene();
        Assert.That(layers.InFieldSubScene, Is.False);
        layers.LeaveCutScene();
        Assert.That(layers.InFieldSubScene, Is.True);
    }
}
