using System.IO.Compression;
using System.Text.Json.Nodes;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Swf;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// Every DefineShape of every UI movie: the exported outlines, tested the way the player tests a shape
/// (<c>Player.ShapeDefHit</c>), against the client's own fill test read straight from the tag bytes (Render::HitTestFill
/// @0x1425fd750, sfr_gfx_06e.cpp:49: per layer, the even-odd crossings of the edges that have the empty fill on one side, any
/// fill type, curves kept; a layer whose count is odd is a hit). A 24 x 24 grid inside each shape's bounds; grid points within
/// <see cref="EdgeTie"/> px of an edge are ties of the curve flattening and are not counted.
/// </summary>
public class ShapeFillCensusTests
{
    const int Grid = 24;
    const double EdgeTie = 0.75;

    public static IEnumerable<TestCaseData> DataSets()
    {
        yield return new TestCaseData("MS2_DATA").SetName("EveryShapeHitsWhereTheClientsFillTestHits(restore)");
        yield return new TestCaseData("MS2_GMS2_DATA").SetName("EveryShapeHitsWhereTheClientsFillTestHits(gms2)");
    }

    [TestCaseSource(nameof(DataSets))]
    public void EveryShapeHitsWhereTheClientsFillTestHits(string env)
    {
        var d = Environment.GetEnvironmentVariable(env);
        if (string.IsNullOrEmpty(d) || !Directory.Exists(d)) Assert.Ignore(env + " is not set");
        var packs = new PackSet(d);
        var report = Environment.GetEnvironmentVariable("MS2_SHAPE_CENSUS_OUT");
        using var w = report == null ? null : new StreamWriter(report + "-" + env + ".tsv");
        int movies = 0, shapes = 0, points = 0, refHits = 0, bitmapShapes = 0;
        int missed = 0, extra = 0, badShapes = 0, maskShapes = 0, badMasks = 0;
        var bad = new List<string>();
        foreach (var e in packs.List("Resource/Gfx").Where(e => e.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e, StringComparer.Ordinal))
        {
            byte[] file;
            SwfMovie m;
            try { file = packs.Read("Resource/Gfx", e); m = SwfMovie.Parse(file); }
            catch (FormatException) { continue; }   // a pack-reader limitation (fonts_kr.gfx)
            movies++;
            var name = Path.GetFileNameWithoutExtension(e);
            var syms = (JsonObject)LayoutJson.Build(m, name)["symbols"];
            var masks = MaskIds(m);
            foreach (var raw in RawShape.All(file))
            {
                if (syms[raw.Id.ToString()] is not JsonObject sym) continue;
                shapes++;
                bool mask = masks.Contains(raw.Id);
                if (mask) maskShapes++;
                // a bitmap-filled shape is tested by its bounds (lenient, the stored bitmap fill area); not compared
                if (sym["bitmaps"] != null) { bitmapShapes++; continue; }
                var b = m.Characters[raw.Id].Bounds;
                int miss = 0, ext = 0, hits = 0;
                for (int j = 0; j < Grid; j++)
                    for (int i = 0; i < Grid; i++)
                    {
                        double x = b.X + (i + 0.5) * b.W / Grid, y = b.Y + (j + 0.5) * b.H / Grid;
                        points++;
                        bool want = raw.Hit((float)(x * 20), (float)(y * 20));
                        if (want) hits++;
                        bool got = Player.ShapeDefHit(sym, x, y, true);
                        if (want == got || raw.NearEdge(x * 20, y * 20, EdgeTie * 20)) continue;
                        if (want) miss++; else ext++;
                    }
                refHits += hits;
                if (miss + ext == 0) continue;
                missed += miss; extra += ext; badShapes++;
                if (mask) badMasks++;
                var line = $"{name}\t{raw.Id}\t{(mask ? "mask" : "shape")}\thits {hits}\tmissed {miss}\textra {ext}\tpaths {(sym["paths"] as JsonArray)?.Count ?? 0}\tlayers {raw.Layers}";
                w?.WriteLine(line);
                if (bad.Count < 40) bad.Add(line);
            }
        }
        var sum = $"{env}: {movies} movies, {shapes} shapes ({maskShapes} clip masks, {bitmapShapes} bitmap-filled not compared), {points} grid points, client hits {refHits}; "
            + $"differ: {badShapes} shapes ({badMasks} masks), missed {missed}, extra {extra}";
        w?.WriteLine(sum);
        TestContext.Out.WriteLine(sum);
        Assert.That(movies, Is.GreaterThan(400));
        Assert.That(bad, Is.Empty, sum);
    }

