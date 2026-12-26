using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/instance_block.tscn, needs a real renderer; no game data) of the renderer's table of per-instance shader
/// values (engine patch 0101): it starts small and grows, whatever the number of instances.
/// 1) values set for a name no material declares take no room;
/// 2) 20000 instances, each with a colour of its own as an <c>instance uniform</c>, and every one drawn in its colour;
///    half of them given another material that declares more values, in another order: their colours stay;
/// 3) all freed and made again: the colours are right and the buffers did not grow again;
/// 4) what else reads the table (a global shader value in a sky, a particle's process, fog and a canvas item, and a canvas
///    item's own instance value) is right before the table grows and after it.
/// With --rendering-method mobile and gl_compatibility too, without the fog. Any error the engine reports fails the check. Quits with 0 when every check holds, else 1.
/// </summary>
public partial class InstanceBlockCheck : Node
{
    const int Across = 160, Down = 125, Cell = 4, Count = Across * Down;
    const string One = "shader_type spatial;\nrender_mode unshaded, shadows_disabled;\ninstance uniform vec4 tint : source_color;\nvoid fragment() { ALBEDO = tint.rgb; }\n";
    // eleven more values, the colour last
    const string Many = "shader_type spatial;\nrender_mode unshaded, shadows_disabled;\n"
        + "instance uniform vec4 a0; instance uniform vec4 a1; instance uniform vec4 a2; instance uniform vec4 a3; instance uniform vec4 a4; instance uniform vec4 a5;\n"
        + "instance uniform vec4 a6; instance uniform vec4 a7; instance uniform vec4 a8; instance uniform vec4 a9; instance uniform vec4 a10;\n"
        + "instance uniform vec4 tint : source_color;\n"
        + "void fragment() { ALBEDO = tint.rgb + (a0 + a1 + a2 + a3 + a4 + a5 + a6 + a7 + a8 + a9 + a10).rgb; }\n";
    const string Global = "ms2_instance_block_check";

    sealed partial class Errors : Logger
    {
        readonly List<string> lines = new();
        public override void _LogError(string function, string file, int line, string code, string rationale, bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
        {
            lock (lines) lines.Add($"{(string.IsNullOrEmpty(rationale) ? code : rationale)} ({file}:{line})");
        }
        public List<string> Take() { lock (lines) { var l = new List<string>(lines); lines.Clear(); return l; } }
    }

    readonly Errors errors = new();
    readonly List<Rid> instances = new();
    readonly bool fogged = RenderingServer.GetCurrentRenderingMethod() == "forward_plus";   // the only one with volumetric fog
    readonly bool gl = RenderingServer.GetCurrentRenderingMethod() == "gl_compatibility";
    int fails;
    SubViewport grid, others, foggy;
    QuadMesh quad;
    ShaderMaterial one, many;
    ShaderMaterial own;

    void Expect(bool ok, string what)
    {
        if (!ok) fails++;
        GD.Print($"instance block: {(ok ? "OK" : "FAIL")} {what}");
    }

    void NoErrors(string when)
    {
        var l = errors.Take();
        Expect(l.Count == 0, $"{when}: {l.Count} engine errors{(l.Count > 0 ? ", the first: " + l[0] : "")}");
    }

    async Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    static ulong Buffers() => RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.BufferMemUsed);

    public override async void _Ready()
    {
        OS.AddLogger(errors);
        try { await Run(); }
        catch (Exception ex) { fails++; GD.PrintErr("instance block: " + ex); }
        OS.RemoveLogger(errors);
        GD.Print(fails == 0 ? "instance block: PASS" : $"instance block: FAIL ({fails})");
        GetTree().Quit(fails == 0 ? 0 : 1);
    }

    async Task Run()
    {
        await Frames(3);
        GD.Print($"instance block: buffers at the start {Buffers()} B");
        RenderingServer.GlobalShaderParameterAdd(Global, RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(1, 0, 0, 1));
        MakeOthers();
        if (fogged) MakeFog();
        await Frames(40);
        Others(0, "before the table grows");
        NoErrors("before the table grows");

        quad = new QuadMesh { Size = new Vector2(Cell, Cell) };
        one = new ShaderMaterial { Shader = new Shader { Code = One } };
        many = new ShaderMaterial { Shader = new Shader { Code = Many } };
        grid = View(new Vector2I(Across * Cell, Down * Cell), new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black }, true);
        // a material that declares no value of an instance's own
        var plain = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        for (int i = 0; i < Count; i++) Make(plain, i, 0);
        await Frames(4);
        ulong empty = Buffers();
        foreach (var rid in instances) RenderingServer.InstanceGeometrySetShaderParameter(rid, "nobody_declares_it", 1f);
        await Frames(4);
        Expect(Buffers() <= empty, $"values no material declares take no room: {empty} -> {Buffers()} B");
        NoErrors("values no material declares");
        Clear();

