using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

[TestFixture]
[NonParallelizable]
public class HomeMenuEntryTests
{
    [Test] public void HomeMapTypeOpens() => Assert.That(HomeMenuEntry.Decide(3, true, false), Is.True);
    [TestCase(0)] [TestCase(1)] [TestCase(2)] [TestCase(4)]
    public void OtherMapTypesDoNot(int type) => Assert.That(HomeMenuEntry.Decide(type, true, false), Is.False);
    [Test] public void NoFieldDataDoesNot() => Assert.That(HomeMenuEntry.Decide(null, true, false), Is.False);
    [Test] public void AlreadyOpenIsNotReopened() => Assert.That(HomeMenuEntry.Decide(3, true, true), Is.False);
    [Test] public void NoLocalPlayerDoesNot() => Assert.That(HomeMenuEntry.Decide(3, false, false), Is.False);

    // uiservice.cpp:766-769: 0x4f7f follows 0x4f7c only in plot mode 2 (bTab2)
    [Test] public void PlotModeTwoOpensTheBlueprintMarket() => Assert.That(HomeMenuEntry.OpensBlueprintMarket(3, true, 2, false), Is.True);
    [TestCase(0)] [TestCase(1)] [TestCase(3)]
    public void OtherPlotModesDoNotOpenTheMarket(int mode) => Assert.That(HomeMenuEntry.OpensBlueprintMarket(3, true, mode, false), Is.False);
    [TestCase(null, true, false)] [TestCase(2, true, false)] [TestCase(3, false, false)] [TestCase(3, true, true)]
    public void TheMarketNeedsTheHomeMapThePlayerAndNoOpenMarket(int? mapType, bool player, bool open)
        => Assert.That(HomeMenuEntry.OpensBlueprintMarket(mapType, player, 2, open), Is.False);

    sealed class OpenMenu : HomeMenuDialogController
    {
        public OpenMenu() : base(null) { MarkOpen(); }
        protected override bool TweenEnabled => false;
        public override void SaveTransform() { }   // no movie host in this test
    }

    [Test]
    public void ASceneLeaveClosesTheOpenMenu()
    {
        var menu = new OpenMenu();
        var leave = HomeMenuEntry.SceneLeaveHandler(() => menu);
        SceneChange.SceneLeft += leave;
        try
        {
            Assert.That(menu.IsClosed, Is.False);
            Assert.That(menu.KeptAtSceneLeave, Is.False, "0x4f7c sets only flag 0");
            SceneChange.StateChanged();             // GFxSceneService::SetScene via the scene-state change
            Assert.That(menu.IsClosed, Is.True);
            SceneChange.GameSceneLeft();            // closed already: nothing, no throw
            Assert.That(menu.IsClosed, Is.True);
        }
        finally { SceneChange.SceneLeft -= leave; }
    }

    [Test]
    public void ASceneLeaveWithoutAnOpenMenuDoesNothing()
    {
        var leave = HomeMenuEntry.SceneLeaveHandler(() => null);
        SceneChange.SceneLeft += leave;
        try { Assert.DoesNotThrow(SceneChange.GameSceneLeft); }
        finally { SceneChange.SceneLeft -= leave; }
    }
}
