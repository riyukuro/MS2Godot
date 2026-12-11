using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>UISceneGamePlay::vfunc_14 (@0x141aca2b0, uiscenegame.cpp:1112-1115) and HandleDebugHotkeys (@0x141aca870,
/// :1428-1436): the interact key runs the current action only from the field scene, as the current sub scene, for a pc that
/// is not dead and holds no state flag. GitHub issue #96.</summary>
public class InteractKeyGateTests
{
    [Test]
    public void TheKeyRunsInTheFieldSceneForALivePcWithNoFlag() =>
        Assert.That(InputBlock.InteractKeyRuns(SubSceneId.Field, false, 0), Is.True);

    [TestCase(SubSceneId.CutScene)]
    [TestCase(SubSceneId.Talk)]
    [TestCase(SubSceneId.BeautyShop)]
    [TestCase(SubSceneId.UiHidden)]
    [TestCase(SubSceneId.MiniGame)]
    [TestCase(SubSceneId.InstanceEntry)]
    public void NoOtherSubSceneRunsTheKey(int subScene) =>
        Assert.That(InputBlock.InteractKeyRuns(subScene, false, 0), Is.False);

    [Test]
    public void ADeadPcRunsNoAction() => Assert.That(InputBlock.InteractKeyRuns(SubSceneId.Field, true, 0), Is.False);

    [TestCase(0x20u)]   // the cut scene key group's move channel
    [TestCase(0x1u)]
    public void AStateFlagRunsNoAction(uint flags) =>
        Assert.That(InputBlock.InteractKeyRuns(SubSceneId.Field, false, flags), Is.False);

    [Test]
    public void TheCutSceneStopsTheKeyUntilItIsLeft()
    {
        var l = new MovieLayers();
        l.EnterCutScene();
        Assert.That(InputBlock.InteractKeyRuns(l.CurrentSubScene, false, 0), Is.False);
        l.LeaveCutScene();
        Assert.That(InputBlock.InteractKeyRuns(l.CurrentSubScene, false, 0), Is.True);
    }
}