    /// <summary>The ids of shapes placed with a clip depth in any timeline.</summary>
    internal static HashSet<int> MaskIds(SwfMovie m)
    {
        var ids = new HashSet<int>();
        void Walk(Ms2.Swf.Timeline t)
        {
            if (t == null) return;
            foreach (var f in t.Frames)
                foreach (var op in f)
                    if (op.Place is { ClipDepth: not null, CharacterId: int id }) ids.Add(id);
        }
        Walk(m.Root);
        foreach (var c in m.Characters.Values) Walk(c.Timeline);
        return ids;
    }

    /// <summary>A DefineShape's paths as the client's shape reader gives them (SwfShapeDecoder, sfr_gfx_08s2.cpp:221-330):
    /// a path is the edges after a run of style change records, with the fills current at that point; new styles start a
    /// layer. Coordinates in twips.</summary>
    sealed class RawShape
    {
        public int Id;
        public int Layers = 1;
        readonly List<(int Layer, int F0, int F1, float X, float Y, List<(bool Curve, float Cx, float Cy, float Ax, float Ay)> Edges)> paths = new();

        public static IEnumerable<RawShape> All(byte[] file)
        {
            byte[] body = file;
            if (file[0] is (byte)'C')
            {
                using var z = new ZLibStream(new MemoryStream(file, 8, file.Length - 8), CompressionMode.Decompress);
                var ms = new MemoryStream();
                ms.Write(file, 0, 8);
                z.CopyTo(ms);
                body = ms.ToArray();
            }
            int declared = (int)BitConverter.ToUInt32(file, 4);
            int end = declared > 8 && declared <= body.Length ? declared : body.Length;
            var r = new SwfReader(body, 8, end);
            int nb = (int)r.UB(5); r.UB(4 * nb); r.Align();
            r.U16(); r.U16();
            while (r.Remaining >= 2)
            {
                int h = r.U16(), code = h >> 6, len = h & 63;
                if (len == 63) len = (int)r.U32();
                int start = r.Position;
                if (code == 0) break;
                if (code is 2 or 22 or 32 or 83) yield return Read(new SwfReader(body, start, start + len), code);
                r.Seek(start + len);
            }
        }

        static RawShape Read(SwfReader r, int code)
        {
            int ver = code switch { 2 => 1, 22 => 2, 32 => 3, _ => 4 };
            var s = new RawShape { Id = r.U16() };
            SkipRect(r);
            if (ver == 4) { SkipRect(r); r.U8(); }
            int fillBase = 0, nFills = Styles(r, ver);
            int nf = (int)r.UB(4), nl = (int)r.UB(4);
            int x = 0, y = 0, f0 = 0, f1 = 0, layer = 0;
            List<(bool, float, float, float, float)> cur = null;
            while (true)
            {
                if (r.Bit())
                {
                    if (cur == null) { cur = new(); s.paths.Add((layer, f0, f1, x, y, cur)); }
                    if (r.Bit())
                    {
                        int n = (int)r.UB(4) + 2, dx = 0, dy = 0;
                        if (r.Bit()) { dx = r.SB(n); dy = r.SB(n); } else if (r.Bit()) dy = r.SB(n); else dx = r.SB(n);
                        x += dx; y += dy;
                        cur.Add((false, 0, 0, x, y));
                    }
                    else
                    {
                        int n = (int)r.UB(4) + 2;
                        int cx = x + r.SB(n), cy = y + r.SB(n);
                        x = cx + r.SB(n); y = cy + r.SB(n);
                        cur.Add((true, cx, cy, x, y));
                    }
                    continue;
                }
                uint fl = r.UB(5);
                if (fl == 0) break;
                cur = null;
                if ((fl & 1) != 0) { int n = (int)r.UB(5); x = r.SB(n); y = r.SB(n); }
                if ((fl & 2) != 0 && nf > 0) { int v = (int)r.UB(nf); f0 = v > 0 ? v + fillBase : 0; }
                if ((fl & 4) != 0 && nf > 0) { int v = (int)r.UB(nf); f1 = v > 0 ? v + fillBase : 0; }
                if ((fl & 8) != 0 && nl > 0) r.UB(nl);
                if ((fl & 16) != 0)
                {
                    r.Align();
                    fillBase += nFills; f0 = f1 = 0; layer++; s.Layers++;
                    nFills = Styles(r, ver);
                    nf = (int)r.UB(4); nl = (int)r.UB(4);
                }
            }
            return s;
        }

