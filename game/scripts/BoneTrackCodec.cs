using System;
using System.Buffers;
using System.IO;
using System.IO.Compression;
using Godot;

namespace Ms2Godot;

/// <summary>
/// The on-disk form of a pose bake's frames: each bone's transform in its parent (the shape the clip's keys have) on a grid
/// per bone, coded per (bone, part, clip) as a constant or as the steps from a straight-line guess of the last two frames,
/// then Brotli. The reader composes the bones parent first again (<see cref="Compose"/>), the same arithmetic the writer
/// used, so a bake read back is bit-equal to the one written.
///
/// The grid: a bone's local transform is taken from its parent's transform as read back (not as sampled), so a parent's
/// grid error does not carry into its children; each bone's error is its own grid's only. The steps come from
/// <see cref="Steps"/>: the bone's rotation step from the farthest vertex it moves (its own entries' boxes), its translation
/// and scale steps from the same budget, so no vertex moves more than about <see cref="Budget"/> units from the sampled pose
/// and no bone turns more than <see cref="AngleCap"/> radians.
///
/// Engine-free (a worker thread may run it): Godot's math structs only.
/// </summary>
public static class BoneTrackCodec
{
    /// <summary>How far (units) a vertex may move from the sampled pose by the grid.</summary>
    public static float Budget = 0.05f;
    /// <summary>How far (radians) a bone may turn from the sampled pose by the grid.</summary>
    public static float AngleCap = 0.0015f;
    /// <summary>Encode each bone against its parent as read back (true), or against its parent as sampled (false: the
    /// errors add down the chain; for the size measure).</summary>
    public static bool ClosedLoop = true;

    /// <summary>A bone's parts: rotation xyzw, translation xyz, uniform scale (8 floats per bone per row).</summary>
    public const int Parts = 8;

    /// <summary>Per bone: its grid steps (rotation component, translation, scale) for the budget: <paramref name="reach"/>
    /// is the farthest a vertex on the bone gets from its joint (units, skeleton space), <paramref name="parentScale"/> the
    /// largest uniform scale the bone's parent takes.</summary>
    public static float[] Steps(float[] reach, float[] parentScale, int[] chain)
    {
        int nb = reach.Length;
        var steps = new float[nb * 3];
        for (int b = 0; b < nb; b++)
        {
            float r = Math.Max(reach[b], 1f), ps = Math.Max(parentScale[b], 1e-3f), n = Math.Max(chain[b], 1);
            // a rotation component off by d/2 (each of four) turns the bone by at most 2d radians
            steps[b * 3] = Math.Min(AngleCap * 0.5f, Budget * 0.5f / (2f * r * n));
            // a translation component off by d/2 (each of three, scaled by the parent's scale) moves it by sqrt(3) d/2 ps
            steps[b * 3 + 1] = Budget * 0.35f * 2f / (1.7321f * ps * n);
            // a scale off by d/2 moves the farthest vertex by d/2 r
            steps[b * 3 + 2] = Math.Min(1e-3f, Budget * 0.15f * 2f / (r * n));
        }
        return steps;
    }

    static void Put(float[] a, long i, Quaternion q, Vector3 t, float s)
    {
        a[i] = q.X; a[i + 1] = q.Y; a[i + 2] = q.Z; a[i + 3] = q.W;
        a[i + 4] = t.X; a[i + 5] = t.Y; a[i + 6] = t.Z; a[i + 7] = s;
    }

