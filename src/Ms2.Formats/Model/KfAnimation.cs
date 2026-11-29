using Ms2.Formats.Nif;

namespace Ms2.Formats.Model;

/// <summary>One node's animated channels. A null channel means the sequence leaves that part of the pose alone.</summary>
public sealed class KfChannel
{
    public Func<double, Vec3> T;
    public Func<double, Quat> R;
    public Func<double, double> S;
}

/// <summary>A KF sequence (NiSequenceData) with evaluators for keyed and B-spline transform channels.</summary>
public sealed class KfAnimation
{
    public string Name;
    public double Duration;
    public Dictionary<string, KfChannel> Channels = new();
    /// <summary>
    /// The NiMaterialProperty alpha that the sequence's NiAlphaController evaluators give, by the name of the object that
    /// holds the property. Playing the sequence binds each one to that object's NiAlphaController
    /// (NiMultiTargetPoseHandler::FillInfo: the object by name, its property by RTTI name, the controller by type), and
    /// NiAlphaController::Update writes the value with NiMaterialProperty::SetAlpha, in place of the nif's stored alpha.
    /// </summary>
    public Dictionary<string, Func<double, double>> MaterialAlpha = new(StringComparer.Ordinal);
    public List<(double time, string text)> TextKeys = new();

    const long Invalid = 0xFFFF;
    const double FltMax = 3.0e38;

    sealed class Key
    {
        public double Time; public double[] V, Fwd, Bwd;
    }

    /// <summary>The keyed value at t, written to o (key width; no allocation, the per-frame path).</summary>
    static void Lerp(List<Key> keys, double t, Span<double> o)
    {
        if (t <= keys[0].Time) { keys[0].V.CopyTo(o); return; }
        if (t >= keys[^1].Time) { keys[^1].V.CopyTo(o); return; }
        for (int i = 0; i + 1 < keys.Count; i++)
        {
            var a = keys[i]; var b = keys[i + 1];
            if (a.Time <= t && t <= b.Time)
            {
                double span = b.Time - a.Time;
                double u = (t - a.Time) / (span == 0 ? 1.0 : span);
                int n = a.V.Length;
                if (a.Fwd != null)
                {
                    // quadratic keys: a span uses key0's Backward and key1's Forward (stream order is in, out)
                    double h00 = 2 * u * u * u - 3 * u * u + 1, h10 = u * u * u - 2 * u * u + u;
                    double h01 = -2 * u * u * u + 3 * u * u, h11 = u * u * u - u * u;
                    for (int k = 0; k < n; k++) o[k] = h00 * a.V[k] + h10 * a.Bwd[k] + h01 * b.V[k] + h11 * b.Fwd[k];
                }
                else
                    for (int k = 0; k < n; k++) o[k] = a.V[k] * (1 - u) + b.V[k] * u;
                return;
            }
        }
        keys[^1].V.CopyTo(o);
    }

    static double Lerp1(List<Key> keys, double t) { Span<double> o = stackalloc double[4]; Lerp(keys, t, o); return o[0]; }

    // one Euler axis' angle at t (0 without keys); a static helper, as a local function in the curve lambda would allocate a closure per call
    static double Ang(List<Key>[] euler, int i, double t) => euler[i] != null ? Lerp1(euler[i], t) : 0.0;

    static Quat SlerpKeys(List<(double t, Quat q)> keys, double t)
    {
        if (t <= keys[0].t) return keys[0].q;
        if (t >= keys[^1].t) return keys[^1].q;
        for (int i = 0; i + 1 < keys.Count; i++)
        {
            var a = keys[i]; var b = keys[i + 1];
            if (a.t <= t && t <= b.t)
            {
                double span = b.t - a.t;
                return Quat.Slerp(a.q, b.q, (t - a.t) / (span == 0 ? 1.0 : span));
            }
        }
        return keys[^1].q;
    }