        static void SkipRect(SwfReader r) { int n = (int)r.UB(5); r.UB(n); r.UB(n); r.UB(n); r.UB(n); r.Align(); }

        /// <summary>Reads a fill style and a line style array; returns the fill count.</summary>
        static int Styles(SwfReader r, int ver)
        {
            int n = r.U8();
            if (n == 0xFF && ver >= 2) n = r.U16();
            for (int i = 0; i < n; i++) Fill(r, ver);
            int l = r.U8();
            if (l == 0xFF && ver >= 2) l = r.U16();
            for (int i = 0; i < l; i++)
            {
                r.U16();
                if (ver < 4) { r.Bytes(ver >= 3 ? 4 : 3); continue; }
                int a = r.U8(); r.U8();
                if (((a >> 4) & 3) == 2) r.U16();
                if ((a & 8) != 0) Fill(r, ver); else r.Bytes(4);
            }
            return n;
        }

        static void Fill(SwfReader r, int ver)
        {
            int t = r.U8();
            if (t == 0) { r.Bytes(ver >= 3 ? 4 : 3); return; }
            if (t is 0x10 or 0x12 or 0x13)
            {
                Matrix(r);
                int cnt = r.U8() & 15;
                r.Bytes(cnt * (ver >= 3 ? 5 : 4));
                if (t == 0x13) r.U16();
                return;
            }
            if (t is >= 0x40 and <= 0x43) { r.U16(); Matrix(r); return; }
            throw new InvalidDataException("fill style 0x" + t.ToString("x"));
        }

        static void Matrix(SwfReader r)
        {
            if (r.Bit()) { int n = (int)r.UB(5); r.UB(2 * n); }
            if (r.Bit()) { int n = (int)r.UB(5); r.UB(2 * n); }
            int t = (int)r.UB(5); r.UB(2 * t);
            r.Align();
        }

        /// <summary>Render::HitTestFill (sfr_gfx_06e.cpp:49-122) with the identity transform.</summary>
        public bool Hit(float x, float y)
        {
            int styleCount = 0, layer = 0;
            foreach (var p in paths)
            {
                if (p.Layer != layer) { if (styleCount != 0) return true; layer = p.Layer; }
                if ((p.F0 == 0) == (p.F1 == 0)) continue;
                float lx = p.X, ly = p.Y;
                foreach (var ed in p.Edges)
                {
                    if (!ed.Curve)
                    {
                        float x1 = lx, y1 = ly, x2 = ed.Ax, y2 = ed.Ay;
                        if (y1 > y2) { (x1, x2) = (x2, x1); (y1, y2) = (y2, y1); }
                        if (y >= y1 && y < y2 && Cross(x1, y1, x2, y2, x, y) > 0) styleCount ^= 1;
                    }
                    else styleCount = Quad(styleCount, lx, ly, ed.Cx, ed.Cy, ed.Ax, ed.Ay, x, y);
                    lx = ed.Ax; ly = ed.Ay;
                }
            }
            return styleCount != 0;
        }

        /// <summary>Whether the point is within <paramref name="d"/> twips of any fill edge (a curve by 32 chords).</summary>
        public bool NearEdge(double x, double y, double d)
        {
            foreach (var p in paths)
            {
                if (p.F0 == 0 && p.F1 == 0) continue;
                double lx = p.X, ly = p.Y;
                foreach (var ed in p.Edges)
                {
                    if (!ed.Curve) { if (SegDist(lx, ly, ed.Ax, ed.Ay, x, y) <= d) return true; }
                    else
                    {
                        double px = lx, py = ly;
                        for (int k = 1; k <= 32; k++)
                        {
                            double t = k / 32.0, u = 1 - t;
                            double qx = u * u * lx + 2 * u * t * ed.Cx + t * t * ed.Ax, qy = u * u * ly + 2 * u * t * ed.Cy + t * t * ed.Ay;
                            if (SegDist(px, py, qx, qy, x, y) <= d) return true;
                            px = qx; py = qy;
                        }
                    }
                    lx = ed.Ax; ly = ed.Ay;
                }
            }
            return false;
        }

