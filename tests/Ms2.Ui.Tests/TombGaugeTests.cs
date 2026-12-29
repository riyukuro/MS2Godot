using System.Text;
using Ms2.Avm2;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The gauge over a tomb that is drawn without its movie shows in every frame what the movie's clip shows.</summary>
[DataFixture]
public class TombGaugeTests
{
    sealed class Gauges : UiController
    {
        public override string Movie => "uitombgaugebar";
        protected override string EntityMethod => "createEntity";
    }

    [Test, GameData]
    public void ItGoesThroughTheMoviesFrames()
    {
        var c = new Gauges();
        var packs = TestData.Packs(DataSets.Dir());
        var (_, player) = TestData.Movies(packs).Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        player.StageW = 1280;
        player.StageH = 720;
        var host = new UiHost(player, c, new UiModel(GameTables.Shared(packs, "en")));
        host.Load();
        for (int i = 0; i < 5; i++) player.Tick();
        var clip = host.Invoke(host.Entity, "createEntity", 7.0, "tombGaugeBar", false);
        host.Invoke(clip, "validateNow");
        host.SetVisible(clip, true);
        var own = new TombSteps();
        var wrong = new StringBuilder();
        void Then(string what, int frames)
        {
            for (int i = 0; ; i++)
            {
                int theirs = (int)Rt.ToNumber(host.Get(clip, "currentFrame")) - 1;
                if (theirs != own.Frame) wrong.AppendLine($"{what}, {i} frames later: the movie {theirs}, ours {own.Frame}");
                if (i == frames) return;
                player.Tick();
                own.Step();
            }
        }
        void Start(int frames) { host.Invoke(clip, "gotoAndPlay", "start"); own.Start(); Then("start", frames); }
        void Hit(int stage, int frames) { host.Invoke(clip, "gotoAndPlay", "hit" + stage); own.Hit(stage); Then("hit " + stage, frames); }
        Start(20);
        for (int stage = 4; stage >= 0; stage--) Hit(stage, 20);
        Assert.That(own.Running, Is.False);
        // hits of several players, one during another, more than one stage at once, and a new tomb in the middle of a hit
        Start(3); Hit(4, 5); Hit(3, 0); Hit(1, 9); Hit(1, 2); Start(12); Hit(0, 30);
        Assert.That(Convert.ToString(host.Get(host.Child("m_remainTime", clip), "text")), Is.Empty, "no seconds before the first");
        if (wrong.Length > 0) Assert.Fail(wrong.ToString(0, Math.Min(wrong.Length, 4000)));
    }

    [Test]
    public void AStageWithoutFramesChangesNothing()
    {
        var steps = new TombSteps();
        steps.Hit(2);
        steps.Step();
        int at = steps.Frame;
        steps.Hit(5);
        steps.Hit(-1);
        Assert.That((steps.Frame, steps.Running), Is.EqualTo((at, true)));
        Assert.That(TombSteps.FirstOf(0) + TombSteps.HitRun - 1, Is.EqualTo(TombSteps.Last));
    }
}
