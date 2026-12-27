using Godot;

namespace Ms2Godot;

/// <summary>
/// Keeps the engine's sort of the transparent draws inside its list. Godot sorts them by priority, then by distance
/// (SortByReverseDepthAndPriority, render_forward_clustered.h) with SortArray, whose last pass (unguarded_linear_insert) has no
/// lower limit: it relies on some element not comparing greater. One draw whose distance is not a number (a transform, a box or a
/// sorting offset with a NaN in it) breaks that, and an export then reads in front of the list and dies with a segmentation
/// fault, in about one sort of a thousand (GitHub issue #249; the editor's engine prints "bad comparison function" there).
/// <para>So each 3D world gets one draw of the lowest priority, which no camera leaves out and which draws nothing: a triangle
/// without area. Priorities are whole numbers, so it compares right with every draw, a broken one included, ends up first in the
/// list and stops the pass there. One instance per world, nothing per frame. No other material may use priority -128.</para>
/// <para>An engine with patch 0050 gives such a draw a distance before it sorts, whatever the number came from (the draw's own sort
/// bound, NativeSort, included), so its sort is a strict order by itself and the worlds get no guard there.</para>
/// </summary>
public partial class AlphaSortGuard : Node
{
    public const int Priority = (int)Material.RenderPriorityMin;

    ArrayMesh mesh;
    StandardMaterial3D material;
    Rid instance;

    /// <summary>The engine's sort holds by itself (patch 0050, docs/render-thread.md bug 12).</summary>
    public static readonly bool EngineHolds = OS.HasFeature("finite_sort_keys");

    /// <summary>Guards the 3D world <paramref name="at"/> is in (the main window's, or a sub viewport's own), where the engine needs it.</summary>
    public static void Attach(Node at)
    {
        if (!EngineHolds) at.AddChild(new AlphaSortGuard { Name = nameof(AlphaSortGuard) });
    }

    public override void _EnterTree()
    {
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new Vector3[3];   // one point three times
        mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = Colors.Transparent,
            RenderPriority = Priority,
        };
        instance = RenderingServer.InstanceCreate2(mesh.GetRid(), GetViewport().FindWorld3D().Scenario);
        RenderingServer.InstanceSetSurfaceOverrideMaterial(instance, 0, material.GetRid());
        RenderingServer.InstanceGeometrySetCastShadowsSetting(instance, RenderingServer.ShadowCastingSetting.Off);
        RenderingServer.InstanceSetCustomAabb(instance, new Aabb(-Vector3.One, 2f * Vector3.One));   // an instance without a size is never drawn
        RenderingServer.InstanceSetIgnoreCulling(instance, true);   // every camera, whatever it looks at and whatever its layers
    }

    public override void _ExitTree()
    {
        if (instance.IsValid) RenderingServer.FreeRid(instance);
        instance = default;
        mesh?.Dispose();
        material?.Dispose();
        mesh = null;
        material = null;
    }
}
