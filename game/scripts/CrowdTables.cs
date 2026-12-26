using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;

namespace Ms2Godot;

/// <summary>
/// Moves the materials of the players in a crowd to the engine's shared table (<see cref="DrawTables"/>), and back when the crowd
/// is gone (<see cref="CrowdSwitch"/>). A material keeps its shader, values and every use the game makes of it; only the rendering
/// server draws it with the table form of that shader. Both forms draw the same picture, so the change is spread over many frames:
/// <see cref="MaterialsAFrame"/> materials each, and one body looked through. A table form is made when the first material asks
/// for it and used only when the engine has compiled it, on threads of its own (<see cref="Prepare"/>). Main thread.
/// </summary>
static class CrowdTables
{
    /// <summary>The seconds between two counts of the players in view.</summary>
    internal const double CountEvery = 0.25;
    const int MaterialsAFrame = 6;
    // a body is looked through again after this long: new clothes, a fade, another route of its animation bring other materials
    const ulong AgainMs = 2000;
    // a player stands on its origin; the middle of the body is what has to be in view
    static readonly Vector3 Middle = new(0, 75, 0);

    static readonly CrowdSwitch crowd = new();
    // the materials drawn from the table: which, and the shader each has in the game
    static readonly Dictionary<ulong, Shader> moved = new();
    static readonly Queue<ShaderMaterial> waiting = new();
    static readonly Dictionary<ulong, ulong> looked = new();
    static readonly List<Node3D> bodies = new();
    static readonly List<ulong> back = new();
    static int at;
    // the ids of freed materials are taken out when this many are kept
    static int pruneAt = 2048;

    /// <summary>For checks: false counts nobody, whatever is in view.</summary>
    internal static bool Counts = true;

    /// <summary>The materials in the table now, and those still to move, forms still to be made included (checks).</summary>
    internal static int Moved => moved.Count;
    internal static int Waiting => waiting.Count + back.Count + toMake.Count + (making == null ? 0 : 1);
    internal static bool Crowded => crowd.On;
    internal static bool HasPiece => piece.IsValid;
    internal static int Forms => ready.Count;
    internal static string Doing => $"step {(making == null ? -1 : step)}, {toMake.Count} forms to make, {waiting.Count} materials wait, {back.Count} to go back, {moved.Count} moved";

    /// <summary>The players of the field, <paramref name="seconds"/> after the last count.</summary>
    internal static void Count(List<Node3D> players, Camera3D camera, double seconds)
    {
        int seen = 0;
        if (camera != null && Counts) foreach (var p in players) if (camera.IsPositionInFrustum(p.GlobalPosition + Middle)) seen++;
        // a traced frame reads materials in its own way: nothing to gain there
        bool was = crowd.On, on = crowd.Step(PathTracer.Active ? 0 : seen, seconds);
        bodies.Clear();
        if (on) bodies.AddRange(players);
        if (moved.Count > pruneAt)
        {
            foreach (ulong id in moved.Keys.ToList()) if (!GodotObject.IsInstanceIdValid(id)) moved.Remove(id);
            pruneAt = 2 * Math.Max(1024, moved.Count);
        }
        if (on == was) return;
        waiting.Clear();
        looked.Clear();
        back.Clear();
        foreach (var w in toMake) asked.Remove((w.Own, w.Format));
        toMake.Clear();
        if (!on) back.AddRange(moved.Keys);
        GD.Print($"characters: {seen} players in view, {(on ? "drawn from the shared tables" : $"{back.Count} materials back to their own")}");
    }

    /// <summary>One frame's share of the change.</summary>
    internal static void Step()
    {
        if (crowd.On)
        {
            if (waiting.Count < MaterialsAFrame && NextBody() is { } body) Look(body);
            for (int i = 0; i < MaterialsAFrame && waiting.Count > 0; i++) Move(waiting.Dequeue());
        }
        if (making != null || toMake.Count > 0) Prepare();
        for (int i = 0; i < MaterialsAFrame && back.Count > 0; i++)
        {
            ulong id = back[^1];
            back.RemoveAt(back.Count - 1);
            Plain(id);
            moved.Remove(id);
        }
    }

    static void Plain(ulong id)
    {
        if (GodotObject.InstanceFromId(id) is ShaderMaterial m && m.Shader is { } own) RenderingServer.MaterialSetShader(m.GetRid(), own.GetRid());
    }

    /// <summary>For the picture check: every moved material to its own shader at once, or to the table form again.</summary>
    internal static void Show(bool tables)
    {
        foreach (var (id, own) in moved)
            if (!tables) Plain(id);
            else if (GodotObject.InstanceFromId(id) is ShaderMaterial m) RenderingServer.MaterialSetShader(m.GetRid(), tableOf[own].GetRid());
    }

    static Node3D NextBody()
    {
        ulong now = Time.GetTicksMsec();
        for (int i = 0; i < bodies.Count; i++)
        {
            at = (at + 1) % bodies.Count;
            var b = bodies[at];
            if (!GodotObject.IsInstanceValid(b)) continue;
            ulong id = b.GetInstanceId();
            if (looked.TryGetValue(id, out ulong last) && now - last < AgainMs) continue;
            looked[id] = now;
            return b;
        }
        return null;
    }