    /// <summary>
    /// TBC (Kochanek-Bartels) quaternion keys: per key the outgoing (a) and incoming (b) squad control points, from the log
    /// differences to its neighbours weighted by tension, continuity and bias, scaled for uneven key spacing. The end keys use
    /// themselves as the missing neighbour.
    /// </summary>
    static (Quat a, Quat b)[] TbcControls(List<(double t, Quat q)> keys, List<NifStruct> tbc)
    {
        int n = keys.Count;
        var q = keys.Select(k => k.q).ToArray();
        for (int i = 1; i < n; i++) if (q[i - 1].Dot(q[i]) < 0) q[i] = -q[i];
        for (int i = 0; i < n; i++) keys[i] = (keys[i].t, q[i]);
        var o = new (Quat a, Quat b)[n];
        for (int i = 0; i < n; i++)
        {
            var qp = q[Math.Max(0, i - 1)]; var qn = q[Math.Min(n - 1, i + 1)];
            var dIn = (qp.Conjugate() * q[i]).Log();
            var dOut = (q[i].Conjugate() * qn).Log();
            double T = tbc[i]?.Float("t") ?? 0, B = tbc[i]?.Float("b") ?? 0, C = tbc[i]?.Float("c") ?? 0;
            double dtIn = i > 0 ? keys[i].t - keys[i - 1].t : 0, dtOut = i + 1 < n ? keys[i + 1].t - keys[i].t : 0;
            double sum = dtIn + dtOut;
            double adjOut = sum > 0 && i > 0 && i + 1 < n ? 2 * dtOut / sum : 1, adjIn = sum > 0 && i > 0 && i + 1 < n ? 2 * dtIn / sum : 1;
            var tOut = (dIn * ((1 - T) * (1 + C) * (1 + B) / 2) + dOut * ((1 - T) * (1 - C) * (1 - B) / 2)) * adjOut;
            var tIn = (dIn * ((1 - T) * (1 - C) * (1 + B) / 2) + dOut * ((1 - T) * (1 + C) * (1 - B) / 2)) * adjIn;
            o[i] = (q[i] * ((tOut + dOut * -1) * 0.5).Exp(), q[i] * ((dIn + tIn * -1) * 0.5).Exp());
        }
        return o;
    }

    /// <summary>
    /// Bezier quaternion keys (NiBezRotKey::FillDerivedVals, NiBezRotKey.cpp:82-108): each key's squad control point, used
    /// both ways, is Quaternion::Intermediate(q[i-1], q[i], q[i+1]) = q[i] * exp(-(log(q[i]^-1 q[i-1]) + log(q[i]^-1
    /// q[i+1])) / 4) (efd Quaternion.cpp), the end keys standing in for their missing neighbour. First, as for every
    /// rotation key (NiRotKey::FillDerivedVals, NiRotKey.cpp:229-253), a key is negated where it makes an obtuse angle
    /// with the one before and w is clamped to [-1, 1]. A pair of keys is then squad-interpolated
    /// (NiBezRotKey::Interpolate, :71-79), as SquadKeys does.
    /// </summary>
    static (Quat a, Quat b)[] BezControls(List<(double t, Quat q)> keys)
    {
        int n = keys.Count;
        var q = new Quat[n];
        for (int i = 0; i < n; i++) q[i] = keys[i].q;
        for (int i = 1; i < n; i++) if (q[i - 1].Dot(q[i]) < 0) q[i] = -q[i];
        for (int i = 0; i < n; i++) { q[i] = q[i] with { W = Math.Clamp(q[i].W, -1, 1) }; keys[i] = (keys[i].t, q[i]); }
        var o = new (Quat a, Quat b)[n];
        if (n < 2) return o;
        for (int i = 0; i < n; i++)
        {
            Quat p = q[Math.Max(0, i - 1)], c = q[i], nx = q[Math.Min(n - 1, i + 1)], inv = c.Conjugate();
            var m = c * (((inv * p).Log() + (inv * nx).Log()) * -0.25).Exp();
            o[i] = (m, m);
        }
        return o;
    }

    static Quat SquadKeys(List<(double t, Quat q)> keys, (Quat a, Quat b)[] c, double t)
    {
        if (t <= keys[0].t) return keys[0].q;
        if (t >= keys[^1].t) return keys[^1].q;
        for (int i = 0; i + 1 < keys.Count; i++)
        {
            var k0 = keys[i]; var k1 = keys[i + 1];
            if (k0.t <= t && t <= k1.t)
            {
                double span = k1.t - k0.t, u = (t - k0.t) / (span == 0 ? 1.0 : span);
                return Quat.Slerp(Quat.Slerp(k0.q, k1.q, u), Quat.Slerp(c[i].a, c[i + 1].b, u), 2 * u * (1 - u));
            }
        }
        return keys[^1].q;
    }

    static double[] V3(NifStruct v) => new double[] { v.Float("x"), v.Float("y"), v.Float("z") };
    static double[] Scalar(object o) => new double[] { o is float f ? f : Convert.ToDouble(o) };

