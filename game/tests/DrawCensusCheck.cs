using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// What the main view and the sun's map draw, by node: the triangles of every mesh node whose bound meets the view, against those
/// of its copies (MultiMesh instances) that meet it themselves, and those of copies only some pixels high. Prints `census` lines
/// and quits. Opens field.tscn (args after `--`: --field XBLOCK --spawn x,y,z).
/// </summary>
public partial class DrawCensusCheck : Node
{
    int frames; double settle = 8;
    sealed record Row(string Name, string Mesh, long Copies, long Drawn, long InView, long Small, bool Shadow, bool Blend);

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        CallDeferred(MethodName.Move);
    }

    void Move()
    {
        var root = GetTree().Root;
        GetParent().RemoveChild(this);
        root.AddChild(this);
        GetTree().ChangeSceneToFile("res://field.tscn");
    }

    public override void _Process(double delta)
    {
        if (++frames > 60 * 300) { GD.Print("census FAIL: no field"); GetTree().Quit(2); return; }
        if (GetTree().CurrentScene is not Field f || !Field.LoadComplete) return;
        if ((settle -= delta) > 0) return;
        Census(f);
        GetTree().Quit(0);
    }

    readonly Dictionary<Mesh, long> tris = new();
    long Triangles(Mesh m)
    {
        if (tris.TryGetValue(m, out long n)) return n;
        for (int s = 0; s < m.GetSurfaceCount(); s++)
        {
            if (m is ArrayMesh a) { if (a.SurfaceGetPrimitiveType(s) == Mesh.PrimitiveType.Triangles) { int i = a.SurfaceGetArrayIndexLen(s); n += (i > 0 ? i : a.SurfaceGetArrayLen(s)) / 3; } }
            else n += m.GetFaces().Length / 3;
        }
        return tris[m] = n;
    }

    static bool Meets(Godot.Collections.Array<Plane> planes, Aabb box)
    {
        foreach (var p in planes)
        {
            var c = box.GetCenter(); var h = box.Size / 2;
            if (p.DistanceTo(c) > Math.Abs(p.Normal.X) * h.X + Math.Abs(p.Normal.Y) * h.Y + Math.Abs(p.Normal.Z) * h.Z) return false;
        }
        return true;
    }

    void Census(Field f)
    {
        var cam = GetViewport().GetCamera3D();
        var planes = cam.GetFrustum();
        float px = GetViewport().GetVisibleRect().Size.Y / (2f * Mathf.Tan(Mathf.DegToRad(cam.Fov) / 2));
        var rows = new List<Row>();
        void Walk(Node n)
        {
            if (n is GeometryInstance3D g && g.IsVisibleInTree() && (g.Layers & cam.CullMask) != 0) Add(g);
            foreach (var c in n.GetChildren()) Walk(c);
        }
        void Add(GeometryInstance3D g)
        {
            Mesh mesh = g is MeshInstance3D mi ? mi.Mesh : g is MultiMeshInstance3D mm ? mm.Multimesh?.Mesh : null;
            if (mesh == null || !Meets(planes, g.GlobalTransform * g.GetAabb())) return;
            long each = Triangles(mesh), inView = 0, small = 0, copies = 1;
            var own = mesh.GetAabb();
            void One(Transform3D xf)
            {
                var box = xf * own;
                if (!Meets(planes, box)) return;
                inView += each;
                float d = Math.Max(1, cam.GlobalPosition.DistanceTo(box.GetCenter()));
                if (box.Size.Length() * px / d < 24) small += each;
            }
            if (g is MultiMeshInstance3D m)
            {
                copies = m.Multimesh.VisibleInstanceCount < 0 ? m.Multimesh.InstanceCount : m.Multimesh.VisibleInstanceCount;
                for (int i = 0; i < copies; i++) One(g.GlobalTransform * m.Multimesh.GetInstanceTransform(i));
            }
            else One(g.GlobalTransform);
            var mat = g.MaterialOverride ?? mesh.SurfaceGetMaterial(0);
            bool blend = mat is ShaderMaterial { Shader: { } sh } && sh.Code.Contains("define BLEND");
            rows.Add(new Row(g.GetParent()?.Name + "/" + g.Name, System.IO.Path.GetFileName(mesh.ResourcePath) + mesh.ResourceName, copies, each * copies, inView, small,
                g.CastShadow != GeometryInstance3D.ShadowCastingSetting.Off, blend));
        }
        Walk(f);
        // a node that only casts is in the sun's map, not in the view
        foreach (var (label, some) in new[] { ("all", rows), ("opaque", rows.Where(r => !r.Blend).ToList()) })
            GD.Print($"census {label}: nodes {some.Count} copies {some.Sum(r => r.Copies)} triangles {some.Sum(r => r.Drawn)} of copies in view {some.Sum(r => r.InView)} small {some.Sum(r => r.Small)}");
        // the map's opaque meshes cut in other ways: every group of one mesh joined again, then split
        var cells = new Dictionary<(string, Mesh), List<Aabb>>();
        int fieldNodes = 0; long nowDrawn = 0, nowIn = 0; int nowView = 0;
        void Gather(Node n)
        {
            if (n is MultiMeshInstance3D { Multimesh: { Mesh: { } mesh } mm } g && System.Text.RegularExpressions.Regex.Match(g.Name, "^(.*)_c[0-9]+$") is { Success: true } hit)
            {
                fieldNodes++;
                if (!cells.TryGetValue((hit.Groups[1].Value, mesh), out var l)) cells[(hit.Groups[1].Value, mesh)] = l = new();
                var own = mesh.GetAabb();
                for (int i = 0; i < mm.InstanceCount; i++) l.Add(g.GlobalTransform * mm.GetInstanceTransform(i) * own);
                if (Meets(planes, g.GlobalTransform * g.GetAabb())) { nowView++; nowDrawn += Triangles(mesh) * mm.InstanceCount; }
            }
            foreach (var c in n.GetChildren()) Gather(c);
        }
        Gather(f);
        foreach (var ((_, mesh), l) in cells) nowIn += Triangles(mesh) * l.Count(b => Meets(planes, b));
        GD.Print($"census split now: nodes {fieldNodes} in view {nowView} triangles {nowDrawn} of copies in view {nowIn}");
        foreach (var (tri, wide) in new[] { (12000L, 0f), (6000L, 0f), (3000L, 0f), (1500L, 0f), (6000L, 3000f), (3000L, 3000f), (1500L, 3000f), (3000L, 2000f), (1500L, 2000f), (800L, 2000f), (1500L, 1500f), (800L, 1500f) })
        {
            int nodes = 0, view = 0; long drawn = 0;
            foreach (var ((_, mesh), l) in cells)
            {
                long each = Triangles(mesh);
                void Split(List<Aabb> some)
                {
                    var box = some[0]; foreach (var b in some) box = box.Merge(b);
                    float w = Math.Max(box.Size.X, Math.Max(box.Size.Y, box.Size.Z));
                    if (some.Count < 2 || each * some.Count < tri || (w < wide && each * some.Count < 12000))
                    {
                        nodes++;
                        if (Meets(planes, box)) { view++; drawn += each * some.Count; }
                        return;
                    }
                    var c = some.Select(b => b.GetCenter()).ToList();
                    float dx = c.Max(v => v.X) - c.Min(v => v.X), dy = c.Max(v => v.Y) - c.Min(v => v.Y), dz = c.Max(v => v.Z) - c.Min(v => v.Z);
                    var sorted = some.OrderBy(b => dx >= dy && dx >= dz ? b.GetCenter().X : dz >= dy ? b.GetCenter().Z : b.GetCenter().Y).ToList();
                    Split(sorted.GetRange(0, sorted.Count / 2)); Split(sorted.GetRange(sorted.Count / 2, sorted.Count - sorted.Count / 2));
                }
                Split(l);
            }
            GD.Print($"census split from {tri} triangles, wider than {wide}: nodes {nodes} in view {view} triangles {drawn}");
        }
        GD.Print($"census counted by the engine: {RenderingServer.ViewportGetRenderInfo(GetTree().Root.GetViewportRid(), RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.PrimitivesInFrame)}");
        foreach (var r in rows.OrderByDescending(r => r.Drawn).Take(40))
            GD.Print($"census {r.Drawn,7} in view {r.InView,7} small {r.Small,6} copies {r.Copies,4} {(r.Shadow ? "casts" : "     ")} {(r.Blend ? "blend" : "     ")} {r.Name} {r.Mesh}");
    }
}