        Fill(0);
        await Frames(4);
        ulong full = Buffers();
        GD.Print($"instance block: buffers with {Count} instances {full} B, {(long)full - (long)empty} B more");
        Colours(0, $"{Count} instances in their own colours");
        RenderingServer.GlobalShaderParameterSet(Global, new Vector4(0, 1, 0, 1));
        own.SetShaderParameter("unused", 1f);
        await Frames(40);
        Others(1, "after the table grew");
        NoErrors("after the table grew");

        for (int i = 0; i < Count; i += 2) RenderingServer.InstanceGeometrySetMaterialOverride(instances[i], many.GetRid());
        await Frames(4);
        Colours(0, "colours after half of them took a material with more values");
        for (int i = 0; i < Count; i += 2) RenderingServer.InstanceGeometrySetShaderParameter(instances[i], "tint", ColourOf(i, 7));
        for (int i = 1; i < Count; i += 2) RenderingServer.InstanceGeometrySetShaderParameter(instances[i], "tint", ColourOf(i, 7));
        await Frames(4);
        Colours(7, "and after every colour was set again");
        NoErrors("materials with more values");

        full = Buffers();
        for (int round = 1; round <= 3; round++)
        {
            Clear();
            Fill(round);
            for (int i = 0; i < Count; i += 2) RenderingServer.InstanceGeometrySetMaterialOverride(instances[i], many.GetRid());
            await Frames(4);
            Colours(round, $"freed and made again, round {round}");
        }
        ulong again = Buffers();
        Expect(again <= full, $"three rounds of the same instances take no more: {full} -> {again} B");
        NoErrors("freed and made again");

