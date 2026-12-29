using System;
using System.Numerics;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

public sealed class SunShadowBoxTests
{
    [TestCase(2, true)]      // follow
    [TestCase(3, false)]     // fly-by
    [TestCase(4, false)]     // lock
    [TestCase(5, false)]     // action
    [TestCase(6, false)]     // tool
    [TestCase(0x10, true)]   // local
    [TestCase(HomeCameraMode.ModeId, true)]
    [TestCase(0x12, true)]   // boss
    [TestCase(0x13, true)]   // look-center
    public void The_cameras_with_a_target_take_the_square(int mode, bool square) => Assert.That(SunShadowBox.FollowsTarget(mode), Is.EqualTo(square));

    [Test]
    public void The_push_ahead_is_not_made_longer_again()
    {
        var view = Vector3.Normalize(new Vector3(0, -3, -4));   // 0.8 of it lies on the ground
        var c = SunShadowBox.Center(new Vector3(10, 20, 30), view);
        Assert.That(Vector3.Distance(c, new Vector3(10, 20, 30 - 1200)), Is.LessThan(0.01f));
        Assert.That(SunShadowBox.Center(new Vector3(10, 20, 30), -Vector3.UnitY), Is.EqualTo(new Vector3(10, 20, 30)));
    }

    [Test]
    public void The_filter_is_three_of_the_clients_texels_wide()
    {
        Assert.That(2 * SunShadowBox.FilterHalf, Is.EqualTo(5.859f).Within(0.001f));
    }

    [Test]
    public void The_range_reaches_past_the_farthest_seen_piece_and_ends_where_the_look_does()
    {
        Assert.That(SunShadowBox.RangeFor(4000, 4000, 1500), Is.EqualTo(4000));
        Assert.That(0.8f * SunShadowBox.RangeFor(4000, 6500, 3900), Is.GreaterThanOrEqualTo(3900));
        Assert.That(SunShadowBox.RangeFor(4000, 6500, 6500), Is.EqualTo(6500));
        Assert.That(SunShadowBox.HalfOf(SunShadowBox.Atlas), Is.EqualTo(SunShadowBox.ClientHalf));
    }

    [Test]
    public void The_square_moves_no_farther_than_the_seen_ground_asks()
    {
        float m = SunShadowBox.Margin, half = SunShadowBox.ClientHalf;
        SeenArea Seen(float x0, float y0, float x1, float y1) => new(new(x0, y0), new(x1, y1), 1000);
        // what the client's square holds leaves it where it is
        var held = Seen(-1900, -900, 1500, 1900);
        Assert.That(SunShadowBox.AtlasFor(held), Is.EqualTo(SunShadowBox.Atlas));
        Assert.That(SunShadowBox.Place(Vector2.Zero, held, half), Is.EqualTo(Vector2.Zero));
        // ground past one side pulls it there, by as much
        var past = Seen(-2300, -900, 1000, 900);
        Assert.That(SunShadowBox.AtlasFor(past), Is.EqualTo(SunShadowBox.Atlas));
        Assert.That(SunShadowBox.Place(Vector2.Zero, past, half), Is.EqualTo(new Vector2(-300 - m, 0)));
        // wider than the square: a larger map with the same texel, which holds all of it
        var wide = Seen(-3000, -900, 2000, 900);
        int atlas = SunShadowBox.AtlasFor(wide);
        Assert.That(atlas, Is.EqualTo(4096));
        half = atlas * SunShadowBox.ClientTexel / 2;
        var c = SunShadowBox.Place(Vector2.Zero, wide, half);
        Assert.That(c.X - half, Is.LessThanOrEqualTo(-3000 - m + 0.01f));
        Assert.That(c.X + half, Is.GreaterThanOrEqualTo(2000 + m - 0.01f));
        Assert.That(SunShadowBox.Holds(c, wide, half), Is.True);
        Assert.That(SunShadowBox.Holds(c + new Vector2(2000, 0), wide, half), Is.False);
        // a card whose largest map does not hold it
        Assert.That(SunShadowBox.AtlasFor(wide, 4095), Is.EqualTo(2048));
        Assert.That(SunShadowBox.Holds(SunShadowBox.Place(Vector2.Zero, wide, SunShadowBox.ClientHalf), wide, SunShadowBox.ClientHalf), Is.False);
        // the engine takes only powers of two: another side would be another texel
        for (float w = 100; w < 20000; w += 90)
            Assert.That(System.Numerics.BitOperations.IsPow2(SunShadowBox.AtlasFor(Seen(0, 0, w, 50))), Is.True);
        Assert.That(SunShadowBox.Place(new(7, 8), SeenArea.None, half), Is.EqualTo(new Vector2(7, 8)));
    }
}
