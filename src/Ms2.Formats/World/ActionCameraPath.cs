using System.Numerics;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;

namespace Ms2.Formats.World;

/// <summary>
/// A mode-5 action camera path scene loaded from a camera model NIF under <c>Resource/Model/Camera/</c>
/// (CameraMgr::FUN_140aefb20 @0x140aefb20, camera.cpp:2384-2440; TriggerObjectCamera::vfunc_3 @0x140de7e00,
/// triggeractioncli.cpp:916-944; CActionCameraMode::vfunc_8 @0x140945060, actioncameramode.cpp:60-97).
/// Holds the camera node ("Camera01" or the first NiCamera), its transform animation channel, its optional
/// NiFOVController float curve, its end time (<see cref="MaxTime"/>), <see cref="StayLocked"/> and
/// <see cref="EndInterpolation"/>.
/// </summary>
public sealed class ActionCameraPath
{
    const string CameraArchive = "Resource/Model/Camera";
    const float RadToDeg = 180f / 3.1415927f;

    readonly Func<float, (Vector3 Pos, Vector3 RotDeg, float? Fov)> sampler;

    /// <summary>m_fMaxTime: the latest controller stop time on the camera node (camera.cpp:2425-2433).</summary>
    public float MaxTime { get; }
    /// <summary>m_24: when true, CActionCameraMode::vfunc_8 ends in lock mode (4) instead of target mode (2) (actioncameramode.cpp:85-89).</summary>
    public bool StayLocked { get; }
    /// <summary>m_20: end fly-by duration in seconds when not stay-locked (camera.cpp:2424; negative means use the trigger entity's EndInterpolationTime).</summary>
    public float EndInterpolation { get; }
    /// <summary>True when the NIF contained a camera node to drive position and rotation.</summary>
    public bool HasCamera => sampler != null;

    ActionCameraPath(float maxTime, bool stayLocked, float endInterpolation,
        Func<float, (Vector3 Pos, Vector3 RotDeg, float? Fov)> sampler)
    {
        MaxTime = MathF.Max(0f, maxTime);
        StayLocked = stayLocked;
        EndInterpolation = endInterpolation;
        this.sampler = sampler;
    }

    /// <summary>A synthetic path from an explicit sampler (tests without a camera NIF file).</summary>
    public static ActionCameraPath FromSampler(float maxTime, bool stayLocked, float endInterpolation,
        Func<float, (Vector3 Pos, Vector3 RotDeg, float? Fov)> sampler) =>
        new(maxTime, stayLocked, endInterpolation, sampler);

    /// <summary>
    /// Loads the camera NIF named by <paramref name="data"/> from <c>Resource/Model/Camera/</c> (camera.cpp:2391-2435).
    /// Returns null when <paramref name="data"/> is null or its model file is not in the archive.
    /// </summary>
    public static ActionCameraPath Load(PackSet packs, ActionCameraData data, NifSpec spec)
    {
        if (packs == null || data == null || spec == null || string.IsNullOrEmpty(data.Path)) return null;
        string entry = data.Path.Replace('\\', '/').ToLowerInvariant();
        if (!packs.Exists(CameraArchive, entry)) return null;
        var nif = NifFile.Load(spec, packs.Read(CameraArchive, entry));
        return FromNif(nif, data);
    }

