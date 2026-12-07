using Godot;
using Ms2.Net.Packets;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless probe (res://tests/skin_color_reuse.tscn): verifies <see cref="EquipApplier.SetColors"/> duplicates a shared
/// skin ShaderMaterial once onto surface override 0 and mutates that override in place on repeated re-tints without
/// allocating new ShaderMaterial objects.
/// </summary>
public partial class SkinColorReuseCheck : Node
{
    public override void _Ready()
    {
        var shader = new Shader
        {
            Code = "shader_type spatial;\nuniform bool skin = false;\nuniform vec3 color0 = vec3(0.0);\nuniform vec3 color1 = vec3(0.0);\nvoid fragment() { ALBEDO = color0 + color1; }\n",
        };
        var shared = new ShaderMaterial { Shader = shader };
        shared.SetShaderParameter(ShaderParam.Skin, true);
        shared.SetShaderParameter(ShaderParam.Color0, new Vector3(0.1f, 0.2f, 0.3f));

        var mesh = new BoxMesh();
        mesh.SurfaceSetMaterial(0, shared);
        var mi = new MeshInstance3D { Mesh = mesh };
        AddChild(mi);

        EquipApplier.SetColors(mi, true, new Rgba(10, 20, 30, 255), new Rgba(40, 50, 60, 255), null);
        var first = mi.GetSurfaceOverrideMaterial(0) as ShaderMaterial;
        bool ok = first != null && !ReferenceEquals(first, shared);
        double objsBefore = Performance.GetMonitor(Performance.Monitor.ObjectCount);
        for (int i = 0; i < 20; i++)
            EquipApplier.SetColors(mi, true, new Rgba((byte)(10 + i), (byte)(20 + i), (byte)(30 + i), 255), new Rgba(1, 2, 3, 255), null);
        double objsAfter = Performance.GetMonitor(Performance.Monitor.ObjectCount);
        var last = mi.GetSurfaceOverrideMaterial(0) as ShaderMaterial;
        bool reused = ReferenceEquals(first, last) && first != null && first.GetInstanceId() == last.GetInstanceId();
        var sharedC0 = shared.GetShaderParameter(ShaderParam.Color0).AsVector3();
        var lastC0 = last?.GetShaderParameter(ShaderParam.Color0).AsVector3() ?? Vector3.Zero;
        bool sharedUntouched = sharedC0.IsEqualApprox(new Vector3(0.1f, 0.2f, 0.3f));
        bool updated = lastC0.IsEqualApprox(new Vector3(49 / 255f, 39 / 255f, 29 / 255f));
        double delta = objsAfter - objsBefore;
        bool pass = ok && reused && sharedUntouched && updated && delta <= 0;
        GD.Print($"skin color reuse: {(pass ? "ok" : "FAIL")} (firstCopy={ok}, reused={reused}, sharedUntouched={sharedUntouched}, updated={updated}, objDelta={delta})");
        GetTree().Quit(pass ? 0 : 1);
    }
}