    /// <summary>Keys of a KeyGroup (float or vector), or null when it has none.</summary>
    static List<Key> KeyGroup(NifStruct g, Func<object, double[]> conv)
    {
        if (g == null || g.IntOr("Num Keys", 0) == 0) return null;
        long it = g.Int("Interpolation");
        if (it != 1 && it != 2 && it != 3 && it != 5) throw new NotSupportedException("key interpolation " + it);
        var keys = new List<Key>();
        var tbc = new List<NifStruct>();
        foreach (var k in g.Structs("Keys"))
        {
            var key = new Key { Time = k.Float("Time"), V = conv(k["Value"]) };
            if (it == 2) { key.Fwd = conv(k["Forward"]); key.Bwd = conv(k["Backward"]); }
            if (it == 3) tbc.Add(k.Struct("TBC"));
            keys.Add(key);
        }
        if (it == 3) TbcTangents(keys, tbc);
        return keys;
    }

    /// <summary>TBC (Kochanek-Bartels) keys as Hermite tangents per span, in the quadratic key slots (Bwd out, Fwd in).</summary>
    static void TbcTangents(List<Key> keys, List<NifStruct> tbc)
    {
        int n = keys.Count, dim = keys[0].V.Length;
        for (int i = 0; i < n; i++)
        {
            var p = keys[Math.Max(0, i - 1)].V; var c = keys[i].V; var nx = keys[Math.Min(n - 1, i + 1)].V;
            double T = tbc[i].Float("t"), B = tbc[i].Float("b"), C = tbc[i].Float("c");
            double dtIn = i > 0 ? keys[i].Time - keys[i - 1].Time : 0, dtOut = i + 1 < n ? keys[i + 1].Time - keys[i].Time : 0;
            bool inner = i > 0 && i + 1 < n && dtIn + dtOut > 0;
            double adjOut = inner ? 2 * dtOut / (dtIn + dtOut) : 1, adjIn = inner ? 2 * dtIn / (dtIn + dtOut) : 1;
            keys[i].Bwd = new double[dim]; keys[i].Fwd = new double[dim];
            for (int d = 0; d < dim; d++)
            {
                double dIn = c[d] - p[d], dOut = nx[d] - c[d];
                keys[i].Bwd[d] = ((1 - T) * (1 + C) * (1 + B) / 2 * dIn + (1 - T) * (1 - C) * (1 - B) / 2 * dOut) * adjOut;
                keys[i].Fwd[d] = ((1 - T) * (1 - C) * (1 + B) / 2 * dIn + (1 - T) * (1 + C) * (1 - B) / 2 * dOut) * adjIn;
            }
        }
    }

    static double[] VecConv(object o) => V3((NifStruct)o);

    /// <summary>Open uniform cubic B-spline with nq control points (rows of cps, dim wide), t in [0,1].</summary>
    static void BSpline(double[] cps, int nq, double t01, int dim, Span<double> o)
    {
        const int deg = 3;
        int qmd = nq - deg;
        t01 = Math.Clamp(t01, 0.0, 1.0);
        double T; int imin;
        if (t01 >= 1.0) { T = qmd; imin = nq - 1 - deg; }
        else { T = qmd * t01; imin = (int)T; }
        int imax = imin + deg;
        Span<double> knot = stackalloc double[2 * deg];
        for (int i1 = imax + 1 - deg, j = 0; i1 < imax + 1 + deg; i1++, j++)
            knot[j] = i1 <= deg ? 0.0 : (i1 >= nq ? qmd : i1 - deg);
        Span<double> val = stackalloc double[deg + 1];
        val[deg] = 1.0;
        for (int row = deg - 1; row >= 0; row--)
        {
            int k0 = deg, k1 = row;
            double inv = 1.0 / (knot[k0] - knot[k1]);
            double c1 = (knot[k0] - T) * inv;
            val[row] = c1 * val[row + 1];
            for (int col = row + 1; col < deg; col++)
            {
                double c0 = (T - knot[k1]) * inv;
                val[col] *= c0;
                k0++; k1++;
                inv = 1.0 / (knot[k0] - knot[k1]);
                c1 = (knot[k0] - T) * inv;
                val[col] += c1 * val[col + 1];
            }
            double c0b = (T - knot[k1]) * inv;
            val[deg] *= c0b;
        }
        o[..dim].Clear();
        for (int k = 0; k <= deg; k++)
            for (int d = 0; d < dim; d++) o[d] += val[k] * cps[(imin + k) * dim + d];
    }

