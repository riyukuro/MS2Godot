using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Where the action key's caption stands on a phone (<see cref="ActionCaptionPlace"/>).</summary>
public class ActionCaptionPlaceTests
{
    static readonly PhoneScreen Large = new(3120, 1440, 512, 145, 0, 0, 0);
    static readonly RectD Stick = new(256, 636, 443, 443), Buttons = new(1907, 608, 1055, 761), Chat = new(2512, 182, 605, 141);

    static RectD Box(ActionCaptionPlace p, double w) => new(p.X, p.Y, w * p.Scale, NativeActionTooltip.PanelH * p.Scale);

    static ActionCaptionPlace At(PhoneScreen screen, double x, double y, double w, params RectD[] others) =>
        ActionCaptionPlace.Of(screen, 1, x, y, w, NativeActionTooltip.PanelH, others);

    [Test]
    public void StaysAtItsTargetAndIsLargeEnoughToRead()
    {
        var place = At(Large, 1200, 500, 120, Stick, Buttons, Chat);
        Assert.That((place.X, place.Y), Is.EqualTo((1200f, 500f)));
        Assert.That(place.Scale * 15, Is.GreaterThanOrEqualTo(34));
    }

    /// <summary>Wherever the target is, the caption is whole inside the safe area and off the controls, on both hands and all phones.</summary>
    [Test]
    public void KeepsOffTheControlsAndTheEdges()
    {
        (PhoneScreen, RectD, RectD, RectD)[] phones =
        [
            (Large, Stick, Buttons, Chat),
            (new(2400, 1080, 405, 0, 0, 110, 0), new(232, 436, 351, 351), new(1410, 423, 836, 602), new(1918, 182, 479, 112)),
            (new(1280, 720, 270), new(190, 379, 182, 182), new(697, 376, 433, 312), new(900, 90, 360, 60)),
        ];
        foreach (var (screen, stick, buttons, chat) in phones)
            foreach (bool mirrored in new[] { false, true })
                foreach (double w in new[] { 60.0, 219, 400 })
                    for (int x = -200; x < screen.Width + 200; x += 170)
                        for (int y = -100; y < screen.Height + 100; y += 130)
                        {
                            RectD Of(RectD b) => mirrored ? b with { X = screen.Width - b.X - b.W } : b;
                            RectD[] others = [Of(stick), Of(buttons), Of(chat), default];
                            var box = Box(At(screen, x, y, w, others), w);
                            string at = $"{screen.Width} mirrored {mirrored} width {w} at {x},{y}";
                            Assert.That(box.X, Is.GreaterThanOrEqualTo(screen.Left), at);
                            Assert.That(box.Y, Is.GreaterThanOrEqualTo(0), at);
                            Assert.That(box.X + box.W, Is.LessThanOrEqualTo(screen.Width - screen.Right + 1), at);
                            Assert.That(box.Y + box.H, Is.LessThanOrEqualTo(screen.Height + 1), at);
                            foreach (var o in others)
                                Assert.That(o.W > 0 && box.X < o.X + o.W && o.X < box.X + box.W && box.Y < o.Y + o.H && o.Y < box.Y + box.H, Is.False, at);
                        }
    }

    /// <summary>With no free place, it stays at its target.</summary>
    [Test]
    public void WithoutAFreePlaceItStaysAtItsTarget()
    {
        var place = At(Large, 1200, 500, 120, new RectD(0, 0, 3120, 1440));
        Assert.That((place.X, place.Y), Is.EqualTo((1200f, 500f)));
    }

    [Test]
    public void ACaptionWiderThanTheScreenIsMadeSmaller()
    {
        var box = Box(At(Large, 1200, 500, 2000), 2000);
        Assert.That(box.X, Is.GreaterThanOrEqualTo(145));
        Assert.That(box.X + box.W, Is.LessThanOrEqualTo(3120));
    }
}
