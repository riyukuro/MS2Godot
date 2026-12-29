using System;
using System.Numerics;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

public sealed class SunSquareTests
{
    static SeenArea Seen(float x, float y, float width, float height) => new(new(x - width / 2, y - height / 2), new(x + width / 2, y + height / 2), 1000);

    [Test]
    public void A_larger_map_comes_at_once_and_goes_after_two_seconds()
    {
        var q = new SunSquare();
        bool Look(float width, bool small, ulong now) => q.Cover(Seen(0, 0, width, 100), Vector2.Zero, q.Center, small, now);
        Assert.That((Look(1000, false, 1), q.Size), Is.EqualTo((true, 2048)));
        Assert.That((Look(5000, false, 10), q.Size), Is.EqualTo((true, 4096)));
        Assert.That((Look(9000, false, 20), q.Size), Is.EqualTo((true, SunShadowBox.Fitted)));
        Assert.That((Look(9000, false, 30), q.Size), Is.EqualTo((false, SunShadowBox.Fitted)));
        Assert.That((Look(1000, false, 100), q.Size, q.Waiting), Is.EqualTo((false, SunShadowBox.Fitted, true)));
        Assert.That((Look(9000, false, 1500), q.Waiting), Is.EqualTo((false, false)));   // needed again: the wait begins anew
        Assert.That((Look(5000, false, 2000), q.Size), Is.EqualTo((false, SunShadowBox.Fitted)));
        Assert.That((Look(5000, false, 3999), q.Size), Is.EqualTo((false, SunShadowBox.Fitted)));
        Assert.That((Look(5000, false, 4000), q.Size, q.Waiting), Is.EqualTo((true, 4096, false)));
        q.Leave();
        Assert.That((Look(1000, false, 4100), q.Size), Is.EqualTo((true, 2048)));
    }

    /// <summary>The view turns on the spot and shows ground of changing width to a side: what it shows is always held, or on a small card
    /// has the wide border.</summary>
    [TestCase(false, 3300, 3800), TestCase(false, 4200, 5500), TestCase(true, 4200, 5500), TestCase(true, 3300, 5500)]
    public void A_turning_view_tells_the_engine_only_what_changed(bool small, float least, float most)
    {
        var q = new SunSquare();
        int told = 0, views = 0;
        for (float a = 0; a < 720; a += 0.25f, views++)
        {
            var seen = At(a, least, most, out var clients);
            var was = (q.Size, q.Center, q.Border);
            bool tell = q.Cover(seen, clients, q.Center, small, (ulong)(views * 8 + 1));
            Assert.That(tell, Is.EqualTo(was != (q.Size, q.Center, q.Border)), $"at {a}");
            if (tell) told++;
            float half = SunShadowBox.HalfOf(q.Size);
            Assert.That(SunShadowBox.Holds(q.Center, seen, half) ? q.Border == SunShadowBox.Fade : small && q.Border > SunShadowBox.Fade, Is.True, $"at {a}: {q.Border}");
        }
        TestContext.Out.WriteLine($"told {told} of {views}");
        Assert.That(told, Is.LessThan(views / 3));
    }

    static SeenArea At(float degrees, float least, float most, out Vector2 clients)
    {
        var (sin, cos) = MathF.SinCos(degrees * MathF.PI / 180);
        clients = new(1100 * sin, 1100 * cos);
        return Seen(1300 * sin, 1300 * cos, least + (most - least) * MathF.Abs(sin), least + (most - least) * MathF.Abs(cos));
    }

    [Test]
    public void A_view_that_stays_wider_than_the_square_tells_nothing_more()
    {
        var q = new SunSquare();
        var seen = Seen(200, 0, 5000, 3000);
        Assert.That(q.Cover(seen, Vector2.Zero, q.Center, true, 1), Is.True);
        for (int i = 0; i < 100; i++)
            Assert.That(q.Cover(Seen(200 + i * 0.1f, 0, 5000, 3000), new(i * 0.1f, 0), q.Center, true, (ulong)(2 + i)), Is.False);
    }

    [Test]
    public void A_look_takes_no_memory()
    {
        var q = new SunSquare();
        ulong now = 1;
        Assert.That(Alloc.Least(() =>
        {
            for (int i = 0; i < 500; i++) { var seen = At(i, 3300, 9000, out var clients); q.Cover(seen, clients, q.Center, (i & 1) == 0, now += 8); }
        }), Is.Zero);
    }
}