    /// <summary>
    /// Extracts the camera node ("Camera01" or first NiCamera), transform animation, FOV controller, and max time
    /// from an already-loaded NIF (camera.cpp:2398-2435, triggeractioncli.cpp:922-936).
    /// </summary>
    public static ActionCameraPath FromNif(NifFile nif, ActionCameraData data)
    {
        if (nif == null || data == null) return null;
        var blocks = nif.Blocks;
        int camIdx = -1, nodeIdx = -1;
        for (int i = 0; i < blocks.Count; i++)
        {
            var b = blocks[i];
            string name = nif.NodeName(i);
            if (nodeIdx < 0 && string.Equals(name, "Camera01", StringComparison.OrdinalIgnoreCase)) nodeIdx = i;
            if (camIdx < 0 && b.Type == "NiCamera") camIdx = i;
        }
        if (nodeIdx < 0 && camIdx < 0) return new ActionCameraPath(0f, false, data.InterpolationTime, null);

        // Build parent map from NifReader's long[] Children arrays.
        var parentOf = new int[blocks.Count];
        Array.Fill(parentOf, -1);
        for (int i = 0; i < blocks.Count; i++)
        {
            var b = blocks[i];
            if (!b.Has("Children")) continue;
            foreach (long rawChild in b.Ints("Children"))
            {
                int ci = (int)rawChild;
                if (ci >= 0 && ci < blocks.Count && parentOf[ci] < 0) parentOf[ci] = i;
            }
        }

        // actioncameramode.cpp:55-63: position comes from m_spCameraNode ("Camera01") and rotation from m_pCamera (NiCamera).
        int posIdx = nodeIdx >= 0 ? nodeIdx : camIdx;
        int rotIdx = camIdx >= 0 ? camIdx : nodeIdx;
        var rotChain = BuildChain(parentOf, rotIdx);
        int posStepInRot = rotChain.IndexOf(posIdx);
        var posChain = posStepInRot >= 0 ? null : BuildChain(parentOf, posIdx);

        var anim = KfAnimation.FromControllers(nif);
        float maxTime = 0f;
        foreach (int idx in rotChain)
            maxTime = MathF.Max(maxTime, ControllerMaxTime(blocks, idx));
        if (posChain != null)
            foreach (int idx in posChain)
                maxTime = MathF.Max(maxTime, ControllerMaxTime(blocks, idx));

        // Optional NiFOVController -> NiFloatInterpolator -> NiFloatData on the NiCamera block (camera.cpp:2408-2419).
        Func<float, float?> fovEval = camIdx >= 0 ? BuildFovSampler(blocks, camIdx, ref maxTime) : null;

        var rotData = BuildChainData(nif, blocks, rotChain, anim);
        var posData = posChain != null ? BuildChainData(nif, blocks, posChain, anim) : null;

        return new ActionCameraPath(maxTime, data.StayLocked, data.InterpolationTime, time =>
        {
            float t = Math.Clamp(time, 0f, maxTime);
            Span<double> worldR = stackalloc double[9];
            Vector3 pos;
            if (posData == null)
            {
                EvaluateChain(t, rotData, posStepInRot, out pos, worldR);
            }
            else
            {
                Span<double> unusedR = stackalloc double[9];
                EvaluateChain(t, posData, posData.Count - 1, out pos, unusedR);
                EvaluateChain(t, rotData, -1, out _, worldR);
            }
            var rotDeg = MatrixToNegatedEulerDeg(worldR);
            float? fov = fovEval?.Invoke(t);
            return (pos, rotDeg, fov);
        });
    }

    sealed class ChainData
    {
        public int Count;
        public Vec3[] BaseT;
        public double[][] BaseR;
        public float[] BaseS;
        public KfChannel[] Channels;
    }

    static List<int> BuildChain(int[] parentOf, int leafIdx)
    {
        var chain = new List<int>();
        for (int cur = leafIdx; cur >= 0 && chain.Count < 64; cur = parentOf[cur]) chain.Add(cur);
        chain.Reverse();
        return chain;
    }

    static ChainData BuildChainData(NifFile nif, IReadOnlyList<NifStruct> blocks, List<int> chain, KfAnimation anim)
    {
        int n = chain.Count;
        var d = new ChainData
        {
            Count = n,
            BaseT = new Vec3[n],
            BaseR = new double[n][],
            BaseS = new float[n],
            Channels = new KfChannel[n],
        };
        for (int i = 0; i < n; i++)
        {
            var xf = ReadLocalXform(blocks[chain[i]]);
            d.BaseT[i] = xf.T;
            d.BaseR[i] = xf.R;
            d.BaseS[i] = (float)xf.S;
            string name = nif.NodeName(chain[i]);
            if (anim != null && !string.IsNullOrEmpty(name) && anim.Channels.TryGetValue(name, out var ch))
                d.Channels[i] = ch;
        }
        return d;
    }