        static double SegDist(double x1, double y1, double x2, double y2, double x, double y)
        {
            double dx = x2 - x1, dy = y2 - y1, l = dx * dx + dy * dy;
            double t = l == 0 ? 0 : Math.Clamp(((x - x1) * dx + (y - y1) * dy) / l, 0, 1);
            double ex = x1 + t * dx - x, ey = y1 + t * dy - y;
            return Math.Sqrt(ex * ex + ey * ey);
        }

        /// <summary>Math2D::CrossProduct (render_math2d.h:77).</summary>
        static float Cross(float x1, float y1, float x2, float y2, float x, float y) => (x - x2) * (y2 - y1) - (y - y2) * (x2 - x1);

        /// <summary>Math2D::CheckQuadraticIntersection @0x14267a680 (sfr_render_05g.cpp:277).</summary>
        static int Quad(int styleCount, float x1, float y1, float x2, float y2, float x3, float y3, float x, float y)
        {
            if (y1 > y3) { (x1, x3) = (x3, x1); (y1, y3) = (y3, y1); }
            return QuadHit(x1, y1, x2, y2, x3, y3, x, y) ? styleCount ^ 1 : styleCount;
        }

        /// <summary>CheckQuadIntersection @0x14267a420: split at the y extremum into two monotonic halves.</summary>
        static bool QuadHit(float x1, float y1, float x2, float y2, float x3, float y3, float x, float y)
        {
            if (y2 >= y1 && y3 >= y2) return MonoQuad(x1, y1, x2, y2, x3, y3, x, y);
            float den = 2 * y2 - y1 - y3;
            float t = den == 0 ? -1f : (y2 - y1) / den;
            float x12 = x1 + t * (x2 - x1), y12 = y1 + t * (y2 - y1), x23 = x2 + t * (x3 - x2), y23 = y2 + t * (y3 - y2);
            float x123 = x12 + t * (x23 - x12), y123 = y12 + t * (y23 - y12);
            float a1 = x1, b1 = y1, a3 = x123, b3 = y123;
            if (b1 > b3) { (a1, a3) = (a3, a1); (b1, b3) = (b3, b1); }
            float c1 = x123, d1 = y123, c3 = x3, d3 = y3;
            if (d1 > d3) { (c1, c3) = (c3, c1); (d1, d3) = (d3, d1); }
            return MonoQuad(a1, b1, x12, y12, a3, b3, x, y) ^ MonoQuad(c1, d1, x23, y23, c3, d3, x, y);
        }

        /// <summary>CheckMonoQuadIntersection @0x14267a1d0 (y1 &lt;= y2 &lt;= y3).</summary>
        static bool MonoQuad(float x1, float y1, float x2, float y2, float x3, float y3, float x, float y)
        {
            if (!(y >= y1 && y < y3)) return false;
            bool r1 = Cross(x1, y1, x2, y2, x, y) > 0, r2 = Cross(x2, y2, x3, y3, x, y) > 0, r3 = Cross(x1, y1, x3, y3, x, y) > 0;
            if (r1 && r2 && r3) return true;
            if (!r1 && !r2 && !r3) return false;
            float den = y1 - 2 * y2 + y3, t = -1;
            if (den == 0) { den = y3 - y1; if (den != 0) t = (y - y1) / den; }
            else
            {
                t = -y1 * (y3 - y) + y2 * y2 - 2 * y * y2 + y * y3;
                t = t > 0 ? MathF.Sqrt(t) : 0;
                t = (t + y1 - y2) / den;
            }
            float a = x1 + t * (x2 - x1), c = x2 + t * (x3 - x2);
            return a + t * (c - a) < x;
        }
    }
}
