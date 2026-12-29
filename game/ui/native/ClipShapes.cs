using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The outlined pieces of a picture's playing clips as meshes: one for the pieces of a frame that follow each other in one colour from one page.
/// A clip is drawn with all its frames at once, and an outline drawn by itself is cut into triangles and gets buffers of its own on the render
/// thread every time: hundreds of them for one emoticon, given back when the next one opens. A mesh is made once, on a worker, and then only
/// named. Who draws with them holds them (<see cref="Hold"/>); of those nobody draws the last few stay.
/// </summary>
internal sealed class ClipShapes
{
    /// <summary>How many meshes nobody draws are kept: 16 emoticons, with about 180 each. That is 3 MB on the card and 9 MB in the engine.</summary>
    internal const int MaxIdle = 16 * 180;

    /// <summary>The pieces from <paramref name="From"/> on that <paramref name="Mesh"/> has.</summary>
    internal readonly record struct Group(int From, int Count, Rid Mesh);

    static readonly LinkedList<ClipShapes> idle = new();        // the longest unused first
    static int idleMeshes;
    static readonly HashSet<NativePicture> making = new();

    readonly NativePicture picture;
    readonly Dictionary<PictureQuad[], Group[]> groups = new(ReferenceEqualityComparer.Instance);
    int users;
    bool gone;

    /// <summary>How many meshes there are, and what lies in them.</summary>
    internal int Meshes { get; private set; }
    internal int Points { get; private set; }
    internal int Corners { get; private set; }

    /// <summary>For the checks: the meshes kept for nobody.</summary>
    internal static int Idle => idleMeshes;
    /// <summary>For the checks: outlines are drawn by themselves, as without meshes.</summary>
    internal static bool Off;

    ClipShapes(NativePicture picture) => this.picture = picture;

    /// <summary>The meshes of a picture, on any thread. Should it fail there are none, and the outlines are drawn by themselves. The quit
    /// waits for it, and once the quit has closed the engine calls none are made.</summary>
    internal static ClipShapes Of(NativePicture picture)
    {
        var shapes = new ClipShapes(picture);
        if (!EngineCalls.Enter()) return shapes;
        try
        {
            foreach (var loop in picture.Loops)
                foreach (var (_, _, quads) in loop.Runs)
                    if (!shapes.groups.ContainsKey(quads) && shapes.GroupsOf(quads) is { } found) shapes.groups[quads] = found;
            if (EngineCalls.Closed) shapes.Free();      // nobody takes them any more
        }
        catch (Exception e)
        {
            EngineCalls.Warn("outlines without meshes: " + e.Message);
            shapes.Free();
        }
        finally { EngineCalls.Leave(); }
        return shapes;
    }

    /// <summary>Has the meshes made for the next time its clips are drawn: for a picture that is there without a wait, which is drawn without them now.</summary>
    internal static async void MakeFor(NativePicture picture)
    {
        if (!making.Add(picture)) return;
        var shapes = await Task.Run(() => Of(picture));
        making.Remove(picture);
        shapes.Ready();
        if (!picture.Ready) shapes.LetGo();     // its art was closed in the meantime
    }

    /// <summary>Whether a piece can go into a mesh. A colour offset is packed into the colour of its canvas item, piece by piece.</summary>
    internal static bool Takes(in PictureQuad q) => q.Outline != null && !q.Tinted;

    Group[] GroupsOf(PictureQuad[] quads)
    {
        List<Group> found = null;
        List<Vector2> points = null, uvs = null;
        List<int> corners = null;
        for (int from = 0, next; from < quads.Length; from = next)
        {
            next = from + 1;
            if (!Takes(quads[from])) continue;
            while (next < quads.Length && Together(quads[from], quads[next])) next++;
            points ??= new();
            uvs ??= new();
            corners ??= new();
            points.Clear();
            uvs.Clear();
            corners.Clear();
            for (int i = from; i < next; i++)
            {
                int first = points.Count;
                foreach (int corner in Geometry2D.TriangulatePolygon(quads[i].Outline)) corners.Add(first + corner);
                points.AddRange(quads[i].Outline);
                if (quads[i].Uvs != null) uvs.AddRange(quads[i].Uvs);
            }
            if (corners.Count == 0) continue;
            (found ??= new()).Add(new Group(from, next - from, MeshOf(points, uvs, corners)));
            Meshes++;
            Points += points.Count;
            Corners += corners.Count;
        }
        return found?.ToArray();
    }

    static bool Together(in PictureQuad a, in PictureQuad b) =>
        Takes(b) && a.Mul == b.Mul && a.Add == b.Add && a.File == b.File && a.Tex == b.Tex && (a.Uvs == null) == (b.Uvs == null);

    static Rid MeshOf(List<Vector2> points, List<Vector2> uvs, List<int> corners)
    {
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points.ToArray();
        if (uvs.Count > 0) arrays[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = corners.ToArray();
        var mesh = RenderingServer.MeshCreate();
        RenderingServer.MeshAddSurfaceFromArrays(mesh, RenderingServer.PrimitiveType.Triangles, arrays, null, null, RenderingServer.ArrayFormat.FlagUse2DVertices);
        return mesh;
    }

    /// <summary>The meshes of the pieces of a frame, in their order; null when it has none.</summary>
    internal Group[] this[PictureQuad[] quads] => groups.GetValueOrDefault(quads);

    /// <summary>The meshes are ready to be drawn. On the main thread, as all that follows.</summary>
    internal void Ready()
    {
        picture.Shapes?.LetGo();
        picture.Shapes = this;
        Rest();
    }

    /// <summary>They are drawn from now on, until <see cref="Release"/>.</summary>
    internal ClipShapes Hold()
    {
        if (users++ == 0 && idle.Remove(this)) idleMeshes -= Meshes;
        return this;
    }

    internal void Release()
    {
        if (--users > 0) return;
        if (gone) Free();
        else Rest();
    }

    void Rest()
    {
        idle.AddLast(this);
        idleMeshes += Meshes;
        while (idleMeshes > MaxIdle && idle.First.Value != this) idle.First.Value.LetGo();
    }

    /// <summary>Its picture does without them from now on; what is drawn with them still is.</summary>
    internal void LetGo()
    {
        if (gone) return;
        gone = true;
        if (picture.Shapes == this) picture.Shapes = null;
        if (users > 0) return;
        if (idle.Remove(this)) idleMeshes -= Meshes;
        Free();
    }

    void Free()
    {
        foreach (var found in groups.Values) foreach (var g in found) RenderingServer.FreeRid(g.Mesh);
        groups.Clear();
        Meshes = 0;
    }
}
