using System;
using System.Numerics;
using Ms2.Formats.Options;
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

    static readonly SunMapLevel Low = ShadowOptions.MapOf(ShadowOptions.Low);
    static readonly float LowHalf = SunShadowBox.HalfOf(Low.Square);

    /// <summary>The axes across a sun that shines this way, turned 45 degrees about it as the client's square is.</summary>
    static (Vector3 X, Vector3 Y) Across(Vector3 sun)
    {
        var f = Vector3.Normalize(sun);
        var r = Vector3.Normalize(Vector3.Cross(f, Vector3.UnitY)); var u = Vector3.Cross(r, f);
        return (Vector3.Normalize(r + u), Vector3.Normalize(u - r));
    }

    static readonly Vector3[] Suns = { new(1, -1, 0.3f), new(-0.3f, -1, -0.2f), new(0.2f, -0.5f, 1), new(0.01f, -1, 0) };

    /// <summary>How much of its shadow a point has in the low square: the engine's ramp along the border.</summary>
    static float Strength(Vector2 p, Vector2 centre, float border)
    {
        var d = Vector2.Abs(p - centre);
        float t = Math.Clamp((LowHalf - MathF.Max(d.X, d.Y)) / border, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    static Vector2 Wanted(Vector3 target, Vector3 forward, Vector3 x, Vector3 y)
    {
        var c = SunShadowBox.Center(target, forward, LowHalf);
        return SunShadowBox.PlaceNear(new(Vector3.Dot(c, x), Vector3.Dot(c, y)), new(Vector3.Dot(target, x), Vector3.Dot(target, y)), LowHalf);
    }

    static Vector3 Forward(float yaw, float pitch)
    {
        var (sy, cy) = MathF.SinCos(yaw * MathF.PI / 180); var (sp, cp) = MathF.SinCos(pitch * MathF.PI / 180);
        return new(sy * cp, sp, cy * cp);
    }

    /// <summary>Wherever the camera looks, also level or up, the shadow at the character is whole at Low.</summary>
    [Test]
    public void Low_never_thins_the_shadow_at_the_target([Range(0, 3)] int sun)
    {
        var (x, y) = Across(Suns[sun]);
        var target = new Vector3(4000, 900, -2500);
        var at = new Vector2(Vector3.Dot(target, x), Vector3.Dot(target, y));
        for (float yaw = 0; yaw < 360; yaw += 5)
            for (float pitch = -89; pitch <= 40; pitch += 3)
            {
                var c = Wanted(target, Forward(yaw, pitch), x, y);
                foreach (var side in new Vector2[] { new(0, 0), new(180, 180), new(-180, 180), new(180, -180), new(-180, -180) })
                    Assert.That(Strength(at + side, c, SunShadowBox.LongFade), Is.EqualTo(1f).Within(0.001f), $"yaw {yaw}, pitch {pitch}, {side}");
            }
    }

    /// <summary>
    /// What a player does at Low, 60 frames a second: walking, riding, jumping, falling, turning the camera round, zooming (another
    /// pitch), a camera that goes over to an npc far off, a cut scene whose camera flies away and back. At no place on the ground
    /// does the shadow change by more than a ninth in a frame, and the square is where it should be a second after.
    /// </summary>
    [Test]
    public void At_low_no_shadow_pops([Range(0, 3)] int sun, [Values(1000f / 60, 1000f / 240)] float frame)
    {
        var (x, y) = Across(Suns[sun]);
        var ground = new SeenGround();
        ground.Add(new(-9000, -200, -9000), new(9000, 0, 9000));
        ground.Add(new(1000, 0, 500), new(1600, 1200, 900));
        var q = new SunSquare();
        float limit = 1.05f * 1.5f * SunShadowBox.NearSpeed * (MathF.Ceiling(1000f / 60) / 1000f) / SunShadowBox.LongFade;   // the ramp's steepest place
        Assert.That(limit, Is.LessThan(1 / 8.5f));
        double clock = 1;
        Vector3 target = new(0, 0, 0);
        float yaw = 30, pitch = -40, worst = 0;
        bool started = false;
        Vector3? eyeWas = null; Vector3 forwardWas = default;
        void Look(string what, Vector3 eye, Vector3 forward, Vector2 wanted)
        {
            var was = (q.Center, q.Border);
            q.CoverNear(wanted, q.Center, eyeWas is { } e && SunShadowBox.Cut(e, forwardWas, eye, forward), (ulong)clock, Low);
            clock += frame;
            (eyeWas, forwardWas) = (eye, forward);
            if (started && was != (q.Center, q.Border))
                for (float px = -6000; px <= 6000; px += 150)
                    for (float pz = -6000; pz <= 6000; pz += 150)
                    {
                        var p = new Vector2(px * x.X + pz * x.Z, px * y.X + pz * y.Z);
                        float by = MathF.Abs(Strength(p, q.Center, q.Border) - Strength(p, was.Center, was.Border));
                        worst = MathF.Max(worst, by);
                        if (!(by < limit)) Assert.Fail($"{what}, at {px} {pz}: {by} in a frame");      // no Assert.That for each of the 6,561 places
                    }
            started = true;
        }
        void Follow(string what, float seconds, Vector3 speed, float turn = 0, float tilt = 0, Func<float, float> height = null)
        {
            for (float t = 0; t < seconds; t += frame / 1000f)
            {
                target += speed * (frame / 1000f); yaw += turn * (frame / 1000f); pitch += tilt * (frame / 1000f);
                var at = target + new Vector3(0, height?.Invoke(t) ?? 0, 0);
                Look(what, at - Forward(yaw, pitch) * 900, Forward(yaw, pitch), Wanted(at, Forward(yaw, pitch), x, y));
            }
        }
        void There(string what, Vector2 wanted) => Assert.That((Vector2.Distance(q.Center, wanted) < 6, q.Waiting), Is.EqualTo((true, false)), what);

        Follow("stands", 0.1f, default);
        Follow("walks", 0.4f, new(300, 0, 100));
        Follow("rides", 0.4f, new(-1200, 0, 500));
        Follow("jumps", 0.5f, new(300, 0, 0), height: t => 600 * t - 1200 * t * t);
        Follow("falls", 0.3f, new(0, -1500, 0));
        target.Y = 0;
        Follow("turns the camera", 0.5f, default, turn: 360);
        Follow("zooms", 0.3f, default, tilt: 100);
        Follow("stands again", 1, default);
        There("after it", Wanted(target, Forward(yaw, pitch), x, y));

        // the camera looks from the player to an npc 2500 units off within a second, its target is the npc from the first frame
        Vector3 npc = target + new Vector3(2000, 0, 1500), from = target - Forward(yaw, pitch) * 900, to = npc - Forward(yaw, pitch) * 900;
        for (float t = 0; t <= 2; t += frame / 1000f)
            Look("goes to an npc", Vector3.Lerp(from, to, MathF.Min(t, 1)), Forward(yaw, pitch), Wanted(npc, Forward(yaw, pitch), x, y));
        There("at the npc", Wanted(npc, Forward(yaw, pitch), x, y));

        // a cut scene's camera has no target: it flies up from there, over the wall, and the follow camera takes over again
        var eye = to;
        for (float t = 0; t <= 2; t += frame / 1000f)
        {
            eye += new Vector3(-400, 300, -300) * (frame / 1000f);
            var f = Forward(yaw + 40 * t, pitch);
            var p = ground.LookedAt(eye, f, 4000, LowHalf);
            Look("flies", eye, f, new(Vector3.Dot(p, x), Vector3.Dot(p, y)));
        }
        yaw += 80;
        target = eye + Forward(yaw, pitch) * 900;
        Follow("comes back", 1.5f, default);
        There("at the end", Wanted(target, Forward(yaw, pitch), x, y));
        TestContext.Out.WriteLine($"most change of a shadow in a frame: {worst:P1}");
    }

    /// <summary>A cut to another place has its shadows at once.</summary>
    [Test]
    public void At_low_a_square_at_rest_or_after_a_slow_frame_does_not_start_with_a_leap([Values(17, 100, 5000)] int rest)
    {
        var q = new SunSquare();
        q.CoverNear(new(0, 0), new(0, 0), false, 1000, Low);
        var last = q.Center;
        ulong now = 1000;
        // the field does not ask while nothing changes: the first of these is not a frame
        foreach (var (frame, counted) in new[] { (rest, 17), (17, 17), (17, 17), (400, 50), (17, 17) })
        {
            now += (ulong)frame;
            q.CoverNear(new(1500, 0), q.Center, false, now, Low);
            Assert.That(q.Center.X - last.X, Is.GreaterThan(20f).And.LessThanOrEqualTo(SunShadowBox.NearSpeed * counted / 1000f), $"{now - 1000} ms");
            last = q.Center;
        }
    }

    [Test]
    public void Low_is_there_at_once_after_a_cut()
    {
        var q = new SunSquare();
        Assert.That((q.CoverNear(new(100, 50), new(-9, -9), false, 1, Low), q.Center, q.Size), Is.EqualTo((true, new Vector2(100, 50), Low.Square)));
        Assert.That((q.CoverNear(new(5000, 0), q.Center, false, 17, Low), q.Waiting), Is.EqualTo((true, true)));
        Assert.That(q.Center.X, Is.InRange(130, 150));
        Assert.That((q.CoverNear(new(5000, 0), q.Center, true, 33, Low), q.Center, q.Waiting), Is.EqualTo((true, new Vector2(5000, 0), false)));
        Assert.That(SunShadowBox.Cut(default, Vector3.UnitZ, new(30, 10, 0), Forward(10, 0)), Is.False);
        Assert.That(SunShadowBox.Cut(default, Vector3.UnitZ, new(700, 0, 0), Vector3.UnitZ), Is.True);
        Assert.That(SunShadowBox.Cut(default, Vector3.UnitZ, default, Forward(90, 0)), Is.True);
        q.Leave();
        Assert.That((q.CoverNear(new(-5000, 0), q.Center, false, 50, Low), q.Center.X), Is.EqualTo((true, -5000f)), "after another quality");
    }

    [Test]
    public void The_low_square_takes_no_memory_and_rests_with_the_view()
    {
        var q = new SunSquare();
        var ground = new SeenGround();
        ground.Add(new(-3000, -200, -3000), new(3000, 0, 3000));
        ground.LookedAt(default, Vector3.UnitZ, 100, 1);
        ulong now = 1;
        Assert.That(Alloc.Least(() =>
        {
            for (int i = 0; i < 500; i++)
            {
                var p = ground.LookedAt(new(i, 800, 0), Forward(i, -40), 4000, 1500);
                q.CoverNear(new(p.X, p.Z), q.Center, false, now += 8, Low);
            }
        }), Is.Zero);
        q.CoverNear(new(10, 10), q.Center, true, now += 8, Low);
        for (int i = 0; i < 20; i++) Assert.That((q.CoverNear(new(11, 12), q.Center, false, now += 8, Low), q.Waiting), Is.EqualTo((false, false)));
    }
}
