using System;
using System.Runtime.InteropServices;
using Godot;

namespace Ms2Godot;

/// <summary>
/// The engine's own alpha sort key (its ms2_pose module, MS2PoseServer.get_sort_api). The client sorts its alpha list on
/// WorldBound.Center . dir - WorldBound.Radius (<see cref="AlphaSort"/>); an instance given its bound here once is sorted on that
/// by the renderer itself, taken from the transform and the bone poses it draws the instance with, whatever camera looks at
/// it. SortingOffset then only holds what goes on top of the key. An instance that was given none keeps Godot's order, and so
/// does every one with an engine that has no such key (<see cref="On"/> is false).
/// </summary>
internal static unsafe class NativeSort
{
    [StructLayout(LayoutKind.Sequential)]
    struct Api
    {
        public int Version, Pad;
        public delegate* unmanaged<ulong, int, float*, float, void> Sphere;
        public delegate* unmanaged<ulong, int*, float*, int, float*, void> Bones;
        public delegate* unmanaged<nint, int, ulong, int*, float*, int, float*, void> SlotBones;
        public delegate* unmanaged<nint, int, ulong, void> SlotClear;
        public delegate* unmanaged<ulong*, int, float*, void> Read;
    }

    const int ApiVersion = 1;
    static readonly StringName ClassName = "MS2PoseServer", GetApi = "get_sort_api";
    static Api* api;
    static bool looked;

    /// <summary>The engine has the key. First read on the main thread; any thread may read it after.</summary>
    public static bool On => looked ? api != null : Load();

    static bool Load()
    {
        looked = true;
#if MS2_TESTHOOKS
        if (System.Environment.GetEnvironmentVariable("MS2_SORT_GODOT") == "1") return false;
#endif
        if (!ClassDB.ClassExists(ClassName) || !ClassDB.ClassHasMethod(ClassName, GetApi))
        {
            GD.Print("alpha sort: this engine build has no sort key of the client's");
            return false;
        }
        var a = (Api*)(nint)ClassDB.ClassCallStatic(ClassName, GetApi).AsInt64();
        if (a->Version != ApiVersion)
        {
            GD.PushWarning($"alpha sort: the engine's sort key is version {a->Version}, the game's {ApiVersion}");
            return false;
        }
        api = a;
        return true;
    }

    /// <summary>The instance's bound, in its own space: sorted on it from the next frame on, wherever the instance goes.</summary>
    public static void Sphere(Rid instance, Vector3 center, float radius) => api->Sphere(instance.Id, 1, (float*)&center, radius);

    /// <summary>Back to Godot's own order.</summary>
    public static void Clear(Rid instance)
    {
        Vector3 none = default;
        api->Sphere(instance.Id, 0, (float*)&none, 0f);
    }

    /// <summary>
    /// The bound of a skinned instance whose bones each bring a sphere: at every pose the spheres go with their bones and are
    /// merged in this order (NiBound::Merge). <paramref name="binds"/>: the skin's bind of each; <paramref name="spheres"/>:
    /// <see cref="BindSphere"/> of each; <paramref name="frame"/>: from the skeleton's space to the instance's.
    /// </summary>
    public static void Bones(Rid instance, ReadOnlySpan<int> binds, ReadOnlySpan<float> spheres, in Transform3D frame)
    {
        var f = stackalloc float[12];
        Put(frame, f);
        fixed (int* b = binds) fixed (float* s = spheres) api->Bones(instance.Id, b, s, binds.Length, f);
    }

    /// <summary>The same for an instance drawn from place <paramref name="slot"/> of the engine's poses
    /// (<see cref="NativePoses.Slot.Sort"/>): <paramref name="bones"/> are the model's, the spheres 4 floats each in the bone's space.</summary>
    public static void SlotBones(nint server, int slot, Rid instance, ReadOnlySpan<int> bones, ReadOnlySpan<float> spheres, in Transform3D frame)
    {
        var f = stackalloc float[12];
        Put(frame, f);
        fixed (int* b = bones) fixed (float* s = spheres) api->SlotBones(server, slot, instance.Id, b, s, bones.Length, f);
    }

    public static void SlotClear(nint server, int slot, Rid instance) => api->SlotClear(server, slot, instance.Id);

    /// <summary>The floats <see cref="Bones"/> takes for one bone.</summary>
    public const int BindFloats = 8;

    /// <summary>A bone's sphere as <see cref="Bones"/> takes it. The renderer has a skin's bones as pose times bind, so the sphere
    /// (in the bone's space) and the axis its scale is read on go through the bind's inverse once here.</summary>
    public static void BindSphere(in Transform3D bind, Vector3 center, float radius, Span<float> into)
    {
        var inv = bind.AffineInverse();
        var c = inv * center;
        var x = inv.Basis.X;
        into[0] = c.X; into[1] = c.Y; into[2] = c.Z;
        into[3] = x.X; into[4] = x.Y; into[5] = x.Z;
        into[6] = radius;
        into[7] = bind.Basis.Determinant() < 0f ? -1f : 1f;
    }

    static void Put(in Transform3D t, float* f)
    {
        Vector3 x = t.Basis.X, y = t.Basis.Y, z = t.Basis.Z, o = t.Origin;
        f[0] = x.X; f[1] = x.Y; f[2] = x.Z; f[3] = y.X; f[4] = y.Y; f[5] = y.Z;
        f[6] = z.X; f[7] = z.Y; f[8] = z.Z; f[9] = o.X; f[10] = o.Y; f[11] = o.Z;
    }

    /// <summary>What <see cref="Read"/> gives of one instance.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Given
    {
        public float Has;
        public Vector3 Center;
        public float Radius, Offset;
        /// <summary>The depth the renderer sorts the instance on for this camera.</summary>
        public readonly float Key(Vector3 eye, Vector3 forward) => (Center - eye).Dot(forward) - Radius - Offset;
    }

    /// <summary>The bounds in world space the engine has for the instances now (checks only: it waits for the render thread).</summary>
    public static void Read(ReadOnlySpan<ulong> instances, Span<Given> into)
    {
        if (instances.Length == 0) return;
        fixed (ulong* i = instances) fixed (Given* g = into) api->Read(i, instances.Length, (float*)g);
    }

#if MS2_TESTHOOKS
    /// <summary>MS2_SORT_COMPARE=1: the game's own key is still made beside the engine's and both are compared (<see cref="SortCompare"/>).</summary>
    public static readonly bool Comparing = System.Environment.GetEnvironmentVariable("MS2_SORT_COMPARE") == "1";
#else
    public const bool Comparing = false;
#endif
    /// <summary>The game makes the keys itself: the engine has none, or both are compared.</summary>
    public static bool Old => Comparing || !On;
}