    static Quat QuatOf(NifStruct q) => new(q.Float("w"), q.Float("x"), q.Float("y"), q.Float("z"));

    /// <summary>A keyed transform channel (NiTransformData keys, or the constant pose value when a channel has no keys).</summary>
    static void KeyedChannel(List<NifStruct> B, NifStruct v, long di, KfChannel ch, bool tOn, bool rOn, bool sOn)
    {
        var data = di >= 0 ? B[(int)di] : null;
        List<Key> keysT = null, keysS = null;
        List<(double, Quat)> keysR = null;
        (Quat a, Quat b)[] tbcR = null;
        List<Key>[] euler = null;
        if (data != null)
        {
            if (data.IntOr("Num Rotation Keys", 0) != 0)
            {
                long rt = data.Int("Rotation Type");
                if (rt == 4)
                    euler = data.Structs("XYZ Rotations").Select(g => KeyGroup(g, Scalar)).ToArray();
                else
                {
                    if (rt < 1 || rt > 5) throw new NotSupportedException("rotation key type " + rt);
                    var qk = data.Structs("Quaternion Keys");
                    keysR = qk.Select(k => ((double)k.Float("Time"), QuatOf(k.Struct("Value")))).ToList();
                    if (rt == 3) tbcR = TbcControls(keysR, qk.Select(k => k.Struct("TBC")).ToList());
                    else if (rt == 2) tbcR = BezControls(keysR);
                }
            }
            keysT = KeyGroup(data.TryGetValue("Translations", out var tg) ? tg as NifStruct : null, VecConv);
            keysS = KeyGroup(data.TryGetValue("Scales", out var sg) ? sg as NifStruct : null, Scalar);
        }
        if (tOn)
        {
            if (keysT != null) ch.T = t => { Span<double> a = stackalloc double[4]; Lerp(keysT, t, a); return new Vec3(a[0], a[1], a[2]); };
            else
            {
                var c = V3(v.Struct("Translation"));
                if (Math.Abs(c[0]) < FltMax) { var cv = new Vec3(c[0], c[1], c[2]); ch.T = _ => cv; }
            }
        }
        if (rOn)
        {
            if (euler != null)
                ch.R = t =>
                {
                    // Gamebryo XYZ Euler keys: q = qZ * qY * qX
                    return Quat.FromAxis(2, Ang(euler, 2, t)) * Quat.FromAxis(1, Ang(euler, 1, t)) * Quat.FromAxis(0, Ang(euler, 0, t));
                };
            else if (keysR != null && tbcR != null) ch.R = t => SquadKeys(keysR, tbcR, t);
            else if (keysR != null) ch.R = t => SlerpKeys(keysR, t);
            else
            {
                var r = v.Struct("Rotation");
                double w = r.Float("w");
                if (w < FltMax && w > -FltMax) { var q = QuatOf(r); ch.R = _ => q; }
            }
        }
        if (sOn)
        {
            if (keysS != null) ch.S = t => Lerp1(keysS, t);
            else
            {
                double s = v.Float("Scale");
                if (Math.Abs(s) < FltMax) ch.S = _ => s;
            }
        }
    }

