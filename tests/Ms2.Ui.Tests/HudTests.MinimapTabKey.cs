using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The minimap's held action (minimapExtendView, Tab in the default table): UIMinimapDialog::vfunc_13
/// (uiminimapentity.cpp:1346-1366), OnTabKeyDown (:2054) and OnTabKeyUp (:2039).</summary>
public partial class HudTests
{
    [Test]
    public void MinimapTabKeyHoldsTheLargeMapWhileTheActionIsDown()
    {
        var (c, h) = NpcMinimap();
        var layers = new List<int>();
        c.DepthLayerSwapped += layers.Add;
        Assert.That(c.TabHeld, Is.False);

        c.TabKeyPoll(pressed: true, released: false, textFieldFocused: false, appActive: true);
        Assert.That(c.TabHeld, Is.True, "a press shows the large map");
        Assert.That(layers, Is.EqualTo(new[] { MinimapController.TabDrawLayer }), "drawn in layer 26 meanwhile");

        c.TabKeyPoll(false, true, false, true);
        Assert.That(c.TabHeld, Is.False, "the release lets it go");
        Assert.That(layers, Is.EqualTo(new[] { MinimapController.TabDrawLayer, c.LoadLayer }), "and back in its own layer");
        Assert.That(h.RT.Errors, Is.Empty);
    }

    [Test]
    public void MinimapTabKeyIsIgnoredInATextFieldAndLetGoWhenTheWindowIsInactive()
    {
        var (c, _) = NpcMinimap();
        c.TabKeyPoll(true, false, textFieldFocused: true, appActive: true);
        Assert.That(c.TabHeld, Is.False, "a press with a text field focused does nothing");

        c.TabKeyPoll(true, false, false, true);
        Assert.That(c.TabHeld, Is.True);
        c.TabKeyPoll(false, false, false, appActive: false);
        Assert.That(c.TabHeld, Is.False, "the window lost the focus with the key held");
        c.TabKeyPoll(false, true, false, true);
        Assert.That(c.TabHeld, Is.False, "a release without a hold does nothing");
    }

    [Test]
    public void MinimapTabKeyNeedsAMovieAndAMinimap()
    {
        var (forced, _) = NpcMinimap(m => m.MinimapInvisible = true);
        forced.TabKeyPoll(true, false, false, true);
        Assert.That(forced.TabHeld, Is.False, "a field with no minimap stays small (m_forceMinimize)");

        var none = new MinimapController();
        Assert.DoesNotThrow(() => none.TabKeyPoll(true, false, false, true), "no movie, nothing to do");
        Assert.That(none.TabHeld, Is.False);
    }

    [Test]
    public void MinimapGuideHoldKeepsTheLargeMapAgainstTheKey()
    {
        var (c, _) = NpcMinimap();
        c.GuideMaximize(true);
        Assert.That(c.TabHeld, Is.True);
        c.TabKeyPoll(false, true, false, true);
        Assert.That(c.TabHeld, Is.True, "the key's release does not let go of the guide's hold (m_1fb)");
        c.GuideMaximize(false);
        Assert.That(c.TabHeld, Is.False);
        c.TabKeyPoll(true, false, false, true);
        Assert.That(c.TabHeld, Is.True, "the key works again after the guide's hold");
    }
}
