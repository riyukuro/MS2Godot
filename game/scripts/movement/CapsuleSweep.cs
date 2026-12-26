using System.Runtime.InteropServices;
using Godot;

namespace Ms2Godot.Movement;

/// <summary>
/// The engine's exact sweep of a body's own capsule (the class MS2CapsuleSweep of our engine build): the first touch with the
/// boxes, triangles and capsules the body collides with, in closed form, from one query. Called through plain function
/// pointers: no Variant and nothing allocated. Main thread, outside the physics step. An engine without it (stock Godot) gets
/// <see cref="ManagedCapsuleSweep"/>, as does MS2_CAPSULE_SWEEP=managed.
/// </summary>
static unsafe class CapsuleSweep
{
    internal const int TouchMesh = 1, TouchTwoSided = 2, TouchFlat = 4;

    /// <summary>What was touched (the engine's MS2CapsuleSweep::Touch).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Touch
    {
        public ulong Collider;
        public double Distance;
        public Vector3 Normal, FaceNormal;
        public int Shape, Flags;
        public readonly bool Mesh => (Flags & TouchMesh) != 0;
        public readonly bool TwoSided => (Flags & TouchTwoSided) != 0;
        /// <summary>Flat on a box's side or a triangle's face, not on an edge or a corner.</summary>
        public readonly bool Flat => (Flags & TouchFlat) != 0;
    }

    /// <summary>What the sweeps cost, counted by the engine since its start.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Counters { public ulong Sweeps, Shapes, Triangles; }

    [StructLayout(LayoutKind.Sequential)]
    struct Api
    {
        public int Version, TouchSize;
        public delegate* unmanaged<ulong, ulong, CapsuleCast.V*, CapsuleCast.V*, double, Touch*, int> Sweep;
        public Counters* Counters;
    }

    const int ApiVersion = 1;
    static readonly StringName ClassName = "MS2CapsuleSweep", GetApi = "get_api";
    static readonly Api* api = Load();

    /// <summary>The engine's sweep is there and used.</summary>
    internal static bool There => api != null;
    internal static Counters Count => api != null ? *api->Counters : default;

    static Api* Load()
    {
        bool asked = TestHooks.Env(Hook.CAPSULE_SWEEP) == "managed";
        var a = asked || !ClassDB.ClassExists(ClassName) ? null : (Api*)(nint)ClassDB.ClassCallStatic(ClassName, GetApi).AsInt64();
        if (a == null)                                                          // no such class, or another physics server than Godot's own
        {
            GD.Print($"movement: characters are moved by the slower sweep in C# ({(asked ? "as asked for" : "this engine has no capsule sweep")})");
            return null;
        }
        if (a->Version == ApiVersion && a->TouchSize == sizeof(Touch)) return a;
        GD.PushWarning($"movement: the engine's capsule sweep is version {a->Version}, {a->TouchSize} bytes a touch; the game's {ApiVersion}, {sizeof(Touch)}. Characters are moved by the slower sweep in C#");
        return null;
    }

    /// <summary>The sweep of <paramref name="body"/>'s first shape from the body's place <paramref name="from"/>, along the unit
    /// vector <paramref name="dir"/> by <paramref name="length"/>: true with the first touch.</summary>
    internal static bool Run(Rid body, Rid ignore, CapsuleCast.V from, CapsuleCast.V dir, double length, out Touch touch)
    {
        fixed (Touch* t = &touch) return api->Sweep(body.Id, ignore.Id, &from, &dir, length, t) > 0;
    }
}