    /// <summary>The transform channel of an evaluator or interpolator block (NiTransformEvaluator / NiTransformInterpolator / the B-spline ones); null for other types.</summary>
    public static KfChannel ChannelOf(NifFile kf, NifStruct e)
    {
        var B = kf.Blocks;
        var ct = e.TryGetValue("Channel Types", out _) ? e.Ints("Channel Types") : new long[] { 1, 1, 1 };
        var ch = new KfChannel();
        if (e.Type == "NiTransformEvaluator" || e.Type == "NiTransformInterpolator")
        {
            var v = e.TryGetValue("Value", out var vv) ? (NifStruct)vv : e.Struct("Transform");
            KeyedChannel(B, v, e.Int("Data"), ch, ct[0] != 0, ct[1] != 0, ct[2] != 0);
        }
        else if (e.Type is "NiBSplineCompTransformEvaluator" or "NiBSplineTransformEvaluator")
        {
            bool comp = e.Type == "NiBSplineCompTransformEvaluator";
            long di = e.Int("Data"), bi = e.Int("Basis Data");
            var data = di >= 0 ? B[(int)di] : null;
            int nq = bi >= 0 ? (int)B[(int)bi].Int("Num Control Points") : 0;
            double t0 = e.Float("Start Time"), t1 = e.Float("End Time");
            double span = t1 - t0 == 0 ? 1.0 : t1 - t0;
            var x = e.Struct("Transform");

            double[] Mk(long handle, int dim, string offKey, string halfKey)
            {
                var cps = new double[nq * dim];
                if (comp)
                {
                    var raw = data.Ints("Compact Control Points");
                    double off = e.Float(offKey), half = e.Float(halfKey);
                    for (int i = 0; i < cps.Length; i++) cps[i] = off + half * raw[handle + i] / 32767.0;
                }
                else
                {
                    var raw = data.Floats("Float Control Points");
                    for (int i = 0; i < cps.Length; i++) cps[i] = raw[handle + i];
                }
                return cps;
            }

            if (ct[0] != 0)
            {
                long h = e.Int("Translation Handle");
                if (h != Invalid) { var cp = Mk(h, 3, "Translation Offset", "Translation Half Range"); ch.T = t => { Span<double> a = stackalloc double[3]; BSpline(cp, nq, (t - t0) / span, 3, a); return new Vec3(a[0], a[1], a[2]); }; }
                else
                {
                    var c = V3(x.Struct("Translation"));
                    if (Math.Abs(c[0]) < FltMax) { var cv = new Vec3(c[0], c[1], c[2]); ch.T = _ => cv; }
                }
            }
            if (ct[1] != 0)
            {
                long h = e.Int("Rotation Handle");
                if (h != Invalid) { var cp = Mk(h, 4, "Rotation Offset", "Rotation Half Range"); ch.R = t => { Span<double> a = stackalloc double[4]; BSpline(cp, nq, (t - t0) / span, 4, a); return new Quat(a[0], a[1], a[2], a[3]).Normalized(); }; }
                else
                {
                    var r = x.Struct("Rotation");
                    if (Math.Abs(r.Float("w")) < FltMax) { var q = QuatOf(r); ch.R = _ => q; }
                }
            }
            if (ct[2] != 0)
            {
                long h = e.Int("Scale Handle");
                if (h != Invalid) { var cp = Mk(h, 1, "Scale Offset", "Scale Half Range"); ch.S = t => { Span<double> a = stackalloc double[1]; BSpline(cp, nq, (t - t0) / span, 1, a); return a[0]; }; }
                else
                {
                    double s = x.Float("Scale");
                    if (Math.Abs(s) < FltMax) ch.S = _ => s;
                }
            }
        }
        else return null;
        return ch.T != null || ch.R != null || ch.S != null ? ch : null;
    }

    /// <summary>
    /// The value of a float evaluator that drives an NiMaterialProperty's NiAlphaController (keyed, constant or B-spline);
    /// null for any other evaluator, or for one without a valid value (no keys and FLT_MAX / -FLT_MAX), which does not update.
    /// </summary>
    public static Func<double, double> MaterialAlphaOf(NifFile kf, NifStruct e)
    {
        if (kf.StrField(e, "Property Type") != "NiMaterialProperty" || kf.StrField(e, "Controller Type") != "NiAlphaController") return null;
        var B = kf.Blocks;
        switch (e.Type)
        {
            case "NiConstFloatEvaluator":
            {
                double v = e.Float("Value");
                return Math.Abs(v) < FltMax ? _ => v : null;
            }
            case "NiFloatEvaluator":
            {
                long di = e.IntOr("Data", -1);
                var keys = di >= 0 ? KeyGroup(B[(int)di].Struct("Data"), Scalar) : null;
                return keys != null ? t => Lerp1(keys, t) : null;
            }
            case "NiBSplineFloatEvaluator" or "NiBSplineCompFloatEvaluator":
            {
                long h = e.Int("Handle"), di = e.Int("Data"), bi = e.Int("Basis Data");
                if (h == Invalid || di < 0 || bi < 0) return null;
                int nq = (int)B[(int)bi].Int("Num Control Points");
                double t0 = e.Float("Start Time"), t1 = e.Float("End Time"), span = t1 - t0 == 0 ? 1.0 : t1 - t0;
                var cp = new double[nq];
                if (e.Type == "NiBSplineCompFloatEvaluator")
                {
                    var raw = B[(int)di].Ints("Compact Control Points");
                    double off = e.Float("Offset"), half = e.Float("Half Range");
                    for (int i = 0; i < nq; i++) cp[i] = off + half * raw[h + i] / 32767.0;
                }
                else
                {
                    var raw = B[(int)di].Floats("Float Control Points");
                    for (int i = 0; i < nq; i++) cp[i] = raw[h + i];
                }
                return t => { Span<double> a = stackalloc double[1]; BSpline(cp, nq, (t - t0) / span, 1, a); return a[0]; };
            }
            default: return null;
        }
    }

