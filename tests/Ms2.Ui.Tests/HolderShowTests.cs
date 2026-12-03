using Ms2.Ui;
using NUnit.Framework;

namespace Ms2Godot.Tests;

/// <summary>A view's holder node is shown only when its object is visible and something under it draws.</summary>
public class HolderShowTests
{
    [Test]
    public void ANewHolderThatDrawsNothingIsHidden()
    {
        var s = HolderShow.New(true);
        s.Visible = true;
        s.Draws = false;
        Assert.That(s.Update(), Is.True, "the node starts shown, so it is set hidden");
        Assert.That(s.Shown, Is.False);
        Assert.That(s.Update(), Is.False, "and set only once");
    }

    [Test]
    public void ContentOrADrawingChildShowsItAgain()
    {
        var s = HolderShow.New(true);
        s.Visible = true;
        s.Update();
        s.Draws = true;
        Assert.That(s.Update(), Is.True);
        Assert.That(s.Shown, Is.True);
    }

    [Test]
    public void AHiddenObjectStaysHiddenWhateverItDraws()
    {
        var s = HolderShow.New(true);
        s.Visible = false;
        s.Draws = true;
        Assert.That(s.Update(), Is.True);
        Assert.That(s.Shown, Is.False);
        var d = HolderShow.New(false);
        d.Draws = true;
        Assert.That(d.Update(), Is.False, "a deferred holder made hidden is not set again");
        Assert.That(d.Shown, Is.False);
    }
}