    static void Look(Node node)
    {
        if (node is MeshInstance3D { Mesh: ArrayMesh mesh } mi)
        {
            var over = mi.MaterialOverride;
            for (int i = 0, n = mesh.GetSurfaceCount(); i < n; i++) if ((over ?? mi.GetActiveMaterial(i)) is ShaderMaterial m) Wait(m, mi, mesh, i);
        }
        for (int i = 0, n = node.GetChildCount(); i < n; i++) Look(node.GetChild(i));
    }

    static void Wait(ShaderMaterial m, MeshInstance3D on, ArrayMesh mesh, int surface)
    {
        for (; m != null; m = m.NextPass as ShaderMaterial)
        {
            if (m.Shader is not { } own || !ModelBuilder.IsCharacterOrGlowShader(own) || moved.TryGetValue(m.GetInstanceId(), out var has) && has == own) continue;
            var key = (own, (ulong)mesh.SurfaceGetFormat(surface));
            if (ready.Contains(key)) waiting.Enqueue(m);
            else if (asked.Add(key)) toMake.Enqueue(new Wanted(own, key.Item2, on, mesh, surface));
        }
    }

    static void Move(ShaderMaterial m)
    {
        if (!GodotObject.IsInstanceValid(m) || m.Shader is not { } own || !tableOf.TryGetValue(own, out var table)) return;
        RenderingServer.MaterialSetShader(m.GetRid(), table.GetRid());
        moved[m.GetInstanceId()] = own;
    }

    // ---- the table forms ----

    sealed record Wanted(Shader Own, ulong Format, MeshInstance3D On, ArrayMesh Mesh, int Surface);

    // each shader form with its table form, kept for the process as the shaders are
    static readonly Dictionary<Shader, Shader> tableOf = new();
    // the pairs of shader form and vertex format the engine has everything compiled for, and those asked for
    static readonly HashSet<(Shader, ulong)> ready = new(), asked = new();
    static readonly Queue<Wanted> toMake = new();
    static Wanted making;
    static Task<Shader> form;
    static int step;
    // a hidden piece with the table form, as the engine compiles the pipelines of an instance when it comes in
    static Rid piece, look;

    /// <summary>
    /// One form at a time: its shader, made and compiled on worker threads, then a hidden piece of one of the meshes that ask
    /// for it, for the pipelines. A material moved before both are done would make the frame wait: up to seconds for a form this
    /// device never compiled, some 10 ms for one from the engine's caches.
    /// </summary>
    static void Prepare()
    {
        if (making == null)
        {
            making = toMake.Dequeue();
            step = 0;
            if (tableOf.ContainsKey(making.Own)) { Ask(); return; }
            string code = making.Own.Code;
            // read and translated where it is made: 10 to 20 ms, not on the main thread
            form = Task.Run(() => MakeForm(code));
            busy = -1;
            return;
        }
        if (form != null)
        {
            if (!form.IsCompleted || form.Result == null) return;
            tableOf[making.Own] = form.Result;
            form = null;
            Ask();
            return;
        }
        if (busy != 0) { if (busy > 0) Ask(); return; }
        if (step++ == 0 && GodotObject.IsInstanceValid(making.On) && making.On.IsInsideTree() && GodotObject.IsInstanceValid(making.Mesh))
        {
            look = RenderingServer.MaterialCreate();
            RenderingServer.MaterialSetShader(look, tableOf[making.Own].GetRid());
            piece = RenderingServer.InstanceCreate2(making.Mesh.GetRid(), making.On.GetWorld3D().Scenario);
            RenderingServer.InstanceSetVisible(piece, false);
            RenderingServer.InstanceSetSurfaceOverrideMaterial(piece, making.Surface, look);
            Ask();
            return;
        }
        // two answers in a row without a compile: the first may be from before the piece's
        if (step == 2 && piece.IsValid) { Ask(); return; }
        if (piece.IsValid) { RenderingServer.FreeRid(piece); RenderingServer.FreeRid(look); }
        // the piece's mesh went away: another one asks again
        else asked.Remove((making.Own, making.Format));
        if (piece.IsValid) ready.Add((making.Own, making.Format));
        piece = look = default;
        making = null;
        // all are made: the bodies that waited for them are looked through again
        if (toMake.Count == 0) looked.Clear();
    }

    /// <summary>The field is left or the game ends: the hidden piece goes with it, and its form is asked for again when a crowd
    /// needs it.</summary>
    internal static void Leave()
    {
        if (!piece.IsValid) return;
        RenderingServer.FreeRid(piece);
        RenderingServer.FreeRid(look);
        piece = look = default;
        asked.Remove((making.Own, making.Format));
        making = null;
    }

    // on a worker; none once the quit has closed the engine calls, which waits for one that is being made
    static Shader MakeForm(string code)
    {
        if (!EngineCalls.Enter()) return null;
        try { var s = new Shader { Code = DrawTables.TableCode(code) }; s.GetRid(); return s; }
        finally { EngineCalls.Leave(); }
    }

    // what the render thread answered: -1 not yet, else the compiles in flight (PathTracer.NotReady)
    static volatile int busy;
    static readonly Callable answer = Callable.From(() => { busy = PathTracer.NotReady() & (PathTracer.PipelineCompilation | PathTracer.ShaderCompilation); });

    // asked on the render thread, after what was sent to it: the main thread does not wait
    static void Ask()
    {
        busy = -1;
        RenderingServer.CallOnRenderThread(answer);
    }
}
