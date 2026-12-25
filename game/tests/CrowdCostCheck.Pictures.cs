using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>The picture part of the crowd check: one held frame drawn from the draw tables and without them.</summary>
public partial class CrowdCostCheck
{
    // the most two pictures of one frame may differ in one channel of one pixel
    const int SameWithin = 2;

    async Task SamePictures(string name, string state, Crowd c)
    {
        if (!DrawTables.On) { fails.Add("MS2_CROWD_SAME without the draw tables (MS2_DRAW_TABLES=1, the patched engine)"); return; }
        // the time stands still, for the scripts, the clips and the shaders
        c.Still = true;
        Engine.TimeScale = 0;
        c.Layer.ProcessMode = ProcessModeEnum.Disabled;
        for (int i = 0; i < 4; i++) await Frame();
        GD.Print(F($"crowd SAME [{name} {state}] {c.Bodies.Count} bodies, {c.Bodies.Sum(EffectsOf)} other pieces drawn on them"));
        Compare(name, state);
        if (Num("MS2_CROWD_GPU", 0) > 0) GpuBothWays(name, state, (int)Num("MS2_CROWD_GPU", 0));
        var faded = c.Bodies.Where((_, i) => i % 3 == 0).ToList();
        var hidden = c.Bodies.Where((_, i) => i % 7 == 1).ToList();
        foreach (var b in faded) NodeFade.Set(b, 0.45f, true);
        foreach (var b in hidden) b.Visible = false;
        // materials that change while they are drawn: a value, and the picture of the piece before
        var changed = new List<(ShaderMaterial Of, Variant Emissive, Variant Picture)>();
        foreach (var m in c.Bodies.Where((_, i) => i % 5 == 2).SelectMany(MaterialsOf).Distinct())
            changed.Add((m, m.GetShaderParameter("emissive"), m.GetShaderParameter("base_tex")));
        for (int i = 0; i < changed.Count; i++)
        {
            changed[i].Of.SetShaderParameter("emissive", new Color(0.3f, 0.05f, 0.1f));
            changed[i].Of.SetShaderParameter("base_tex", changed[(i + changed.Count - 1) % changed.Count].Picture);
        }
        // a second pass of another shader over the same meshes, as an outline draws them
        var overlay = new ShaderMaterial { Shader = new Shader { Code = "shader_type spatial;\nrender_mode unshaded, blend_add;\nvoid vertex() { VERTEX += NORMAL * 2.0; }\nvoid fragment() { ALBEDO = vec3(0.1, 0.25, 0.0); }\n" } };
        var outlined = c.Bodies.Where((_, i) => i % 6 == 3).SelectMany(MeshesOf).ToList();
        foreach (var mi in outlined) mi.MaterialOverlay = overlay;
        if (changed.Count == 0) fails.Add($"{name} {state}: no material to change");
        Compare(name, state + "-looks");
        foreach (var mi in outlined) mi.MaterialOverlay = null;
        foreach (var (m, emissive, picture) in changed) { m.SetShaderParameter("emissive", emissive); m.SetShaderParameter("base_tex", picture); }
        foreach (var b in faded) NodeFade.Set(b, 1, true);
        foreach (var b in hidden) b.Visible = true;
        c.Layer.ProcessMode = ProcessModeEnum.Inherit;
        Engine.TimeScale = 1;
        c.Still = false;
    }

    static IEnumerable<MeshInstance3D> MeshesOf(Node body) => body.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>()
        .Where(mi => mi.Mesh != null && mi.IsVisibleInTree());

    static IEnumerable<ShaderMaterial> MaterialsOf(Node body) => MeshesOf(body)
        .SelectMany(mi => Enumerable.Range(0, mi.Mesh.GetSurfaceCount()).Select(mi.GetActiveMaterial)).OfType<ShaderMaterial>().Where(m => ModelBuilder.IsCharacterShader(m.Shader));

