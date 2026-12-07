using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>GFxSceneService::GetSubSceneId (gfxsceneservice.cpp:125-143): the one sub scene current, as the guide's gameScene
/// condition and the HUD's sub scene checks read it.</summary>
public class MovieLayersSubSceneTests
{
    [Test]
    public void TheCurrentSubSceneFollowsTheTalkAndCutSceneEntries()
    {
        var l = new MovieLayers();
        Assert.That(l.CurrentSubScene, Is.EqualTo(SubSceneId.Field));
        l.EnterTalk();
        Assert.That(l.CurrentSubScene, Is.EqualTo(SubSceneId.Talk));
        l.LeaveTalk();
        Assert.That(l.CurrentSubScene, Is.EqualTo(SubSceneId.Field));
        l.EnterSubScene(SubSceneId.BeautyShop);
        Assert.That(l.CurrentSubScene, Is.EqualTo(SubSceneId.BeautyShop));
        l.LeaveSubScene(SubSceneId.BeautyShop);
        l.EnterCutScene();
        Assert.That(l.CurrentSubScene, Is.EqualTo(SubSceneId.CutScene));
        l.LeaveCutScene();
        Assert.That(l.CurrentSubScene, Is.EqualTo(SubSceneId.Field));
    }
}
