using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Where the offer buttons stand on a phone (<see cref="SmartPushPlace"/>).</summary>
public class SmartPushPlaceTests
{
    const double High = NativeSmartPush.LabelY + NativeSmartPush.LabelH - NativeSmartPush.BubbleY;

    static readonly (PhoneScreen Screen, RectD Stick, RectD Buttons, RectD Globe)[] Phones =
    [
        (new(3120, 1440, 512, 145, 0, 0, 0), new(256, 636, 443, 443), new(1907, 608, 1055, 761), new(1417, 1040, 286, 400)),
        (new(2400, 1080, 405, 0, 0, 110, 0), new(232, 436, 351, 351), new(1410, 423, 836, 602), new(1129, 850, 143, 200)),
        (new(1280, 720, 270), new(190, 379, 182, 182), new(697, 376, 433, 312), new(592, 559, 98, 140)),
    ];

    static bool Cross(RectD a, RectD b) => a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;

    /// <summary>One to six offers are whole inside the safe area and off the controls and the globe, on both hands and all phones.</summary>
    [Test]
    public void KeepOffTheControlsAndTheEdges()
    {
        foreach (var (screen, stick, buttons, globe) in Phones)
            foreach (bool mirrored in new[] { false, true })
                for (int n = 1; n <= 6; n++)
                {
                    RectD Of(RectD b) => mirrored ? b with { X = screen.Width - b.X - b.W } : b;
                    var (s, b, g) = (Of(stick), Of(buttons), Of(globe));
                    double w = n * 105 - 5;
                    var p = SmartPushPlace.Of(screen, 1, w, High, s, b, [g, default]);
                    var box = new RectD(p.X, p.Y, w * p.Scale, High * p.Scale);
                    string at = $"{screen.Width} mirrored {mirrored}, {n} offers: {box}";
                    Assert.That(box.X, Is.GreaterThanOrEqualTo(screen.Left), at);
                    Assert.That(box.X + box.W, Is.LessThanOrEqualTo(screen.Width - screen.Right + 1), at);
                    Assert.That(box.Y, Is.GreaterThanOrEqualTo(0), at);
                    Assert.That(Cross(box, s) || Cross(box, b) || Cross(box, g), Is.False, at);
                    // a button takes a finger and its caption can be read
                    Assert.That(NativeSmartPush.Button * p.Scale, Is.GreaterThanOrEqualTo(Math.Min(PhoneMetrics.TapMm * screen.Dpi / 25.4, 141.0 * screen.Height / 1440)), at);
                    Assert.That(15 * p.Scale, Is.GreaterThanOrEqualTo(34.0 * screen.Height / 1440), at);
                }
    }

    /// <summary>A row too wide to stand between the controls goes over them, and still off the kill count above it.</summary>
    [Test]
    public void ALongRowIsUnderTheKillCount()
    {
        var (screen, stick, buttons, globe) = Phones[1];
        const double w = 1200;
        var free = SmartPushPlace.Of(screen, 1, w, 92, stick, buttons, [globe]);
        RectD kills = new(free.X + 200, free.Y - 110, 384, 114);
        var p = SmartPushPlace.Of(screen, 1, w, 92, stick, buttons, [globe], kills);
        var box = new RectD(p.X, p.Y, w * p.Scale, 92 * p.Scale);
        Assert.That(box.X, Is.LessThan(stick.X + stick.W), "too wide to stand between them");
        Assert.That(Cross(box, kills) || Cross(box, stick) || Cross(box, buttons), Is.False, $"{box}");
        Assert.That(p.Y, Is.GreaterThan(free.Y), "it has moved down for it");
    }

    [Test]
    public void ARowWiderThanTheScreenIsMadeSmaller()
    {
        var (screen, stick, buttons, globe) = Phones[2];
        var p = SmartPushPlace.Of(screen, 1, 2000, High, stick, buttons, [globe]);
        Assert.That(p.X, Is.GreaterThanOrEqualTo(0));
        Assert.That(p.X + 2000 * p.Scale, Is.LessThanOrEqualTo(1281));
    }
}