    /// <summary>Codes <paramref name="locals"/> (rows x bones x <see cref="Parts"/>, the sampled local transforms;
    /// <paramref name="truth"/> their composed skeleton-space transforms) for <paramref name="clips"/> (first row, frames);
    /// <paramref name="read"/> gets the skeleton-space transforms the reader will compose (rows x bones x Parts).</summary>
    public static byte[] Encode(int[] parent, int[] order, float[] locals, float[] truth, (int Row, int Frames)[] clips,
        float[] steps, float[] read)
    {
        int nb = parent.Length;
        var k = new int[locals.Length];
        foreach (var (row0, frames) in clips)
            for (int f = 0; f < frames; f++)
            {
                long at = (row0 + f) * (long)nb * Parts;
                foreach (int b in order)
                {
                    long i = at + (long)b * Parts;
                    var src = new Quaternion(locals[i], locals[i + 1], locals[i + 2], locals[i + 3]);
                    Quaternion q; Vector3 t; float s;
                    int p = parent[b];
                    long j = at + (long)p * Parts;
                    if (ClosedLoop && p >= 0 && Math.Abs(read[j + 7]) > 1e-6f)
                    {
                        // the local transform that puts the bone where it was sampled from its parent as read back
                        var rq = new Quaternion(read[j], read[j + 1], read[j + 2], read[j + 3]);
                        var inv = rq.Inverse();
                        float rs = read[j + 7];
                        var gq = new Quaternion(truth[i], truth[i + 1], truth[i + 2], truth[i + 3]);
                        q = (inv * gq).Normalized();
                        t = inv * (new Vector3(truth[i + 4], truth[i + 5], truth[i + 6]) - new Vector3(read[j + 4], read[j + 5], read[j + 6])) / rs;
                        s = truth[i + 7] / rs;
                    }
                    else
                    {
                        q = src.Normalized();
                        t = new Vector3(locals[i + 4], locals[i + 5], locals[i + 6]);
                        s = locals[i + 7];
                    }
                    if (q.Dot(src) < 0) q = -q;
                    float sr = steps[b * 3], st = steps[b * 3 + 1], ss = steps[b * 3 + 2];
                    k[i] = Q(q.X, sr); k[i + 1] = Q(q.Y, sr); k[i + 2] = Q(q.Z, sr); k[i + 3] = Q(q.W, sr);
                    k[i + 4] = Q(t.X, st); k[i + 5] = Q(t.Y, st); k[i + 6] = Q(t.Z, st); k[i + 7] = Q(s, ss);
                    // the reader's value: the grid's local transform composed on the parent as read back
                    for (int c = 0; c < Parts; c++) read[i + c] = k[i + c] * steps[b * 3 + Kind(c)];
                    ComposeBone(parent, read, at, b);
                }
            }
        // the streams: per bone, part, clip
        var flags = new MemoryStream();
        var vals = new MemoryStream();
        using (var w = new BinaryWriter(flags, System.Text.Encoding.UTF8, leaveOpen: true))
            foreach (float s in steps) w.Write(s);
        for (int b = 0; b < nb; b++)
            for (int c = 0; c < Parts; c++)
                foreach (var (row0, frames) in clips)
                {
                    long At(int f) => (row0 + f) * (long)nb * Parts + (long)b * Parts + c;
                    int v0 = k[At(0)];
                    bool same = true;
                    for (int f = 1; f < frames && same; f++) same = k[At(f)] == v0;
                    flags.WriteByte(same ? (byte)1 : (byte)0);
                    Var(vals, Zig(v0));
                    if (same) continue;
                    int p1 = v0, p2 = v0;
                    for (int f = 1; f < frames; f++)
                    {
                        int v = k[At(f)];
                        int guess = f == 1 ? p1 : 2 * p1 - p2;
                        Var(vals, Zig(v - guess));
                        p2 = p1; p1 = v;
                    }
                }
        var raw = new byte[flags.Length + vals.Length + 8];
        BitConverter.TryWriteBytes(raw.AsSpan(0, 4), (int)flags.Length);
        BitConverter.TryWriteBytes(raw.AsSpan(4, 4), (int)vals.Length);
        flags.GetBuffer().AsSpan(0, (int)flags.Length).CopyTo(raw.AsSpan(8));
        vals.GetBuffer().AsSpan(0, (int)vals.Length).CopyTo(raw.AsSpan(8 + (int)flags.Length));
        var buf = new byte[BrotliEncoder.GetMaxCompressedLength(raw.Length) + 4];
        BitConverter.TryWriteBytes(buf.AsSpan(0, 4), raw.Length);
        if (!BrotliEncoder.TryCompress(raw, buf.AsSpan(4), out int n, 5, 22)) throw new InvalidOperationException("brotli");
        return buf[..(n + 4)];
    }

    /// <summary>Reads <see cref="Encode"/>'s body: the skeleton-space transforms (rows x bones x <see cref="Parts"/>);
    /// null when the body does not fit. With <paramref name="pool"/> the array is rented from it (it can be longer than the
    /// transforms): give it back there once read.</summary>
    public static float[] Decode(byte[] body, int[] parent, int[] order, int rows, (int Row, int Frames)[] clips, ArrayPool<float> pool = null)
    {
        if (body.Length < 4) return null;
        int rawLen = BitConverter.ToInt32(body, 0);
        if (rawLen < 8) return null;
        // the unpacked body is read once, right here: a reused buffer (a big model's is megabytes, read on every field load)
        var raw = RawBuffers.Rent(rawLen);
        float[] g = null;
        try
        {
            if (!BrotliDecoder.TryDecompress(body.AsSpan(4), raw.AsSpan(0, rawLen), out int got) || got != rawLen) return null;
            long len = (long)rows * parent.Length * Parts;
            if (len > Array.MaxLength) return null;
            g = pool != null ? pool.Rent((int)len) : new float[len];
            if (DecodeBody(raw, rawLen, g, parent, order, clips)) { var r = g; g = null; return r; }
            return null;
        }
        catch (InvalidDataException) { return null; }
        finally
        {
            RawBuffers.Return(raw);
            if (g != null) pool?.Return(g);
        }
    }

