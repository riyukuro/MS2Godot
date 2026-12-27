using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Where the shield bar and the gauge hang on a phone (<see cref="FightBarPlace"/>).</summary>
public class FightBarPlaceTests
{
    static readonly PhoneScreen[] Screens = [new(3120, 1440, 512, 145, 0, 0, 0), new(2400, 1080, 400, 80, 0, 0, 0), new(1280, 720, 267, 0, 0, 0, 0), new(1280, 720, 267, 0, 30, 0, 0)];
    static readonly (double W, double H, double Letters)[] Bars = [(NativeScoreGauge.Width, NativeScoreGauge.Height, NativeScoreGauge.Letters), (NativeShieldBar.Width, NativeShieldBar.Height, NativeShieldBar.Letters)];

    [Test]
    public void TheyHangInTheMiddleUnderTheBossBarAndCanBeRead([ValueSource(nameof(Screens))] PhoneScreen screen, [Values(1, 1.5, 2)] double text, [Values(0f, .15f)] float boss)
    {
        float over = boss * screen.Height, left = screen.Width * .22f, right = screen.Width * .8f;
        foreach (var (w, h, letters) in Bars)
        {
            var place = FightBarPlace.Of(screen, text, 1, over, left, right, w, h, letters);
            Assert.Multiple(() =>
            {
                Assert.That(place.X + w * place.Scale / 2, Is.EqualTo(screen.Width / 2.0).Within(1));
                Assert.That(place.Y, Is.GreaterThan(Math.Max(over, screen.Top)));
                Assert.That(place.Foot, Is.GreaterThanOrEqualTo(place.Y + h * place.Scale - 1));
                Assert.That(letters * place.Scale, Is.GreaterThanOrEqualTo(1.7 * screen.Dpi / 25.4 - .01), "the letters");
                Assert.That(place.X, Is.GreaterThan(left));
                Assert.That(place.X + w * place.Scale, Is.LessThan(right));
            });
            over = place.Foot;      // the next one under it
        }
    }

    [Test]
    public void ALargerTextMakesThemLargerWhereThereIsRoom()
    {
        var screen = Screens[0];
        foreach (var (w, h, letters) in Bars)
        {
            float Scale(double text) => FightBarPlace.Of(screen, text, 1, 0, 0, screen.Width, w, h, letters).Scale;
            Assert.That(Scale(1.2), Is.EqualTo(Scale(1) * 1.2).Within(1e-3));
            Assert.That(Scale(.5), Is.EqualTo(Scale(1)), "never under what can be read");
        }
    }

    [Test]
    public void ADuelsNamesAreReadableOrAsLargeAsTheRoomAllows([ValueSource(nameof(Screens))] PhoneScreen screen, [Values(1, 1.5, 2)] double text)
    {
        FightBarPlace Of(float pcScale, double left, double right) => FightBarPlace.Of(screen, text, pcScale, 0, (float)(left * screen.Width), (float)(right * screen.Width),
            NativeDuelBar.Width, NativeDuelBar.Height, NativeDuelBar.Letters, true);
        double least = 1.7 * screen.Dpi / 25.4 / NativeDuelBar.Letters;
        var free = Of(.3f, 0, 1);
        Assert.That(free.Scale, Is.GreaterThanOrEqualTo(least - 1e-3), "nothing stands beside it");
        var narrow = Of(.3f, .24, .8);
        Assert.Multiple(() =>
        {
            Assert.That(narrow.Scale, Is.LessThan(free.Scale));
            Assert.That(narrow.X, Is.GreaterThan(.24 * screen.Width), "clear of what stands at the left");
            Assert.That(narrow.X + NativeDuelBar.Width * narrow.Scale, Is.LessThan(.8 * screen.Width), "and at the right");
            Assert.That(Of((float)(least * .9), .4, .6).Scale, Is.EqualTo(least * .9).Within(1e-3), "never smaller than the client has it");
        });
    }
}
