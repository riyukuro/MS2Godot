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

    /// <summary>UISceneGamePlay::vfunc_49 (@0x141aca0d0, uiscenegame.cpp:1068-1080; FUN_141acc6c0(0x620001f) == 1 -> FUN_141adb4c0(0))
    /// and UISceneGameBeautyShop::vfunc_48 (@0x141ac8010, uiscenegame.cpp:422-440 -> CUIService::FUN_141ada6f0(0x620001f),
    /// uiservice.cpp:830-833): entering BeautyShop hides the field HUD layers (minimap/game menu BuiltinDialog, quest tracker
    /// LowerBuiltinDialog/HeadUpDisplay, ExpBar, Dialog, NameTag, HpBar, GuideEvent, MassiveEvent), keeps Scene, UpperHud, SystemText,
    /// Tooltip and PopupModal visible, and restores the field HUD on leave (UISceneGamePlay::vfunc_48). The mini game scene does the
    /// same (FUN_141acc6c0(0x6200022) == 1, uiscenegame.cpp:1645; FUN_141ada6f0(0x6200022) shows 0xb, 0x24, 0x25, uiservice.cpp:847-850).</summary>
    [TestCase(SubSceneId.BeautyShop)]
    [TestCase(SubSceneId.MiniGame)]
    public void EnteringBeautyShopHidesFieldHudAndRestoresOnLeave(int subScene)
    {
        var layers = new MovieLayers();
        layers.EnterSubScene(subScene);
        foreach (var hidden in new[]
        {
            CommonDepth.NameTag, CommonDepth.HpBar, CommonDepth.LowerBuiltinDialog, CommonDepth.BuiltinDialog,
            CommonDepth.ExpBar, CommonDepth.Party, CommonDepth.Dialog, CommonDepth.PopupDialog,
            CommonDepth.MassiveEvent, CommonDepth.HeadUpDisplay, CommonDepth.GuideEvent,
        })
            Assert.That(layers.IsVisible(hidden), Is.False, $"field layer {hidden} must hide in BeautyShop");

        foreach (var shown in new[]
        {
            CommonDepth.UpperHud, CommonDepth.Scene, CommonDepth.PopupModal,
            CommonDepth.SystemText, CommonDepth.Tooltip, CommonDepth.MouseCursor,
        })
            Assert.That(layers.IsVisible(shown), Is.True, $"layer {shown} must stay visible in BeautyShop");

        layers.LeaveSubScene(subScene);
        foreach (var back in new[]
        {
            CommonDepth.NameTag, CommonDepth.HpBar, CommonDepth.LowerBuiltinDialog, CommonDepth.BuiltinDialog,
            CommonDepth.ExpBar, CommonDepth.Dialog, CommonDepth.HeadUpDisplay, CommonDepth.GuideEvent,
        })
            Assert.That(layers.IsVisible(back), Is.True, $"field layer {back} must return after BeautyShop");
    }

    /// <summary>NPC talk opens the beauty shop, saved styles, dye workshop, or mirror before EndTalk runs LeaveTalk:
    /// LeaveTalk must keep the field HUD hidden and show BeautyShop's layers until LeaveSubScene(BeautyShop).</summary>
    [Test]
    public void LeavingTalkAfterEnteringBeautyShopKeepsFieldHudHiddenUntilBeautyShopLeaves()
    {
        var layers = new MovieLayers();
        layers.EnterTalk();
        layers.EnterSubScene(SubSceneId.BeautyShop);
        layers.LeaveTalk();

        Assert.That(layers.IsVisible(CommonDepth.BuiltinDialog), Is.False, "minimap/action bar stay hidden after talk ends");
        Assert.That(layers.IsVisible(CommonDepth.LowerBuiltinDialog), Is.False, "quest tracker stays hidden");
        Assert.That(layers.IsVisible(CommonDepth.Dialog), Is.False, "field dialogs stay hidden");
        Assert.That(layers.IsVisible(CommonDepth.UpperHud), Is.True, "UpperHud stays visible");
        Assert.That(layers.IsVisible(CommonDepth.Scene), Is.True, "beauty dialog layer stays visible");
        Assert.That(layers.IsVisible(CommonDepth.SystemText), Is.True);
        Assert.That(layers.IsVisible(CommonDepth.Tooltip), Is.True);

        layers.LeaveSubScene(SubSceneId.BeautyShop);
        Assert.That(layers.IsVisible(CommonDepth.BuiltinDialog), Is.True);
        Assert.That(layers.IsVisible(CommonDepth.LowerBuiltinDialog), Is.True);
        Assert.That(layers.IsVisible(CommonDepth.Dialog), Is.True);
    }

    /// <summary>Message boxes asked inside BeautyShop (close confirm, extend slot, delete, insufficient funds) draw in PopupModal (34)
    /// while BeautyShop hides CommonDepth.Dialog (25), matching AS3 PopUpManager.showModal.</summary>
    [Test]
    public void MessageBoxDrawsInPopupModalWhileBeautyShopHidesDialogLayer()
    {
        var layers = new MovieLayers();
        var box = new Hud.MessageBoxController();
        var source = new object();
        layers.EnterSubScene(SubSceneId.BeautyShop);
        Assert.That(layers.IsVisible(box.LoadLayer), Is.False, "Dialog layer 25 is hidden in BeautyShop");

        box.DrawOverPopupModal(source, true);
        Assert.That(box.DrawLayer, Is.EqualTo(CommonDepth.PopupModal));
        Assert.That(layers.IsVisible(box.DrawLayer), Is.True, "PopupModal stays visible in BeautyShop");

        box.DrawOverPopupModal(source, false);
        Assert.That(box.DrawLayer, Is.EqualTo(box.LoadLayer));
    }
}
