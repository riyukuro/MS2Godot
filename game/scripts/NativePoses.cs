using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using Godot;
using Ms2.Formats.Model;

namespace Ms2Godot;

/// <summary>
/// The engine's own player of the client's keyframe files (its ms2_pose module, class MS2PoseServer): it keeps a kf's keys as
/// they are in the file, evaluates every visible body's pose once a frame on the engine's worker threads and hands the poses to
/// the renderer as one texture, the one the skinning shader (ms2_bake_skin) reads. Nothing is sampled, baked or kept
/// between starts. The bodies' states (<see cref="State"/>) are plain memory both sides see, so a playing body costs no engine call.
/// Only an engine built with the module has it; <see cref="On"/> is false without, and the other routes draw.
/// </summary>
public static unsafe class NativePoses
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct BoneDesc { public int Parent, Driven; public fixed float P[3]; public fixed float Q[4]; public float S; public fixed float RestP[3]; public fixed float RestQ[4]; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct EntryDesc { public int Bone; public fixed float Q[4]; public fixed float P[3]; public float S; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct ClipInfo { public double Duration; public int Loop, Channels, Moving; public long Bytes; }
    /// <summary>A clip being played: at the clock it stands at phase + rate * (clock - start), in seconds of the clip.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Playing { public nint Clip; public double Phase, Start, Rate; public int Loop, Pad; }
    /// <summary>A body's state: written here, read by the pose tasks from the copy the engine takes before it draws.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct State
    {
        public nint Model;
        public Playing Cur, Prev;
        public double FadeStart, FadeLength, FreeStart;
        public fixed float Centre[3];
        public float Radius;
        public int Active, Column, Row, Reserved;
        /// <summary>The engine's (<see cref="Slot.Hold"/>): what the clips before left, under the playing one's keys.</summary>
        public nint Held;
    }
    /// <summary>A bone: rotation, position, uniform scale.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Pose
    {
        public Quaternion Q; public Vector3 T; public float S;
        public readonly Transform3D Transform => new(new Basis(Q).Scaled(new Vector3(S, S, S)), T);
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Core
    {
        public int Version, StateSize;
        public delegate* unmanaged<BoneDesc*, int, byte*, EntryDesc*, int, nint> ModelCreate;
        public delegate* unmanaged<nint, void> ModelFree;
        public delegate* unmanaged<nint, byte*, long, byte*, ClipInfo*, byte*, int, nint> ClipRead;
        public delegate* unmanaged<nint, byte*, long, NativeClips.Controller*, int, double, int, ClipInfo*, byte*, int, nint> ClipOwn;
        public delegate* unmanaged<nint, nint, void> ClipFill;
        public delegate* unmanaged<nint, nint, void> ClipFree;
        public delegate* unmanaged<State*, double, Pose*, void> PoseBones;
        public delegate* unmanaged<State*, double, int, Pose*, void> PoseBone;
        public delegate* unmanaged<nint, nint, double, Pose*, byte*, void> ClipLocals;
        public delegate* unmanaged<nint, nint, float*, int, int, float*, void> ClipBounds;
        public delegate* unmanaged<State*, double, float*, void> Palette;
        public delegate* unmanaged<State*, double, double, Pose*, void> Leave;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Server
    {
        public Core* Core;
        public State* States;
        public double* Clock;
        public nint Self;
        public delegate* unmanaged<nint, nint, float*, int*, int> SlotAdd;
        public delegate* unmanaged<nint, int, void> SlotFree;
        public delegate* unmanaged<nint, nint, void> ModelFree;
        public delegate* unmanaged<nint, int, Pose*, void> SlotHold;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BodyServer
    {
        public int Version, Block, Rows;
        public delegate* unmanaged<nint, nint, EntryDesc*, int, float*, int> SlotAdd;
    }

    const int CoreVersion = 3, BodyVersion = 1;
    static readonly StringName ClassName = "MS2PoseServer", GetApi = "get_api", GetBodyApi = "get_body_api", GetTexture = "get_texture", SetCamera = "set_camera", GetStats = "get_stats";
    static Server* server;
    static BodyServer* bodies;
    static bool looked;

    /// <summary>The route is asked for (<see cref="Settings.NativeNpcPoses"/>) and this engine has the module. First read on the
    /// main thread (it makes the engine's object); any thread may read it after.</summary>
    public static bool On => Settings.NativeNpcPoses && Load();

    static bool Load()
    {
        if (looked) return server != null;
        looked = true;
        if (!ClassDB.ClassExists(ClassName)) { GD.Print("npc animation: this engine build cannot play the client's keyframe files itself (no MS2PoseServer); the npcs move by skeletons"); return false; }
        // the poses are in a texture of the rendering device's: none on OpenGL (a headless run draws nothing and needs none)
        if (RenderingServer.GetRenderingDevice() == null && DisplayServer.GetName() != "headless") { GD.Print("npc animation: no rendering device; the npcs move by skeletons"); return false; }
        var s = (Server*)(nint)ClassDB.ClassCallStatic(ClassName, GetApi).AsInt64();
        if (s->Core->Version != CoreVersion || s->Core->StateSize != sizeof(State))
        {
            GD.PushWarning($"native poses: the engine's module is version {s->Core->Version}, state {s->Core->StateSize} bytes; the game's {CoreVersion}, {sizeof(State)}");
            return false;
        }
        Texture = ClassDB.ClassCallStatic(ClassName, GetTexture);
        server = s;
        if (ClassDB.ClassHasMethod(ClassName, GetBodyApi)) bodies = (BodyServer*)(nint)ClassDB.ClassCallStatic(ClassName, GetBodyApi).AsInt64();
        if (bodies != null && bodies->Version != BodyVersion) bodies = null;
        if (bodies == null) GD.Print("player animation: this engine build has no poses for bodies with worn parts; the other players move by skeletons");
        return true;
    }

    /// <summary>The engine poses bodies whose worn parts bring their own bones and binds (<see cref="Slot.Of(Model, ReadOnlySpan{EntryDesc})"/>).
    /// First read on the main thread, as <see cref="On"/>.</summary>
    public static bool Bodies => Load() && bodies != null;

    /// <summary>The rows a block of a model's own table (the shader's bake_block_rows): as high as the texture gets.</summary>
    internal const int RowsABlock = 16384;

    /// <summary>The shader's row width and rows a block for such a body (its bake_width and bake_block_rows).</summary>
    internal static int BodyBlock => bodies->Block;
    internal static int BodyRows => bodies->Rows;

    /// <summary>Where a table can start in such a body's row, at or after entry <paramref name="entry"/>.</summary>
    internal static int TableEnd(int entry) { int step = bodies->Block / 2; return (entry + step - 1) / step * step; }

    /// <summary>The texture every body's pose is in.</summary>
    internal static Variant Texture { get; private set; }

    /// <summary>What the last drawn frame did: bodies posed, bodies there, the pose tasks' time in microseconds over all threads,
    /// the texture's bytes, width and height (for logs and checks); empty when the route is off.</summary>
    public static double[] Stats() => server == null ? Array.Empty<double>() : ClassDB.ClassCallStatic(ClassName, GetStats).AsFloat64Array();

    // what finalizers left: an engine call belongs to the main thread
    static readonly ConcurrentQueue<Slot.Held> slots = new();
    static readonly ConcurrentQueue<Owned> models = new();

    /// <summary>The clock (<see cref="AnimClock.Set"/>, main thread): the time the frame's poses are taken at. What bodies and
    /// models nobody holds any more had in the engine is given back here.</summary>
    internal static void Clock(double now)
    {
        if (server == null) return;
        *server->Clock = now;
        while (slots.TryDequeue(out var s)) { server->SlotFree(server->Self, s.Index); s.Model.Users--; Let(s.Model); }
        while (models.TryDequeue(out var m)) { m.Dropped = true; Let(m); }
    }

    static void Let(Owned m)
    {
        if (!m.Dropped || m.Users > 0 || m.Pointer == 0) return;
        server->ModelFree(server->Self, m.Pointer);
        m.Pointer = 0;
    }

    static Camera3D camera;
    /// <summary>The camera the field is seen by: a body far outside its view is posed every fourth frame.</summary>
    public static void View(Camera3D c)
    {
        if (ReferenceEquals(c, camera) || server == null) return;
        camera = c;
        ClassDB.ClassCallStatic(ClassName, SetCamera, c);
    }

    /// <summary>A model in the engine and how many bodies play it; freed once nobody holds it and no body is left.</summary>
    internal sealed class Owned { public nint Pointer; public int Bones, Users; public bool Dropped; }

    /// <summary>A body's place in the pose texture and its state. It goes back to the engine when nothing holds it any more.</summary>
    internal sealed class Slot
    {
        internal readonly record struct Held(int Index, Owned Model);
        readonly Held held;
        public readonly State* At;
        /// <summary>The value the shader's clip state takes for it: its row, for good.</summary>
        public readonly float Code;

        Slot(Held h, float code) { held = h; Code = code; At = server->States + h.Index; }
        ~Slot() => slots.Enqueue(held);

        /// <summary>Gives the place back at the next clock instead of when the collector runs; the caller lets go of this slot and
        /// never writes <see cref="At"/> again: another body may have it.</summary>
        public void Return()
        {
            At->Active = 0;
            gone = true;
            GC.SuppressFinalize(this);
            slots.Enqueue(held);
        }

        bool gone;

        /// <summary>The alpha sort bound of a mesh drawn from this place (<see cref="NativeSort.SlotBones"/>): the spheres of the
        /// model's <paramref name="bones"/>, moved and merged with every pose the engine makes.</summary>
        public void Sort(Rid instance, ReadOnlySpan<int> bones, ReadOnlySpan<float> spheres, in Transform3D frame)
        {
            if (!gone) NativeSort.SlotBones(server->Self, held.Index, instance, bones, spheres, frame);
        }

        /// <summary>The mesh is not drawn from this place any more, or not sorted.</summary>
        public void Unsort(Rid instance)
        {
            if (gone) NativeSort.Clear(instance);
            else NativeSort.SlotClear(server->Self, held.Index, instance);
        }

        /// <summary>
        /// Another clip takes over at <paramref name="now"/> while the playing one goes on for <paramref name="seconds"/> of its own
        /// time (its fade): a part (a bone's turn, place or size) the new one has no keys for stays where these clips leave it, as
        /// the client writes only what a sequence keys (NiMultiTargetPoseHandler::Update, NiMultiTargetPoseHandler.cpp:184-300).
        /// Before the state is given the new clip.
        /// </summary>
        public void Hold(double now, double seconds) => Hold(Left(now, seconds, ref leaving));
        static Pose[] leaving;

        /// <summary>The parts no clip keys from here on stand as in <paramref name="poses"/> (<see cref="Left"/>).</summary>
        public void Hold(Pose[] poses)
        {
            fixed (Pose* p = poses) server->SlotHold(server->Self, held.Index, p);
        }

        /// <summary>Every bone in its parent as the state leaves it at <paramref name="now"/> (<see cref="Hold(double, double)"/>).</summary>
        public Pose[] Left(double now, double seconds, ref Pose[] into)
        {
            if (into == null || into.Length < held.Model.Bones) into = new Pose[held.Model.Bones];
            fixed (Pose* p = into) server->Core->Leave(At, now, seconds, p);
            return into;
        }

        /// <summary>The value of a mesh whose table starts at entry <paramref name="entry"/> of the body's (<see cref="TableEnd"/>).</summary>
        public float CodeAt(int entry) => Code + entry / (bodies->Block / 2) * bodies->Rows * 4;

        /// <summary>A place for a body of <paramref name="m"/> with the tables <paramref name="entries"/> of what it wears, one after
        /// another, in place of the model's own (main thread); null when the engine has none left.</summary>
        public static Slot Of(Model m, ReadOnlySpan<EntryDesc> entries)
        {
            float code; int at;
            fixed (EntryDesc* e = entries) at = bodies->SlotAdd(server->Self, m.Own.Pointer, e, entries.Length, &code);
            if (at < 0) return null;
            m.Own.Users++;
            GC.KeepAlive(m);
            return new Slot(new Held(at, m.Own), code);
        }

        /// <summary>A place for a body of <paramref name="m"/> (main thread); null when the engine has none left.</summary>
        public static Slot Of(Model m)
        {
            float code; int width;
            int at = server->SlotAdd(server->Self, m.Own.Pointer, &code, &width);
            if (at < 0) return null;
            m.Own.Users++;
            GC.KeepAlive(m);
            return new Slot(new Held(at, m.Own), code);
        }
    }

    /// <summary>The texels a palette of <paramref name="entries"/> entries takes in the texture (as the engine rounds them).</summary>
    internal static int RowWidth(int entries) => Math.Max(16, entries * 2 + 15 & ~15);

    /// <summary>A model's bones, palette and clips in the engine. A worker thread may make it and read its clips.</summary>
    internal sealed class Model
    {
        public readonly Owned Own = new();

        public Model(BoneDesc[] desc, byte[] names, EntryDesc[] entries)
        {
            Own.Bones = desc.Length;
            fixed (BoneDesc* b = desc) fixed (byte* n = names) fixed (EntryDesc* e = entries)
                Own.Pointer = server->Core->ModelCreate(b, desc.Length, n, e, entries.Length);
        }
        ~Model() => models.Enqueue(Own);

        /// <summary>The sequence <paramref name="name"/> of a kf file as the engine reads it; 0 when it cannot, with why.</summary>
        public nint Read(byte[] kf, string name, out ClipInfo info, out string why)
        {
            var err = stackalloc byte[160];
            err[0] = 0;
            nint c;
            fixed (byte* p = kf) fixed (byte* n = Encoding.Latin1.GetBytes((name ?? "") + "\0")) fixed (ClipInfo* i = &info)
                c = server->Core->ClipRead(Own.Pointer, p, kf.Length, n, i, err, 160);
            GC.KeepAlive(this);   // collected during the call, the model could be freed under it
            why = c == 0 ? Marshal.PtrToStringUTF8((nint)err) : null;
            return c;
        }

        /// <summary>A body none of whose clips so far has keys for a part has it as the first frame of this clip.</summary>
        public void Fill(nint clip) { server->Core->ClipFill(Own.Pointer, clip); GC.KeepAlive(this); }

        /// <summary>The nif's own <paramref name="controllers"/> as the clip that plays beside every sequence, of <paramref name="duration"/>
        /// seconds; false when the engine cannot read them, with why.</summary>
        public bool Free(byte[] nif, ReadOnlySpan<NativeClips.Controller> controllers, double duration, int loop, out string why)
        {
            var err = stackalloc byte[160];
            err[0] = 0;
            ClipInfo info;
            nint c;
            fixed (byte* p = nif) fixed (NativeClips.Controller* l = controllers)
                c = server->Core->ClipOwn(Own.Pointer, p, nif.Length, l, controllers.Length, duration, loop, &info, err, 160);
            if (c != 0) server->Core->ClipFree(Own.Pointer, c);
            GC.KeepAlive(this);
            why = c == 0 ? Marshal.PtrToStringUTF8((nint)err) : null;
            return c != 0;
        }

        /// <summary>The box the entries' boxes stay in over the clip.</summary>
        public Aabb Bounds(nint clip, float[] boxes, int samples)
        {
            var o = stackalloc float[6];
            fixed (float* b = boxes) server->Core->ClipBounds(Own.Pointer, clip, b, boxes.Length / 6, samples, o);
            GC.KeepAlive(this);
            if (o[0] > o[3]) return default;
            var lo = new Vector3(o[0], o[1], o[2]);
            return new Aabb(lo, new Vector3(o[3], o[4], o[5]) - lo);
        }
    }

    internal static void Bones(State* s, double now, Pose[] into) { fixed (Pose* p = into) server->Core->PoseBones(s, now, p); }
    /// <summary>The palette as the shader reads it, 8 floats an entry (for the checks).</summary>
    internal static void PaletteOf(State* s, double now, float[] into) { fixed (float* p = into) server->Core->Palette(s, now, p); }
    internal static Pose Bone(State* s, double now, int bone) { Pose p; server->Core->PoseBone(s, now, bone, &p); return p; }
}