    /// <summary>What a body draws that is not a character mesh: the effects of its gear.</summary>
    static int EffectsOf(Node body) => body.FindChildren("*", nameof(GeometryInstance3D), true, false).OfType<GeometryInstance3D>()
        .Count(g => g.IsVisibleInTree() && !(g is MeshInstance3D mi && Enumerable.Range(0, mi.Mesh?.GetSurfaceCount() ?? 0).Any(k => mi.GetActiveMaterial(k) is ShaderMaterial m && ModelBuilder.IsCharacterShader(m.Shader))));

    void Compare(string name, string state)
    {
        if (traced) { CompareTraced(name, state); return; }
        using var tables = Held();
        using var again = Held();
        double calls = Calls();
        var shaders = ModelBuilder.CharacterAndGlowShaders().ToList();
        var codes = shaders.Select(s => s.Code).ToList();
        foreach (var s in shaders) s.Code = DrawTables.PlainCode(s.Code);
        using var plain = Held();
        double plainCalls = Calls();
        for (int i = 0; i < shaders.Count; i++) shaders[i].Code = codes[i];
        using var back = Held();
        var (noise, _) = Differ(tables, again);
        var (most, over) = Differ(tables, plain);
        var (backMost, backOver) = Differ(tables, back);
        GD.Print(F($"crowd SAME [{name} {state}] {shaders.Count} shaders, {calls:F0} calls against {plainCalls:F0}: most {most} of 255, {over} pixels over {SameWithin} (drawn twice {noise}, put back {backMost}/{backOver})"));
        if (over + backOver > 0) fails.Add($"{name} {state}: {over} pixels differ from the picture without the tables ({backOver} after putting them back)");
        if (Env("MS2_CROWD_SHOT", "") is not { Length: > 0 } shot) return;
        tables.SavePng($"{shot}-{name}-{state}-tables.png");
        plain.SavePng($"{shot}-{name}-{state}-plain.png");
    }

