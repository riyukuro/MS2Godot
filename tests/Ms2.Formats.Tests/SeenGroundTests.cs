using System;
using System.Collections.Generic;
using System.Numerics;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

public sealed class SeenGroundTests
{
    static readonly Vector3 LightX = Vector3.Normalize(new(1, 0.4f, -1)), LightY = Vector3.Normalize(Vector3.Cross(Vector3.Normalize(new(-0.4f, 1, 0.3f)), LightX));

    static float Next(Random r, float a, float b) => a + (b - a) * r.NextSingle();

    [Test]
    public void No_seen_point_of_a_box_lies_outside_of_the_area()
    {
        var r = new Random(3);
        int points = 0;
        for (int round = 0; round < 60; round++)
        {
            var ground = new SeenGround();
            var boxes = new List<(Vector3 Min, Vector3 Max)>();
            for (int i = 0; i < 60; i++)
            {
                var at = new Vector3(Next(r, -4000, 4000), Next(r, -2500, 500), Next(r, -4000, 4000));
                var size = new Vector3(Next(r, 10, 900), Next(r, 10, 600), Next(r, 10, 900));
                boxes.Add((at, at + size));
                ground.Add(at, at + size);
            }
            var eye = new Vector3(Next(r, -500, 500), Next(r, 0, 2500), Next(r, -500, 500));
            var view = ViewPyramid.LookAt(eye, eye + new Vector3(Next(r, -1, 1), Next(r, -1.5f, 0), Next(r, -1, 1)), 40, round % 2 == 0 ? 16f / 9 : 21f / 9, 4000);
            var area = ground.See(view, LightX, LightY);
            float far = 0;
            for (int i = 0; i < 20000; i++)
            {
                var (min, max) = boxes[r.Next(boxes.Count)];
                var p = new Vector3(Next(r, min.X, max.X), Next(r, min.Y, max.Y), Next(r, min.Z, max.Z));
                int face = r.Next(6);
                p[face >> 1] = (face & 1) == 0 ? min[face >> 1] : max[face >> 1];
                var d = p - view.Eye;
                float depth = Vector3.Dot(d, view.Forward);
                if (depth > view.Far || MathF.Abs(Vector3.Dot(d, view.Right)) > depth * view.TanX || MathF.Abs(Vector3.Dot(d, view.Up)) > depth * view.TanY) continue;
                points++;
                far = MathF.Max(far, depth);
                var q = new Vector2(Vector3.Dot(p, LightX), Vector3.Dot(p, LightY));
                Assert.That(q.X >= area.Min.X - 0.1f && q.Y >= area.Min.Y - 0.1f && q.X <= area.Max.X + 0.1f && q.Y <= area.Max.Y + 0.1f, Is.True, $"{q} {area}");
            }
            Assert.That(area.Farthest, Is.GreaterThanOrEqualTo(far - 0.1f));
        }
        Assert.That(points, Is.GreaterThan(50000));
    }

    [Test]
    public void Only_the_part_of_a_wide_floor_in_the_picture_counts()
    {
        var ground = new SeenGround();
        ground.Add(new(-9000, -10, -9000), new(9000, 0, 9000));
        // straight down from 1000 above, the underside 10 lower: 2 x 1010 x tan(20) high, wider by the picture's shape
        var view = new ViewPyramid(new(0, 1000, 0), Vector3.UnitX, -Vector3.UnitZ, -Vector3.UnitY, MathF.Tan(MathF.PI / 9) * 2, MathF.Tan(MathF.PI / 9), 4000);
        var area = ground.See(view, Vector3.UnitX, Vector3.UnitZ);
        Assert.That(area.Size.Y, Is.EqualTo(2 * 1010 * MathF.Tan(MathF.PI / 9)).Within(1f));
        Assert.That(area.Size.X, Is.EqualTo(2 * area.Size.Y).Within(1f));
        Assert.That(area.Farthest, Is.EqualTo(1010).Within(0.1f));
    }

    [Test]
    public void What_a_cell_holds_right_before_the_eye_counts()
    {
        var ground = new SeenGround();
        ground.Add(new(0, 0, 0), new(290, 290, 290));
        var view = ViewPyramid.LookAt(new(280, 145, 145), new(0, 145, 145), 40, 1f, 4000);
        var area = ground.See(view, Vector3.UnitX, Vector3.UnitZ);
        Assert.That(area.Min.X, Is.EqualTo(0).Within(0.1f));
        Assert.That(area.Max.X, Is.EqualTo(280).Within(0.1f));
    }