        Others(1, "at the end");
        NoErrors("at the end");
        Clear();
        await Holes();
        if (System.Environment.GetEnvironmentVariable("MS2_BLOCK_END") == "1") await End();
    }

    /// <summary>The longest of the next frames, ms: the values get their room in the first of them.</summary>
    async Task<double> Longest()
    {
        double worst = 0;
        for (int i = 0; i < 4; i++)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            await Frames(1);
            RenderingServer.ForceSync();
            worst = Math.Max(worst, clock.Elapsed.TotalMilliseconds);
        }
        return worst;
    }

    /// <summary>Half of the instances freed, every second one, and as many made that need more room than one hole has: each
    /// finds its place without a search through all that is in use.</summary>
    async Task Holes()
    {
        await Frames(4);
        for (int i = 0; i < Count; i += 2) Make(many, i, 1);
        double plain = await Longest();
        Clear();
        await Frames(4);
        Fill(1);
        await Frames(4);
        for (int i = 0; i < Count; i += 2) RenderingServer.FreeRid(instances[i]);
        var left = new List<Rid>();
        for (int i = 1; i < Count; i += 2) left.Add(instances[i]);
        instances.Clear();
        instances.AddRange(left);
        await Frames(4);
        for (int i = 0; i < Count; i += 2) Make(many, i, 1);
        double holes = await Longest();
        // The Compatibility renderer keeps the engine's own table and its search from the start: the time is told, not judged.
        Expect(gl || holes < plain * 2 + 40, $"{Count / 2} larger blocks beside {Count / 2} holes: the longest frame {holes:0.0} ms, {plain:0.0} ms in an empty table");
        Colours(1, "and their colours");
        NoErrors("holes");
        Clear();
    }

    /// <summary>MS2_BLOCK_END=1, about 2 GB: more instances than the largest table holds. One line says so, the ones that have
    /// room keep their colours, and there is room again once they are freed.</summary>
    async Task End()
    {
        const int most = (1 << 23) / 16;
        string all = "shader_type spatial;\nrender_mode unshaded, shadows_disabled;\n";
        for (int i = 0; i < 15; i++) all += $"instance uniform vec4 a{i};\n";
        var sixteen = new ShaderMaterial { Shader = new Shader { Code = all + "instance uniform vec4 tint : source_color;\nvoid fragment() { ALBEDO = tint.rgb + a0.rgb + a14.rgb; }\n" } };
        for (int i = 0; i < Count; i++) Make(sixteen, i, 2);
        await Frames(2);
        var scenario = grid.FindWorld3D().Scenario;
        for (int i = Count; i < most + 3000; i++)
        {
            var rid = RenderingServer.InstanceCreate2(quad.GetRid(), scenario);
            RenderingServer.InstanceSetTransform(rid, new Transform3D(Basis.Identity, new Vector3(5000, 5000, 0)));
            RenderingServer.InstanceGeometrySetMaterialOverride(rid, sixteen.GetRid());
            instances.Add(rid);
            if (i % 20000 == 0) await Frames(1);
        }
        await Frames(4);
        var said = errors.Take();
        Expect(said.Count == 1, $"{instances.Count} instances of 16 values, room for {most}: {said.Count} lines{(said.Count > 0 ? ", the first: " + said[0] : "")}; buffers {Buffers()} B");
        Colours(2, "the ones with room in their own colours");
        for (int i = most; i < instances.Count; i++) RenderingServer.InstanceGeometrySetShaderParameter(instances[i], "tint", Colors.Red);
        await Frames(3);
        NoErrors("values set for the ones without room");
        Clear();
        await Frames(3);
        Fill(3);
        await Frames(4);
        Colours(3, "and after all were freed, new ones");
        NoErrors("after the end");
        Clear();
    }

    SubViewport View(Vector2I size, Godot.Environment env, bool flat)
    {
        var v = new SubViewport { Size = size, OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        v.AddChild(new WorldEnvironment { Environment = env });
        var cam = new Camera3D { Position = new Vector3(0, 0, 50), Near = 1, Far = 100, Current = true };
        if (flat) { cam.Projection = Camera3D.ProjectionType.Orthogonal; cam.Size = size.Y; }
        cam.AddToGroup(GammaGuard.Exempt);
        v.AddChild(cam);
        AddChild(v);
        return v;
    }

    /// <summary>A colour for each instance, five bits a channel, another in each <paramref name="round"/>.</summary>
    static Color ColourOf(int i, int round)
    {
        int n = (i + round * 4099) % 32768;
        return Color.Color8((byte)((n & 31) * 8 + 4), (byte)((n >> 5 & 31) * 8 + 4), (byte)((n >> 10 & 31) * 8 + 4));
    }

    void Make(Material material, int i, int round)
    {
        var rid = RenderingServer.InstanceCreate2(quad.GetRid(), grid.FindWorld3D().Scenario);
        int x = i % Across, y = i / Across;
        RenderingServer.InstanceSetTransform(rid, new Transform3D(Basis.Identity, new Vector3((x + 0.5f - Across * 0.5f) * Cell, (Down * 0.5f - y - 0.5f) * Cell, 0)));
        RenderingServer.InstanceGeometrySetMaterialOverride(rid, material.GetRid());
        RenderingServer.InstanceGeometrySetShaderParameter(rid, "tint", ColourOf(i, round));
        instances.Add(rid);
    }

    void Fill(int round) { for (int i = 0; i < Count; i++) Make(one, i, round); }

    void Clear()
    {
        foreach (var rid in instances) RenderingServer.FreeRid(rid);
        instances.Clear();
    }

    void Colours(int round, string what)
    {
        using var img = grid.GetTexture().GetImage();
        int wrong = 0, first = -1, off = 0;
        for (int i = 0; i < Count; i++)
        {
            Color got = img.GetPixel(i % Across * Cell + Cell / 2, i / Across * Cell + Cell / 2), want = ColourOf(i, round);
            int by = Math.Max(Math.Abs(got.R8 - want.R8), Math.Max(Math.Abs(got.G8 - want.G8), Math.Abs(got.B8 - want.B8)));
            off = Math.Max(off, by);
            if (by <= (gl ? 6 : 2)) continue;   // the Compatibility renderer's own rounding, up to 5
            wrong++;
            if (first < 0) first = i;
        }
        Expect(wrong == 0, $"{what}: {wrong} wrong{(first >= 0 ? $", the first is {first}" : "")}, at most {off} of 255 off");
    }

    void MakeOthers()
    {
        var sky = new Sky { SkyMaterial = new ShaderMaterial { Shader = new Shader { Code = $"shader_type sky;\nglobal uniform vec4 {Global};\nvoid sky() {{ COLOR = {Global}.rgb; }}\n" } } };
        others = View(new Vector2I(64, 64), new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Sky, Sky = sky }, true);
        // a particle in the upper left, its colour from its process
        others.AddChild(new GpuParticles3D
        {
            Position = new Vector3(-20, 20, 0), Amount = 1, Lifetime = 600, FixedFps = 0, VisibilityAabb = new Aabb(-50, -50, -50, 100, 100, 100),
            ProcessMaterial = new ShaderMaterial { Shader = new Shader { Code = $"shader_type particles;\nglobal uniform vec4 {Global};\nvoid start() {{ TRANSFORM = EMISSION_TRANSFORM; }}\nvoid process() {{ COLOR = vec4({Global}.gbr, 1.0); }}\n" } },
            DrawPass1 = new QuadMesh { Size = new Vector2(16, 16), Material = new ShaderMaterial { Shader = new Shader { Code = "shader_type spatial;\nrender_mode unshaded;\nvoid fragment() { ALBEDO = COLOR.rgb; }\n" } } },
        });
        // two canvas items below: one with the global value, one with a value of its own
        others.AddChild(new ColorRect { Position = new Vector2(4, 44), Size = new Vector2(16, 16), Material = new ShaderMaterial { Shader = new Shader { Code = $"shader_type canvas_item;\nglobal uniform vec4 {Global};\nvoid fragment() {{ COLOR = vec4({Global}.brg, 1.0); }}\n" } } });
        own = new ShaderMaterial { Shader = new Shader { Code = "shader_type canvas_item;\nuniform float unused;\ninstance uniform vec4 mine;\nvoid fragment() { COLOR = mine; }\n" } };
        var rect = new ColorRect { Position = new Vector2(44, 44), Size = new Vector2(16, 16), Material = own };
        rect.SetInstanceShaderParameter("mine", new Vector4(1, 0, 1, 1));
        others.AddChild(rect);
    }

    /// <summary>A dense fog that gives light in the global value's colour.</summary>
    void MakeFog()
    {
        foggy = View(new Vector2I(64, 64), new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black, VolumetricFogEnabled = true, VolumetricFogDensity = 0,
            VolumetricFogTemporalReprojectionEnabled = false, VolumetricFogLength = 60, VolumetricFogAmbientInject = 0,
        }, false);
        foggy.AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(400, 400) }, Position = new Vector3(0, 0, -5), MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = Colors.Black } });
        foggy.AddChild(new FogVolume
        {
            Shape = RenderingServer.FogVolumeShape.World,
            Material = new ShaderMaterial { Shader = new Shader { Code = $"shader_type fog;\nglobal uniform vec4 {Global};\nvoid fog() {{ DENSITY = 0.2; ALBEDO = vec3(0.0); EMISSION = {Global}.rgb; }}\n" } },
        });
    }

    /// <summary>Reads what else uses the table: the global value is 1 in channel <paramref name="c"/>.</summary>
    void Others(int c, string when)
    {
        using var img = others.GetTexture().GetImage();
        bool Is(Color got, int channel) => got[channel] > 0.98f && got[(channel + 1) % 3] < 0.02f && got[(channel + 2) % 3] < 0.02f;
        Expect(Is(img.GetPixel(32, 32), c), $"a sky with a global value {when}: {img.GetPixel(32, 32)}");
        Expect(Is(img.GetPixel(12, 12), (c + 2) % 3), $"a particle's process {when}: {img.GetPixel(12, 12)}");
        Expect(Is(img.GetPixel(12, 52), (c + 1) % 3), $"a canvas item {when}: {img.GetPixel(12, 52)}");
        Expect(img.GetPixel(52, 52).IsEqualApprox(new Color(1, 0, 1)), $"a canvas item's own value {when}: {img.GetPixel(52, 52)}");
        if (!fogged) return;
        using var fog = foggy.GetTexture().GetImage();
        var f = fog.GetPixel(32, 32);
        Expect(f[c] > 0.2f && f[(c + 1) % 3] < 0.05f && f[(c + 2) % 3] < 0.05f, $"fog {when}: {f}");
    }
}
