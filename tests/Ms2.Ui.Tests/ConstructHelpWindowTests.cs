using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The list of the build mode's keys as the engine draws it, over the real controller (needs MS2_DATA).</summary>
[DataFixture]
public class ConstructHelpWindowTests
{
    static (ConstructHelpDialogController C, ProgressHand Hand) Make(bool? planning = false, bool own = true, double taken = 0)
    {
        var c = new ConstructHelpDialogController { PlotMode = () => planning, OwnHomeWithoutVisitors = () => own, ServiceReady = () => true, TakenRight = () => taken };
        return (c, new ProgressHand(c, ProgressData.Of.Model(50), false, () => { var h = new ConstructHelpWindowHost(c); return (h, h.Window); }, null));
    }

    [GameData]
    [Test]
    public void ItStandsAtTheRightEdgeAsTheControllerPlacesIt()
    {
        (double, double) At(ProgressHand h) { h.Run(1); return (h.PcHost.Entity.x, h.PcHost.Entity.y); }
        Assert.That(At(Make().Hand), Is.EqualTo((1920 - ConstructHelpWindow.W, 33.0)), "the owner's");
        Assert.That(At(Make(own: false).Hand), Is.EqualTo((1920 - ConstructHelpWindow.W - 300, 0.0)), "beside the visitors' part");
        Assert.That(At(Make(taken: .25).Hand), Is.EqualTo((1920 - ConstructHelpWindow.W - 485, 0.0)), "beside the project window");
    }

    [GameData]
    [Test]
    public void ItFoldsToItsTitleAndOpensAgain()
    {
        var (c, hand) = Make();
        var w = (ConstructHelpWindow)hand.Pc;
        double high = w.Height;
        hand.Redraws("the fold", () => hand.Click(ConstructHelpSpot.Fold));
        Assert.That((w.Folded, w.Height, hand.PcHost.Entity.height), Is.EqualTo((true, 63.0, 63.0)), "the field behind it is free");
        hand.Click(ConstructHelpSpot.Fold);
        Assert.That((w.Folded, w.Height), Is.EqualTo((false, high)));
        Assert.That(c.EscapeKey(), Is.False, "Esc is not for a part of the display");
        Assert.That(c.IsClosed, Is.False);
        hand.StaysWhole(0, () => w.View.Fit, ConstructHelpSpot.Fold);
    }

    [GameData]
    [Test]
    public void ThePlannerReadsThatNothingCanBeUsed()
    {
        var w = (ConstructHelpWindow)Make(planning: true).Hand.Pc;
        Assert.That((w.View.Planning, w.Height), Is.EqualTo((true, 649.0)));
        Assert.That(((ConstructHelpWindow)Make(planning: null).Hand.Pc).View.Planning, Is.False, "without the house's service it is the plain list");
    }
}