    static void EvaluateChain(float t, ChainData d, int posStep, out Vector3 chainPos, Span<double> worldR)
    {
        double tx = 0, ty = 0, tz = 0, ws = 1.0;
        worldR[0] = 1; worldR[1] = 0; worldR[2] = 0;
        worldR[3] = 0; worldR[4] = 1; worldR[5] = 0;
        worldR[6] = 0; worldR[7] = 0; worldR[8] = 1;
        Span<double> localR = stackalloc double[9];
        Span<double> tmpR = stackalloc double[9];
        chainPos = default;

        for (int i = 0; i < d.Count; i++)
        {
            var ch = d.Channels[i];
            var lt = ch?.T != null ? ch.T(t) : d.BaseT[i];
            if (ch?.R != null) QuatToMat(ch.R(t), localR);
            else d.BaseR[i].AsSpan().CopyTo(localR);
            double ls = ch?.S != null ? ch.S(t) : d.BaseS[i];

            // world = world.Compose(local): T' = ws * (worldR * lt) + T; R' = worldR * localR; S' = ws * ls
            tx += ws * (worldR[0] * lt.X + worldR[1] * lt.Y + worldR[2] * lt.Z);
            ty += ws * (worldR[3] * lt.X + worldR[4] * lt.Y + worldR[5] * lt.Z);
            tz += ws * (worldR[6] * lt.X + worldR[7] * lt.Y + worldR[8] * lt.Z);
            for (int r = 0; r < 3; r++)
            {
                int ro = r * 3;
                double a0 = worldR[ro], a1 = worldR[ro + 1], a2 = worldR[ro + 2];
                tmpR[ro] = a0 * localR[0] + a1 * localR[3] + a2 * localR[6];
                tmpR[ro + 1] = a0 * localR[1] + a1 * localR[4] + a2 * localR[7];
                tmpR[ro + 2] = a0 * localR[2] + a1 * localR[5] + a2 * localR[8];
            }
            tmpR.CopyTo(worldR);
            ws *= ls;

            if (i == posStep)
                chainPos = new Vector3((float)tx, (float)ty, (float)tz);
        }
    }

    /// <summary>Evaluates the camera path at <paramref name="time"/> seconds, clamped to [0, <see cref="MaxTime"/>].</summary>
    public (Vector3 Position, Vector3 RotationDeg, float? Fov) Sample(float time) =>
        sampler != null ? sampler(Math.Clamp(time, 0f, MaxTime)) : default;

    /// <summary>
    /// NiMatrix3::ToEulerAnglesXYZ negated and converted to degrees (actioncameramode.cpp:65-68, triggeractioncli.cpp:930-934):
    /// the client negates the Gamebryo angles once, the same as Ms2.Net.CameraMath.ToEuler.
    /// </summary>
    public static Vector3 MatrixToNegatedEulerDeg(double[] m) => MatrixToNegatedEulerDeg(m.AsSpan());

    /// <summary>Zero-allocation span overload of <see cref="MatrixToNegatedEulerDeg(double[])"/>.</summary>
    public static Vector3 MatrixToNegatedEulerDeg(ReadOnlySpan<double> m)
    {
        // ToEulerAnglesXYZ (Matrix3_Win32.cpp:938-971) gives y = -asin(m02), x = atan2(m12, m22), z = atan2(m01, m00); the
        // pole cases start within EE_RIGHT_ANGLE_EPSILON (1e-3 rad) of +-90 deg and take x from m10, m11. These are
        // those angles negated.
        const double eps = 1e-3;
        double y = Math.Asin(Math.Clamp(m[2], -1.0, 1.0));
        double ax, ay, az;
        if (y < Math.PI / 2 - eps)
        {
            if (y > -(Math.PI / 2 - eps)) { ax = Math.Atan2(-m[5], m[8]); ay = y; az = Math.Atan2(-m[1], m[0]); }
            else { ax = -Math.Atan2(m[3], m[4]); ay = -Math.PI / 2; az = 0; }
        }
        else { ax = Math.Atan2(m[3], m[4]); ay = Math.PI / 2; az = 0; }
        return new Vector3((float)(ax * RadToDeg), (float)(ay * RadToDeg), (float)(az * RadToDeg));
    }

    static float ControllerMaxTime(IReadOnlyList<NifStruct> blocks, int nodeIdx)
    {
        float max = 0f;
        long ci = blocks[nodeIdx].IntOr("Controller", -1);
        int guard = 0;
        while (ci >= 0 && ci < blocks.Count && guard++ < 32)
        {
            var c = blocks[(int)ci];
            if (c.Has("Stop Time")) max = MathF.Max(max, c.Float("Stop Time"));
            ci = c.IntOr("Next Controller", -1);
        }
        return max;
    }