    public static KfAnimation Load(NifFile kf)
    {
        var B = kf.Blocks;
        var seq = B.First(b => b.Type == "NiSequenceData");
        var anim = new KfAnimation { Name = kf.StrField(seq, "Name"), Duration = seq.Float("Duration"), Cycle = (int)seq.IntOr("Cycle Type", 0) };
        foreach (var ei in seq.Ints("Evaluators"))
        {
            if (ei < 0) continue;
            var e = B[(int)ei];
            var node = kf.StrField(e, "Node Name");
            var ch = ChannelOf(kf, e);
            if (ch != null) anim.Channels[node] = ch;
            else if (MaterialAlphaOf(kf, e) is { } alpha) anim.MaterialAlpha[node] = alpha;
        }
        long tki = seq.Int("Text Keys");
        if (tki >= 0)
            foreach (var k in B[(int)tki].Structs("Text Keys"))
                anim.TextKeys.Add((k.Float("Time"), kf.StrField(k, "Value")));
        return anim;
    }

    /// <summary>Cycle type: a KF sequence's own (NiSequenceData "Cycle Type", NiAnimationConstants::CycleType), or for
    /// <see cref="FromControllers"/> that of the controllers (NiTimeController flags bits 1-2).</summary>
    public int Cycle;          // 0 loop, 1 reverse (back and forth), 2 clamp

    /// <summary>Block names of transform controller targets that are not NiNodes (rigid meshes).</summary>
    public HashSet<string> MeshTargets = new(StringComparer.Ordinal);

    /// <summary>
    /// The transform controllers stored in a model NIF (NiTransformController on its nodes, as on flags, wheels and
    /// effect meshes) as one sequence: the node name -> channel, timed from the earliest controller start to the latest
    /// stop. Returns null when the NIF has no keyed transform controller. Frequency and phase are applied per channel.
    /// </summary>
    public static KfAnimation FromControllers(NifFile nif)
    {
        var B = nif.Blocks;
        var ctrls = new List<(NifStruct c, string target, bool mesh)>();
        foreach (var c in B)
        {
            if (c.Type != "NiTransformController" || !c.Has("Target")) continue;
            long ti = c.Int("Target"), ii = c.IntOr("Interpolator", -1);
            if (ti < 0 || ii < 0 || B[(int)ii].Type != "NiTransformInterpolator") continue;
            if (B[(int)ii].IntOr("Data", -1) < 0) continue;                // a constant pose, nothing moves
            var name = nif.NodeName((int)ti);
            if (string.IsNullOrEmpty(name)) continue;
            ctrls.Add((c, name, B[(int)ti].Type != "NiNode"));
        }
        if (ctrls.Count == 0) return null;
        double start = ctrls.Min(x => (double)x.c.Float("Start Time")), stop = ctrls.Max(x => (double)x.c.Float("Stop Time"));
        var anim = new KfAnimation { Name = "controllers", Duration = Math.Max(stop - start, 1.0 / 30) };
        anim.Cycle = (int)((ctrls[0].c.IntOr("Flags", 8) >> 1) & 3);
        foreach (var (c, target, mesh) in ctrls)
        {
            var ip = B[(int)c.Int("Interpolator")];
            var ch = new KfChannel();
            KeyedChannel(B, ip.Struct("Transform"), ip.Int("Data"), ch, true, true, true);
            double freq = c.Float("Frequency"), phase = c.Float("Phase");
            if (freq <= 0) freq = 1;
            // the key time for sequence time u (from the earliest start): (u + start) * frequency + phase
            if (freq != 1 || phase != 0 || start != 0)
            {
                var (t0, r0, s0) = (ch.T, ch.R, ch.S);
                double Map(double u) => (u + start) * freq + phase;
                if (t0 != null) ch.T = u => t0(Map(u));
                if (r0 != null) ch.R = u => r0(Map(u));
                if (s0 != null) ch.S = u => s0(Map(u));
            }
            if (ch.T == null && ch.R == null && ch.S == null) continue;
            anim.Channels[target] = ch;
            if (mesh) anim.MeshTargets.Add(target);
        }
        return anim.Channels.Count == 0 ? null : anim;
    }
}