    /// <summary>The unpacked bodies' buffers (<see cref="Decode"/>), at most two of a size kept; a bigger one is not kept.</summary>
    static readonly ArrayPool<byte> RawBuffers = ArrayPool<byte>.Create(8 << 20, 2);

    static bool DecodeBody(byte[] raw, int rawLen, float[] g, int[] parent, int[] order, (int Row, int Frames)[] clips)
    {
        int nb = parent.Length;
        int flagLen = BitConverter.ToInt32(raw, 0), valLen = BitConverter.ToInt32(raw, 4);
        if (flagLen < nb * 3 * 4 || 8L + flagLen + valLen != rawLen) return false;
        var steps = new float[nb * 3];
        for (int s = 0; s < steps.Length; s++) steps[s] = BitConverter.ToSingle(raw, 8 + s * 4);
        int fp = 8 + steps.Length * 4, fEnd = 8 + flagLen, vp = fEnd, vEnd = fEnd + valLen;
        for (int b = 0; b < nb; b++)
            for (int c = 0; c < Parts; c++)
            {
                float step = steps[b * 3 + Kind(c)];
                foreach (var (row0, frames) in clips)
                {
                    long At(int f) => (row0 + f) * (long)nb * Parts + (long)b * Parts + c;
                    if (fp >= fEnd) return false;
                    bool same = raw[fp++] == 1;
                    int v0 = Unzig(ReadVar(raw, ref vp, vEnd));
                    if (same) { for (int f = 0; f < frames; f++) g[At(f)] = v0 * step; continue; }
                    g[At(0)] = v0 * step;
                    int p1 = v0, p2 = v0;
                    for (int f = 1; f < frames; f++)
                    {
                        int guess = f == 1 ? p1 : 2 * p1 - p2;
                        int v = guess + Unzig(ReadVar(raw, ref vp, vEnd));
                        g[At(f)] = v * step;
                        p2 = p1; p1 = v;
                    }
                }
            }
        if (fp != fEnd || vp != vEnd) return false;
        foreach (var (row0, frames) in clips)
            for (int f = 0; f < frames; f++)
                foreach (int b in order) ComposeBone(parent, g, (row0 + f) * (long)nb * Parts, b);
        return true;
    }

    /// <summary>The skeleton-space transforms of local transforms <paramref name="locals"/> (rows x bones x
    /// <see cref="Parts"/>), composed parent first as the sampling composes them.</summary>
    public static float[] Globals(int[] parent, int[] order, float[] locals)
    {
        int nb = parent.Length;
        var g = (float[])locals.Clone();
        for (long at = 0; at < g.Length; at += (long)nb * Parts)
            foreach (int b in order) ComposeBone(parent, g, at, b);
        return g;
    }

    // bone b's local value in a row turned into its skeleton-space one in place (its parent's already is)
    static void ComposeBone(int[] parent, float[] a, long at, int b)
    {
        {
            long i = at + (long)b * Parts;
            var rot = new Quaternion(a[i], a[i + 1], a[i + 2], a[i + 3]).Normalized();
            var pos = new Vector3(a[i + 4], a[i + 5], a[i + 6]);
            float scl = a[i + 7];
            int p = parent[b];
            if (p >= 0)
            {
                long j = at + (long)p * Parts;
                var pq = new Quaternion(a[j], a[j + 1], a[j + 2], a[j + 3]);
                var pt = new Vector3(a[j + 4], a[j + 5], a[j + 6]);
                float ps = a[j + 7];
                Put(a, i, (pq * rot).Normalized(), pt + pq * (pos * ps), ps * scl);
            }
            else Put(a, i, rot, pos, scl);
        }
    }

    static int Kind(int part) => part < 4 ? 0 : part < 7 ? 1 : 2;

    static int Q(float v, float step) => (int)Math.Clamp(MathF.Round(v / step), -1e9f, 1e9f);

    static uint Zig(int v) => (uint)((v << 1) ^ (v >> 31));
    static int Unzig(uint v) => (int)(v >> 1) ^ -(int)(v & 1);

    static void Var(Stream s, uint v)
    {
        while (v >= 0x80) { s.WriteByte((byte)(v | 0x80)); v >>= 7; }
        s.WriteByte((byte)v);
    }

    static uint ReadVar(byte[] a, ref int p, int end)
    {
        uint v = 0;
        for (int sh = 0; sh < 35; sh += 7)
        {
            if (p >= end) throw new InvalidDataException("bone track body ends early");
            byte x = a[p++];
            v |= (uint)(x & 0x7F) << sh;
            if (x < 0x80) return v;
        }
        throw new InvalidDataException("bone track varint");
    }
}