    /// <summary>The GPU time of the held frame both ways, in turn. The fastest frames say what the frame costs: other programs
    /// on the card only ever add to a frame.</summary>
    void GpuBothWays(string name, string state, int rounds)
    {
        var shaders = ModelBuilder.CharacterAndGlowShaders().ToList();
        var codes = shaders.Select(s => s.Code).ToList();
        var times = new[] { new List<double>(), new List<double>() };
        for (int r = 0; r < rounds * 2; r++)
        {
            bool plain = r % 2 == 1;
            for (int i = 0; i < shaders.Count; i++) shaders[i].Code = plain ? DrawTables.PlainCode(codes[i]) : codes[i];
            Held().Dispose();
            for (int i = 0; i < 150; i++) { RenderingServer.ForceDraw(false, 0); times[r % 2].Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(view)); }
        }
        for (int i = 0; i < shaders.Count; i++) shaders[i].Code = codes[i];
        Held().Dispose();
        foreach (var t in times) t.Sort();
        string Of(List<double> t) => F($"fastest {t[0]:F3}, tenth {t[t.Count / 10]:F3}, middle {t[t.Count / 2]:F3}");
        GD.Print(F($"crowd GPU [{name} {state}] ms, {times[0].Count} frames each: tables {Of(times[0])}; plain {Of(times[1])}"));
    }

    // ---- path tracing (MS2_CROWD_PT=1; the engine's switch on in an override.cfg, as tests/PtFieldCheck) ----

    readonly bool traced = Env("MS2_CROWD_PT", "0") == "1";
    // frames averaged for a picture, the edge of the squares compared, and what their mean may differ by beside the noise
    const int TracedFrames = 160, TracedSquare = 24;
    const double TracedSlack = 0.6;

    /// <summary>The traced picture of a held frame is noise around one value, another each frame: the means of many frames,
    /// taken over squares, are compared, next to what two such means of the same shaders differ by.</summary>
    void CompareTraced(string name, string state)
    {
        ulong until = Time.GetTicksMsec() + 120000;
        for (int i = 0; i < 20 || (!PathTracer.ShadersReady && Time.GetTicksMsec() < until); i++) { RenderingServer.ForceDraw(false, 0); OS.DelayMsec(10); }
        var shaders = ModelBuilder.CharacterAndGlowShaders().ToList();
        var codes = shaders.Select(s => s.Code).ToList();
        var tables = Mean(name, state, "tables"); var again = Mean(name, state, null);
        foreach (var s in shaders) s.Code = DrawTables.PlainCode(s.Code);
        var plain = Mean(name, state, "plain");
        for (int i = 0; i < shaders.Count; i++) shaders[i].Code = codes[i];
        double noise = Most(tables, again), most = Most(tables, plain);
        GD.Print(F($"crowd TRACED [{name} {state}] tracing {(PathTracer.ShadersReady ? "ready" : "NOT READY")}, squares differ by at most {most:F2} of 255, two of the same by {noise:F2}; brightest {tables.Max():F0}"));
        if (!PathTracer.ShadersReady) fails.Add($"{name} {state}: the path tracer did not get ready");
        if (most > noise + TracedSlack) fails.Add($"{name} {state}: the traced picture differs by {most:F2} of 255 (noise {noise:F2})");
    }

    static double Most(double[] a, double[] b) => a.Zip(b, (x, y) => Math.Abs(x - y)).Max();

    double[] Mean(string name, string state, string save)
    {
        for (int i = 0; i < 60 || (!PathTracer.ShadersReady && i < 3000); i++) { RenderingServer.ForceDraw(false, 0); OS.DelayMsec(10); }
        double[] sum = null;
        for (int f = 0; f < TracedFrames; f++)
        {
            RenderingServer.ForceDraw(false, 0);
            using var img = screen.GetTexture().GetImage();
            if (f == 0 && save != null && Env("MS2_CROWD_SHOT", "") is { Length: > 0 } shot) img.SavePng($"{shot}-{name}-{state}-traced-{save}.png");
            int w = img.GetWidth(), h = img.GetHeight(), across = (w + TracedSquare - 1) / TracedSquare, down = (h + TracedSquare - 1) / TracedSquare;
            var px = img.GetData();
            int size = px.Length / (w * h);
            var acc = sum ??= new double[across * down * 3];
            Parallel.For(0, down, by =>
            {
                for (int y = by * TracedSquare; y < Math.Min(h, (by + 1) * TracedSquare); y++)
                    for (int x = 0; x < w; x++)
                        for (int k = 0; k < 3; k++) acc[(by * across + x / TracedSquare) * 3 + k] += px[(y * w + x) * size + k];
            });
        }
        return sum.Select(v => v / ((double)TracedFrames * TracedSquare * TracedSquare)).ToArray();
    }

    /// <summary>Path tracing for the crowd's own world.</summary>
    void Trace()
    {
        if (!PathTracer.Active) { fails.Add("MS2_CROWD_PT: no path tracing here (" + PathTracer.Refusal + ")"); return; }
        var env = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.3f, 0.35f, 0.4f), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White };
        PathTracer.Enable(env, true, 2);
        screen.AddChild(new WorldEnvironment { Environment = env });
        PathTracer.SetViewport(screen, true);
    }

    double Calls() => RenderingServer.ViewportGetRenderInfo(view, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)
        + RenderingServer.ViewportGetRenderInfo(view, RenderingServer.ViewportRenderInfoType.Shadow, RenderingServer.ViewportRenderInfo.DrawCallsInFrame);

    /// <summary>The held frame, drawn often enough for the pipelines of new shader code to be ready.</summary>
    Image Held()
    {
        for (int i = 0; i < 40; i++) { RenderingServer.ForceDraw(false, 0); OS.DelayMsec(10); }
        return screen.GetTexture().GetImage();
    }

    static (int Most, int Over) Differ(Image a, Image b)
    {
        var x = a.GetData(); var y = b.GetData();
        if (x.Length != y.Length) return (255, int.MaxValue);
        int most = 0, over = 0, size = x.Length / (a.GetWidth() * a.GetHeight());
        for (int p = 0; p < x.Length; p += size)
        {
            int d = 0;
            for (int k = 0; k < size; k++) d = Math.Max(d, Math.Abs(x[p + k] - y[p + k]));
            most = Math.Max(most, d);
            if (d > SameWithin) over++;
        }
        return (most, over);
    }
}