    static Func<float, float?> BuildFovSampler(IReadOnlyList<NifStruct> blocks, int camIdx, ref float maxTime)
    {
        long ci = blocks[camIdx].IntOr("Controller", -1);
        int guard = 0;
        while (ci >= 0 && ci < blocks.Count && guard++ < 32)
        {
            var c = blocks[(int)ci];
            if (c.Type == "NiFOVController" || c.Type.Contains("FOV", StringComparison.OrdinalIgnoreCase))
            {
                if (c.Has("Stop Time")) maxTime = MathF.Max(maxTime, c.Float("Stop Time"));
                long ii = c.IntOr("Interpolator", -1);
                if (ii >= 0 && ii < blocks.Count)
                {
                    var ip = blocks[(int)ii];
                    long di = ip.IntOr("Data", -1);
                    if (di >= 0 && di < blocks.Count && blocks[(int)di].Has("Data"))
                    {
                        var keys = ReadFloatKeys(blocks[(int)di].Struct("Data"));
                        if (keys.Count > 0)
                        {
                            float freq = c.Has("Frequency") && c.Float("Frequency") > 0f ? c.Float("Frequency") : 1f;
                            float phase = c.Has("Phase") ? c.Float("Phase") : 0f;
                            return t => EvalFloatKeys(keys, t * freq + phase) * RadToDeg;
                        }
                    }
                    if (ip.Has("Value"))
                    {
                        float val = ip.Float("Value");
                        if (val > 0f && val < 10f) return _ => val * RadToDeg;
                    }
                }
            }
            ci = c.IntOr("Next Controller", -1);
        }
        return null;
    }

    static List<(float Time, float Value)> ReadFloatKeys(NifStruct keyGroup)
    {
        var list = new List<(float, float)>();
        if (keyGroup == null || !keyGroup.Has("Keys")) return list;
        foreach (var k in keyGroup.Structs("Keys"))
        {
            if (k != null && k.Has("Time") && k.Has("Value"))
                list.Add((k.Float("Time"), k.Float("Value")));
        }
        return list;
    }

    static float EvalFloatKeys(List<(float Time, float Value)> keys, float t)
    {
        if (t <= keys[0].Time) return keys[0].Value;
        if (t >= keys[^1].Time) return keys[^1].Value;
        for (int i = 0; i < keys.Count - 1; i++)
        {
            var a = keys[i];
            var b = keys[i + 1];
            if (t <= b.Time)
            {
                float span = b.Time - a.Time;
                float u = span > 1e-6f ? (t - a.Time) / span : 0f;
                return a.Value + (b.Value - a.Value) * u;
            }
        }
        return keys[^1].Value;
    }

    static Xform ReadLocalXform(NifStruct n)
    {
        var t = n.Has("Translation") ? ReadVec3(n.Struct("Translation")) : new Vec3(0, 0, 0);
        double[] r = n.Has("Rotation") ? ReadMat3(n.Struct("Rotation")) : new[] { 1.0, 0, 0, 0, 1, 0, 0, 0, 1 };
        float s = n.Has("Scale") ? n.Float("Scale") : 1f;
        return new Xform(t, r, s);
    }

    static Vec3 ReadVec3(NifStruct v) => new(v.Float("x"), v.Float("y"), v.Float("z"));

    // NiMatrix3::LoadBinary (NiMatrix3.cpp:23-30) streams m_pEntry row by row; nif.xml names those floats m11 m21 m31 m12 m22 m32 m13 m23 m33,
    // so entry [r][c] is the field named m{c+1}{r+1} (NifModel.XformOf reads the same file order).
    static double[] ReadMat3(NifStruct m) => new double[]
    {
        m.Float("m11"), m.Float("m21"), m.Float("m31"),
        m.Float("m12"), m.Float("m22"), m.Float("m32"),
        m.Float("m13"), m.Float("m23"), m.Float("m33"),
    };

    static void QuatToMat(Quat q, Span<double> o)
    {
        double w = q.W, x = q.X, y = q.Y, z = q.Z;
        double xx = x * x, yy = y * y, zz = z * z;
        double xy = x * y, xz = x * z, yz = y * z;
        double wx = w * x, wy = w * y, wz = w * z;
        o[0] = 1 - 2 * (yy + zz); o[1] = 2 * (xy - wz); o[2] = 2 * (xz + wy);
        o[3] = 2 * (xy + wz); o[4] = 1 - 2 * (xx + zz); o[5] = 2 * (yz - wx);
        o[6] = 2 * (xz - wy); o[7] = 2 * (yz + wx); o[8] = 1 - 2 * (xx + yy);
    }
}
