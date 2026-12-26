using System;
using Godot;

namespace Ms2Godot.Movement;

/// <summary>
/// The exact cast of a capsule against triangles, boxes and capsules, for an engine without MS2CapsuleSweep: the same steps as
/// our engine patch's ms2_capsule_cast.h, which says how it works, so both give the same answers (the check scene
/// capsule_sweep holds them side by side). Everything is relative to the capsule's centre at the start, in doubles.
/// </summary>
static class CapsuleCast
{
    internal readonly struct V(double x, double y, double z)
    {
        public readonly double X = x, Y = y, Z = z;
        public static implicit operator V(Vector3 v) => new(v.X, v.Y, v.Z);
        public static explicit operator Vector3(in V v) => new((float)v.X, (float)v.Y, (float)v.Z);
        public static V operator +(in V a, in V b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static V operator -(in V a, in V b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static V operator *(in V a, double s) => new(a.X * s, a.Y * s, a.Z * s);
        public static V operator -(in V a) => new(-a.X, -a.Y, -a.Z);
        public double Dot(in V o) => X * o.X + Y * o.Y + Z * o.Z;
        public V Cross(in V o) => new(Y * o.Z - Z * o.Y, Z * o.X - X * o.Z, X * o.Y - Y * o.X);
        public double Len2 => Dot(this);
        public V Normalized() => Len2 is > 0 and var l ? this * (1 / Math.Sqrt(l)) : default;
    }

    /// <summary>The moving capsule: its segment runs from -Half to +Half round the origin; Dir has length 1.</summary>
    internal struct Cast
    {
        public V Half, Dir;
        public double Radius, Length;
        /// <summary>A touch at the very end of the way is none: the original leaves a body whose fall ends exactly a skin over the
        /// floor in the air for one more frame.</summary>
        public readonly double End => Length - AtEnd;
    }

    /// <summary>The rounding of the world's floats at the end of a way.</summary>
    const double AtEnd = 1e-4;

    /// <summary>The nearest touch so far; the normal points from the shape to the capsule.</summary>
    internal struct Touch { public double T; public V Normal; public bool Hit; }

    /// <summary>A round piece passed at less than this (dir . normal) is grazed, not met.</summary>
    const double Graze = 1e-3;
    /// <summary>A cast that starts no deeper than this in a shape is taken as touching it.</summary>
    const double Shallow = 0.01;

    static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

    /// <summary>The pieces of a shape grown by the capsule, each against the ray of the capsule's centre.</summary>
    ref struct Caster(in Cast c, double grow, ref Touch best)
    {
        readonly ref readonly Cast c = ref c;
        readonly double r = c.Radius + grow;
        readonly ref Touch best = ref best;

        void Take(double t, in V normal)
        {
            if (!(t >= 0 && t <= c.End && (!best.Hit || t < best.T))) return;
            best.T = t;
            best.Normal = normal;
            best.Hit = true;
        }

        // a flat piece a + u*s + v*t with the unit normal n, which opposes the way; true on a touch
        public bool Face(in V a, in V u, in V v, in V n, bool triangle)
        {
            double rate = c.Dir.Dot(n);
            if (rate > -1e-12) return false;
            double uu = u.Len2, uv = u.Dot(v), vv = v.Len2, det = uu * vv - uv * uv;
            if (det <= 0) return false;
            double hn = c.Half.Dot(n);
            bool along = Math.Abs(hn) < 1e-9;
            for (int i = 0; i < (along ? 2 : 1); i++)
            {
                V e = (along ? i == 0 : hn > 0) ? -c.Half : c.Half;
                double t = (r - n.Dot(e - a)) / rate;
                if (t < 0 || t > c.End) continue;
                V q = e + c.Dir * t - n * r - a;
                double qu = q.Dot(u), qv = q.Dot(v), s = (qu * vv - qv * uv) / det, w = (qv * uu - qu * uv) / det;
                if (s >= 0 && w >= 0 && (triangle ? s + w <= 1 : s <= 1 && w <= 1)) { Take(t, n); return true; }
            }
            return false;
        }

        // the edge a .. a + u against the capsule's side and the balls at its ends
        public void Edge(in V a, in V u)
        {
            V m = u.Cross(c.Half);
            double uu = u.Len2, hh = c.Half.Len2, m2 = m.Len2;
            if (m2 > 1e-18 * uu * hh)
            {
                m *= 1 / Math.Sqrt(m2);
                double rate = c.Dir.Dot(m);
                if (rate > 0) { m = -m; rate = -rate; }
                if (rate < -1e-12)
                {
                    double t = (r + m.Dot(a)) / rate;
                    if (t >= 0 && t <= c.End && !(best.Hit && t >= best.T))
                    {
                        // dir * t + half * k - m * r = a + u * s
                        V q = c.Dir * t - m * r - a;
                        double uh = u.Dot(c.Half), qu = q.Dot(u), qh = q.Dot(c.Half), det = uu * hh - uh * uh;
                        double s = (qu * hh - qh * uh) / det, k = (qu * uh - qh * uu) / det;
                        if (s >= 0 && s <= 1 && k >= -1 && k <= 1) Take(t, m);
                    }
                }
            }
            Tube(-c.Half - a, u, 0, 1);
            Tube(c.Half - a, u, 0, 1);
        }

        public void Corner(in V v)
        {
            Tube(-v, c.Half, -1, 1);
            Ball(-c.Half - v);
            Ball(c.Half - v);
        }

        // the ray o + dir * t against the round wall about the axis u through the origin, between lo and hi of it
        void Tube(in V o0, in V u, double lo, double hi)
        {
            double uu = u.Len2;
            if (uu <= 0) return;
            double du = c.Dir.Dot(u) / uu, ou = o0.Dot(u) / uu;
            V d = c.Dir - u * du, o = o0 - u * ou;
            double a = d.Len2, b = o.Dot(d);
            if (a < 1e-18 || b >= 0) return;
            double disc = b * b - a * (o.Len2 - r * r);
            if (disc < 0) return;
            double t = (-b - Math.Sqrt(disc)) / a;
            if (t < 0 || t > c.End || (best.Hit && t >= best.T)) return;
            double k = ou + du * t;
            V n = (o + d * t) * (1 / r);
            if (n.Dot(c.Dir) <= -Graze && k >= lo && k <= hi) Take(t, n);
        }

        void Ball(in V o)
        {
            double b = o.Dot(c.Dir);
            if (b >= 0) return;
            double disc = r * r - (o - c.Dir * b).Len2;
            if (disc < 0) return;
            double t = -b - Math.Sqrt(disc);
            V n = (o + c.Dir * t) * (1 / r);
            if (n.Dot(c.Dir) <= -Graze) Take(t, n);
        }
    }

    /// <summary>The way from a shape to the capsule's segment at the start of the cast, the shortest found so far.</summary>
    struct Near()
    {
        public V Way;
        public double D2 = double.PositiveInfinity;

        void Take(in V way)
        {
            double l = way.Len2;
            if (l < D2) { D2 = l; Way = way; }
        }

        // between the segments q + e*t (the shape's) and p + d*s (the capsule's)
        public void Segments(in V p, in V d, in V q, in V e)
        {
            V w = p - q;
            double a = d.Len2, b = d.Dot(e), c = e.Len2, dw = d.Dot(w), ew = e.Dot(w), det = a * c - b * b;
            double s = det > 1e-14 * a * c ? Clamp01((b * ew - c * dw) / det) : 0;
            double t = c > 0 ? Clamp01((b * s + ew) / c) : 0;
            s = a > 0 ? Clamp01((b * t - dw) / a) : 0;
            t = c > 0 ? Clamp01((b * s + ew) / c) : 0;
            Take(w + d * s - e * t);
        }

        // from a flat piece to the point p, where the point's foot lies on the piece; true then
        public bool Face(in V p, in V a, in V u, in V v, bool triangle)
        {
            V n = u.Cross(v), q = p - a;
            double n2 = n.Len2;
            if (n2 <= 0) return false;
            double s = q.Cross(v).Dot(n) / n2, t = u.Cross(q).Dot(n) / n2;
            if (s < 0 || t < 0 || (triangle ? s + t > 1 : s > 1 || t > 1)) return false;
            Take(n * (q.Dot(n) / n2));
            return true;
        }
    }

    enum Start { Free, Pressed, Inside }

    static Start StartOf(in Cast c, double r, in Near near, ref Touch best)
    {
        if (near.D2 >= r * r) return Start.Free;
        double d = Math.Sqrt(near.D2), depth = r - d;
        if (depth > Shallow || d <= 0) return Start.Inside;
        V n = near.Way * (1 / d);
        // along the surface is free, unless that has led half way through the allowance already
        if (n.Dot(c.Dir) >= (depth > Shallow / 2 ? 0 : -1e-6)) return Start.Inside;
        if (best.Hit && best.T <= 0) return Start.Inside;
        best.T = 0;
        best.Normal = n;
        best.Hit = true;
        return Start.Pressed;
    }

    static Start StartAtTriangle(in Cast c, in V a, in V b, in V d, ref Touch best)
    {
        V s0 = -c.Half, sd = c.Half * 2, u = b - a, v = d - a, n = u.Cross(v);
        double h0 = (s0 - a).Dot(n), h1 = (c.Half - a).Dot(n);
        var near = new Near();
        if ((h0 < 0) != (h1 < 0) && near.Face(s0 + sd * (h0 / (h0 - h1)), a, u, v, true)) return Start.Inside;
        near.Face(s0, a, u, v, true);
        near.Face(c.Half, a, u, v, true);
        near.Segments(s0, sd, a, u);
        near.Segments(s0, sd, b, d - b);
        near.Segments(s0, sd, d, a - d);
        return StartOf(c, c.Radius, near, ref best);
    }

    static bool Nearer(in Touch t, ref Touch best)
    {
        if (!t.Hit || (best.Hit && t.T >= best.T)) return false;
        best = t;
        return true;
    }

    /// <summary>One triangle, <paramref name="front"/> its front's unit normal; a one-sided one is passed from behind.</summary>
    internal static bool Triangle(in Cast c, in V a, in V b, in V d, in V front, bool twoSided, ref Touch best)
    {
        double rate = c.Dir.Dot(front);
        if (!twoSided && rate >= 0) return false;
        V n = rate > 0 ? -front : front;
        // off the plane by more than the capsule reaches in this cast, on either side: no touch
        double at = -a.Dot(n), reach = Math.Abs(c.Half.Dot(n)) + c.Radius;
        double end = at + c.Dir.Dot(n) * (best.Hit ? best.T : c.Length);
        if (end > reach || at < -reach) return false;
        if (at < reach && StartAtTriangle(c, a, b, d, ref best) is var start and not Start.Free) return start == Start.Pressed;
        var t = best;
        var k = new Caster(c, 0, ref t);
        if (!k.Face(a, b - a, d - a, n, true))
        {
            k.Edge(a, b - a);
            k.Edge(b, d - b);
            k.Edge(d, a - d);
            k.Corner(a);
            k.Corner(b);
            k.Corner(d);
        }
        return Nearer(t, ref best);
    }

    static Start StartAtBox(in Cast c, in V m, ReadOnlySpan<V> ax, ReadOnlySpan<V> n, ref Touch best)
    {
        V s0 = -c.Half, sd = c.Half * 2;
        double lo = 0, hi = 1;
        for (int i = 0; i < 3 && lo <= hi; i++)
        {
            double e = Math.Abs(ax[i].Dot(n[i])), o = (s0 - m).Dot(n[i]), d = sd.Dot(n[i]);
            if (Math.Abs(d) < 1e-12)
            {
                if (Math.Abs(o) > e) hi = -1;
                continue;
            }
            double a = (-e - o) / d, b = (e - o) / d;
            lo = Math.Max(lo, Math.Min(a, b));
            hi = Math.Min(hi, Math.Max(a, b));
        }
        if (lo <= hi) return Start.Inside;                                      // the segment runs through the box
        var near = new Near();
        for (int i = 0; i < 3; i++)
        {
            int j = (i + 1) % 3, l = (i + 2) % 3;
            for (int s = -1; s <= 1; s += 2)
            {
                V o = m + ax[i] * s - ax[j] - ax[l];
                near.Face(s0, o, ax[j] * 2, ax[l] * 2, false);
                near.Face(c.Half, o, ax[j] * 2, ax[l] * 2, false);
            }
            for (int q = 0; q < 4; q++)
                near.Segments(s0, sd, m + ax[j] * ((q & 1) != 0 ? 1 : -1) + ax[l] * ((q & 2) != 0 ? 1 : -1) - ax[i], ax[i] * 2);
        }
        return StartOf(c, c.Radius, near, ref best);
    }

    /// <summary>A box: <paramref name="m"/> its middle, <paramref name="ax"/> its three half axes.</summary>
    internal static bool Box(in Cast c, in V m, ReadOnlySpan<V> ax, ref Touch best)
    {
        Span<V> n = stackalloc V[3];
        Span<double> rate = stackalloc double[3], sign = stackalloc double[3];
        double far = best.Hit ? best.T : c.Length;
        bool close = true;                                                      // may touch the box at the start
        for (int i = 0; i < 3; i++)
        {
            V w = ax[(i + 1) % 3].Cross(ax[(i + 2) % 3]);
            double l2 = w.Len2;
            if (l2 <= 0) return false;
            n[i] = w * (1 / Math.Sqrt(l2));
            rate[i] = c.Dir.Dot(n[i]);
            // the middle's way along this axis against the grown box: no overlap in the whole cast, no touch
            double reach = Math.Abs(ax[i].Dot(n[i])) + Math.Abs(c.Half.Dot(n[i])) + c.Radius;
            double s = -m.Dot(n[i]), e = s + rate[i] * far;
            close = close && Math.Abs(s) < reach;
            if ((s > reach && e > reach) || (s < -reach && e < -reach)) return false;
        }
        if (close && StartAtBox(c, m, ax, n, ref best) is var start and not Start.Free) return start == Start.Pressed;
        var t = best;
        var k = new Caster(c, 0, ref t);
        bool flat = false;
        for (int i = 0; i < 3 && !flat; i++)
        {
            double outward = ax[i].Dot(n[i]) < 0 ? -1 : 1;
            sign[i] = rate[i] * outward > 0 ? -1 : 1;                           // the side of axis i that opposes the way
            if (rate[i] == 0) continue;
            V u = ax[(i + 1) % 3], v = ax[(i + 2) % 3];
            flat = k.Face(m + ax[i] * sign[i] - u - v, u * 2, v * 2, n[i] * (sign[i] * outward), false);
        }
        // an edge or corner can only be met first where one of its sides faces the cast
        for (int i = 0; i < 3 && !flat; i++)
        {
            int j = (i + 1) % 3, l = (i + 2) % 3;
            for (int q = 0; q < 4; q++)
            {
                double sj = (q & 1) != 0 ? 1 : -1, sl = (q & 2) != 0 ? 1 : -1;
                if ((sj == sign[j] && rate[j] != 0) || (sl == sign[l] && rate[l] != 0))
                    k.Edge(m + ax[j] * sj + ax[l] * sl - ax[i], ax[i] * 2);
            }
        }
        for (int q = 0; q < 8 && !flat; q++)
        {
            double s0 = (q & 1) != 0 ? 1 : -1, s1 = (q & 2) != 0 ? 1 : -1, s2 = (q & 4) != 0 ? 1 : -1;
            if ((s0 == sign[0] && rate[0] != 0) || (s1 == sign[1] && rate[1] != 0) || (s2 == sign[2] && rate[2] != 0))
                k.Corner(m + ax[0] * s0 + ax[1] * s1 + ax[2] * s2);
        }
        return Nearer(t, ref best);
    }

    /// <summary>Another capsule: its middle, its half segment, its radius.</summary>
    internal static bool Capsule(in Cast c, in V m, in V half, double radius, ref Touch best)
    {
        var near = new Near();
        near.Segments(-c.Half, c.Half * 2, m - half, half * 2);
        if (StartOf(c, c.Radius + radius, near, ref best) is var start and not Start.Free) return start == Start.Pressed;
        var t = best;
        var k = new Caster(c, radius, ref t);
        k.Edge(m - half, half * 2);
        k.Corner(m - half);
        k.Corner(m + half);
        return Nearer(t, ref best);
    }
}
