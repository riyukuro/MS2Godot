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
        int targetIdx = nodeIdx >= 0 ? nodeIdx : camIdx;
        if (targetIdx < 0) return new ActionCameraPath(0f, data.StayLocked, data.InterpolationTime, null);

        // Build parent chain from root to targetIdx so world transforms compose cleanly at any sample time.
        var parentOf = new int[blocks.Count];
        Array.Fill(parentOf, -1);
        for (int i = 0; i < blocks.Count; i++)
        {
            var b = blocks[i];
            if (!b.Has("Children")) continue;
            if (b["Children"] is List<object> children)
            {
                foreach (var c in children)
                {
                    int ci = Convert.ToInt32(c);
                    if (ci >= 0 && ci < blocks.Count && parentOf[ci] < 0) parentOf[ci] = i;
                }
            }
        }
        var chain = new List<int>();
        for (int cur = targetIdx; cur >= 0 && chain.Count < 64; cur = parentOf[cur]) chain.Add(cur);
        chain.Reverse();

        var anim = KfAnimation.FromControllers(nif);
        float maxTime = 0f;
        foreach (int idx in chain)
            maxTime = MathF.Max(maxTime, ControllerMaxTime(blocks, idx));
        if (camIdx >= 0 && camIdx != targetIdx)
            maxTime = MathF.Max(maxTime, ControllerMaxTime(blocks, camIdx));

        // Optional NiFOVController -> NiFloatInterpolator -> NiFloatData on the NiCamera block (camera.cpp:2408-2419).
        Func<float, float?> fovEval = camIdx >= 0 ? BuildFovSampler(blocks, camIdx, ref maxTime) : null;

        // Pre-read static local transforms along the chain once.
        var baseXforms = new Xform[chain.Count];
        var names = new string[chain.Count];
        for (int i = 0; i < chain.Count; i++)
        {
            baseXforms[i] = ReadLocalXform(blocks[chain[i]]);
            names[i] = nif.NodeName(chain[i]);
        }

        return new ActionCameraPath(maxTime, data.StayLocked, data.InterpolationTime, time =>
        {
            float t = Math.Clamp(time, 0f, maxTime);
            var world = Xform.Identity;
            for (int i = 0; i < chain.Count; i++)
            {
                var local = baseXforms[i];
                if (anim != null && !string.IsNullOrEmpty(names[i]) && anim.Channels.TryGetValue(names[i], out var ch))
                {
                    var tr = ch.T != null ? ch.T(t) : local.T;
                    var rot = ch.R != null ? QuatToMat(ch.R(t)) : local.R;
                    var sc = ch.S != null ? (float)ch.S(t) : local.S;
                    local = new Xform(tr, rot, sc);
                }
                world = world.Compose(local);
            }
            var pos = new Vector3((float)world.T.X, (float)world.T.Y, (float)world.T.Z);
            var rotDeg = MatrixToNegatedEulerDeg(world.R);
            float? fov = fovEval?.Invoke(t);
            return (pos, rotDeg, fov);
        });
    }

    /// <summary>Evaluates the camera path at <paramref name="time"/> seconds, clamped to [0, <see cref="MaxTime"/>].</summary>
    public (Vector3 Position, Vector3 RotationDeg, float? Fov) Sample(float time) =>
        sampler != null ? sampler(Math.Clamp(time, 0f, MaxTime)) : default;

    /// <summary>
    /// NiMatrix3::ToEulerAnglesXYZ negated and converted to degrees (actioncameramode.cpp:74-77, triggeractioncli.cpp:932-934).
    /// </summary>
    public static Vector3 MatrixToNegatedEulerDeg(double[] m)
    {
        double r02 = Math.Clamp(m[2], -1.0, 1.0);
        double ry = Math.Asin(r02);
        double rx, rz;
        if (r02 < 1.0 - 1e-6)
        {
            if (r02 > -1.0 + 1e-6)
            {
                rx = Math.Atan2(-m[5], m[8]);
                rz = Math.Atan2(-m[1], m[0]);
            }
            else
            {
                rx = Math.Atan2(m[3], m[4]);
                rz = 0.0;
            }
        }
        else
        {
            rx = -Math.Atan2(m[3], m[4]);
            rz = 0.0;
        }
        return new Vector3(-(float)(rx * RadToDeg), -(float)(ry * RadToDeg), -(float)(rz * RadToDeg));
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
        if (keyGroup["Keys"] is List<object> raw)
        {
            foreach (var item in raw)
            {
                if (item is NifStruct k && k.Has("Time") && k.Has("Value"))
                    list.Add((k.Float("Time"), k.Float("Value")));
            }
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

    static double[] ReadMat3(NifStruct m) => new double[]
    {
        m.Float("m11"), m.Float("m12"), m.Float("m13"),
        m.Float("m21"), m.Float("m22"), m.Float("m23"),
        m.Float("m31"), m.Float("m32"), m.Float("m33"),
    };

    static double[] QuatToMat(Quat q)
    {
        double w = q.W, x = q.X, y = q.Y, z = q.Z;
        double xx = x * x, yy = y * y, zz = z * z;
        double xy = x * y, xz = x * z, yz = y * z;
        double wx = w * x, wy = w * y, wz = w * z;
        return new[]
        {
            1 - 2 * (yy + zz), 2 * (xy - wz), 2 * (xz + wy),
            2 * (xy + wz), 1 - 2 * (xx + zz), 2 * (yz - wx),
            2 * (xz - wy), 2 * (yz + wx), 1 - 2 * (xx + yy),
        };
    }
}