    [Test]
    public void No_seen_block_of_a_hilly_field_lies_outside_of_the_area()
    {
        var r = new Random(5);
        var ground = new SeenGround();
        var tops = new List<Vector3>();
        for (int x = -40; x < 40; x++)
            for (int z = -40; z < 40; z++)
            {
                if (r.Next(4) == 0) continue;
                float top = 150 * (int)(8 + 7 * MathF.Sin(x * 0.17f) * MathF.Cos(z * 0.13f) + r.Next(2));
                for (int k = 0; k < 3; k++) ground.Add(new(x * 150 - 75, top - 150 * (k + 1), z * 150 - 75), new(x * 150 + 75, top - 150 * k, z * 150 + 75));
                tops.Add(new(x * 150, top, z * 150));
            }
        int points = 0;
        for (int round = 0; round < 400; round++)
        {
            var target = tops[r.Next(tops.Count)] + new Vector3(0, Next(r, 0, 3000), 0);
            float yaw = Next(r, 0, 6.28f), d = Next(r, 400, 2500), pitch = Next(r, 0.5f, 1.57f);
            var eye = target + new Vector3(d * MathF.Sin(yaw), d * MathF.Cos(pitch) + 70, -d * MathF.Cos(yaw));
            var view = ViewPyramid.LookAt(eye, target + new Vector3(0, 70, 0), 40, 16f / 9, MathF.Max(4000, Vector3.Distance(eye, target) + 3000));
            var area = ground.See(view, LightX, LightY);
            foreach (var t in tops)
                for (int i = 0; i < 4; i++)
                {
                    var p = t + new Vector3(Next(r, -75, 75), 0, Next(r, -75, 75));
                    var v = p - view.Eye;
                    float depth = Vector3.Dot(v, view.Forward);
                    if (depth > view.Far || MathF.Abs(Vector3.Dot(v, view.Right)) > depth * view.TanX || MathF.Abs(Vector3.Dot(v, view.Up)) > depth * view.TanY) continue;
                    points++;
                    var q = new Vector2(Vector3.Dot(p, LightX), Vector3.Dot(p, LightY));
                    if (q.X < area.Min.X - 0.2f || q.Y < area.Min.Y - 0.2f || q.X > area.Max.X + 0.2f || q.Y > area.Max.Y + 0.2f)
                        Assert.Fail($"round {round}: {p} at {q}, depth {depth} of {view.Far}, side {Vector3.Dot(v, view.Right) / depth / view.TanX} {Vector3.Dot(v, view.Up) / depth / view.TanY}, {area}");
                }
        }
        Assert.That(points, Is.GreaterThan(100000));
    }

    [Test]
    public void A_corner_of_the_far_end_inside_a_block_counts()
    {
        var view = ViewPyramid.LookAt(new(0, 1500, 0), new(300, 700, -900), 40, 16f / 9, 4000);
        for (int i = 0; i < 4; i++)
        {
            var corner = view.Eye + (view.Forward + view.Right * (i < 2 ? view.TanX : -view.TanX) + view.Up * (i % 2 == 0 ? view.TanY : -view.TanY)) * view.Far;
            // no face of the block reaches as far into the picture's corner as its inside does; one cell, so that it is not cut
            var cell = new Vector3(MathF.Floor(corner.X / SeenGround.Cell), MathF.Floor(corner.Y / SeenGround.Cell), MathF.Floor(corner.Z / SeenGround.Cell)) * SeenGround.Cell;
            var ground = new SeenGround();
            ground.Add(cell, cell + new Vector3(SeenGround.Cell));
            var area = ground.See(view, LightX, LightY);
            Assert.That(area.Farthest, Is.EqualTo(view.Far));
            var p = new Vector2(Vector3.Dot(corner, LightX), Vector3.Dot(corner, LightY));
            Assert.That(Vector2.Distance(p, Vector2.Clamp(p, area.Min, area.Max)), Is.LessThan(0.01f), $"corner {i}: {p} {area}");
        }
    }

    [Test]
    public void A_view_of_nothing_has_no_area()
    {
        var ground = new SeenGround();
        var view = ViewPyramid.LookAt(new(0, 100, 0), new(0, 100, -100), 40, 16f / 9, 4000);
        Assert.That(ground.See(view, LightX, LightY).Any, Is.False);
        ground.Add(new(-100, 0, 500), new(100, 200, 700));   // behind the eye
        Assert.That(ground.See(view, LightX, LightY).Any, Is.False);
    }

    [Test]
    public void A_look_takes_no_memory()
    {
        var ground = new SeenGround();
        for (int i = 0; i < 500; i++) ground.Add(new(i * 20 - 5000, -150, i % 40 * 100 - 2000), new(i * 20 - 4850, 0, i % 40 * 100 - 1850));
        var view = ViewPyramid.LookAt(new(0, 1500, 1500), default, 40, 16f / 9, 4000);
        ground.See(view, LightX, LightY);
        Assert.That(Alloc.Least(() => { for (int i = 0; i < 100; i++) ground.See(view, LightX, LightY); }), Is.Zero);
    }

    [Test]
    public void What_a_view_looks_at_is_the_first_thing_in_its_middle()
    {
        var g = new SeenGround();
        g.Add(new(-3000, -300, -3000), new(3000, 0, 3000));
        g.Add(new(900, 0, -300), new(1200, 900, 300));
        var down = Vector3.Normalize(new Vector3(0, -1, 1));
        Assert.That(Vector3.Distance(g.LookedAt(new(0, 1000, 0), down, 4000, 1500), new(0, 0, 1000)), Is.LessThan(150));
        Assert.That(g.LookedAt(new(0, 500, 0), Vector3.UnitX, 4000, 1500).X, Is.InRange(800, 1000), "the wall in front of it");
        Assert.That(g.LookedAt(new(0, 500, 0), Vector3.UnitY, 4000, 1500), Is.EqualTo(new Vector3(0, 2000, 0)), "the sky");
        Assert.That(g.LookedAt(new(0, 1000, 0), down, 300, 1500), Is.EqualTo(new Vector3(0, 1000, 0) + down * 1500), "nothing so near");
    }
}
