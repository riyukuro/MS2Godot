using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Material copy check (res://tests/material_copy.tscn, needs a display: the headless renderer reports no shader
/// uniforms). Builds the heavy boss models of the anim bake bench and, for every ShaderMaterial they draw with (each
/// mesh's surfaces and overrides and their next passes), compares <see cref="MaterialCopy.Of"/> with
/// <c>(ShaderMaterial)Duplicate()</c>: the same shader, render priority, next pass, local-to-scene flag and name, and every
/// uniform of the shader at the same value (the same object for a texture). Then times both on the same materials,
/// fresh copies each round, and prints the cost per copy: with a separate render thread Duplicate waits on the render
/// thread for the shader's uniform list and for each uniform's default, MaterialCopy only for a shader it has not seen.
/// Quits with 0 when every copy agrees, else 1.
/// </summary>
public partial class MaterialCopyCheck : Node3D
{
    const string NpcArchive = "Resource/Model/Npc";
    // Black Bean, Blue Rook, Celine, Stumpy, Kandura, Balrog (AnimBakeCheck's bench)
    static readonly int[] Bench = { 23000101, 23000400, 21420102, 24000409, 23000082, 23090005 };
    const int Rounds = 3;

    readonly List<string> fails = new();
    readonly List<ShaderMaterial> materials = new();
    int frame;

    public override void _Ready()
    {
        try
        {
            var packs = PackSet.Shared(Settings.DataDir);
            var mb = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
            var table = new NpcTable(packs);
            var kfms = new Dictionary<string, string>();
            foreach (var e in packs.List(NpcArchive))
                if (e.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)) kfms[Path.GetFileNameWithoutExtension(e).ToLowerInvariant()] = e;
            var seen = new HashSet<ShaderMaterial>();
            foreach (int id in Bench)
            {
                var row = table.Find(id);
                if (row?.Kfm == null || !kfms.TryGetValue(row.Kfm.ToLowerInvariant(), out var entry)) { GD.Print($"material copy check: npc {id} not in this data, skipped"); continue; }
                string folder = entry[..entry.LastIndexOf('/')];
                var kfm = KfmFile.Load(packs.Read(NpcArchive, entry));
                var md = mb.LoadModel(NpcArchive, $"{folder}/{kfm.Nif.Replace('\\', '/').TrimStart('.', '/').ToLowerInvariant()}");
                var v = mb.Build(md, $"Npc{id}");
                AddChild(v);
                Collect(v, seen);
            }
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        if (materials.Count == 0) fails.Add("no ShaderMaterial found");
    }

    void Collect(Node n, HashSet<ShaderMaterial> seen)
    {
        if (n is MeshInstance3D mi)
        {
            Add(mi.MaterialOverride, seen);
            for (int s = 0; s < mi.GetSurfaceOverrideMaterialCount(); s++) Add(mi.GetSurfaceOverrideMaterial(s), seen);
            if (mi.Mesh != null)
                for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++) Add(mi.Mesh.SurfaceGetMaterial(s), seen);
        }
        foreach (var c in n.GetChildren()) Collect(c, seen);
    }

    void Add(Material m, HashSet<ShaderMaterial> seen)
    {
        for (; m is ShaderMaterial sm && seen.Add(sm); m = sm.NextPass) materials.Add(sm);
    }

    public override void _Process(double delta)
    {
        // a few drawn frames first: the shaders are compiled and the render thread is drawing, as in play
        if (++frame < 5 || materials.Count == 0 && fails.Count == 0) return;
        if (fails.Count == 0) Compare();
        if (fails.Count == 0) Time();
        foreach (var f in fails) GD.PrintErr("material copy check: FAIL " + f);
        GD.Print($"material copy check: {(fails.Count == 0 ? "PASS" : "FAIL")} ({materials.Count} materials)");
        SetProcess(false);
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void Compare()
    {
        int uniforms = 0, set = 0;
        foreach (var sm in materials)
        {
            var dup = (ShaderMaterial)sm.Duplicate();
            var copy = MaterialCopy.Of(sm);
            string at = $"{sm.ResourceName} ({sm.Shader?.ResourcePath})";
            if (copy.Shader != dup.Shader) fails.Add($"{at}: shader differs");
            if (copy.RenderPriority != dup.RenderPriority) fails.Add($"{at}: render priority {copy.RenderPriority} vs {dup.RenderPriority}");
            if (copy.NextPass != dup.NextPass) fails.Add($"{at}: next pass differs");
            if (copy.ResourceLocalToScene != dup.ResourceLocalToScene) fails.Add($"{at}: local to scene differs");
            if (copy.ResourceName != dup.ResourceName) fails.Add($"{at}: name differs");
            if (sm.Shader == null) continue;
            foreach (var d in sm.Shader.GetShaderUniformList())
            {
                var name = d.AsGodotDictionary()["name"].AsStringName();
                uniforms++;
                Variant a = copy.GetShaderParameter(name), b = dup.GetShaderParameter(name);
                if (b.VariantType != Variant.Type.Nil) set++;
                if (!Same(a, b)) fails.Add($"{at}: {name} = {a} vs Duplicate's {b}");
            }
        }
        GD.Print($"material copy check: {materials.Count} materials, {uniforms} uniforms ({set} set) the same as Duplicate's");
    }

    static bool Same(Variant a, Variant b)
    {
        if (a.VariantType != b.VariantType) return false;
        if (a.VariantType == Variant.Type.Object) return a.AsGodotObject() == b.AsGodotObject();
        return GD.VarToStr(a) == GD.VarToStr(b);
    }

    void Time()
    {
        var sw = new Stopwatch();
        double dup = 0, copy = 0;
        for (int r = 0; r < Rounds; r++)
        {
            sw.Restart();
            foreach (var sm in materials) sm.Duplicate();
            dup += sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            foreach (var sm in materials) MaterialCopy.Of(sm);
            copy += sw.Elapsed.TotalMilliseconds;
        }
        int n = materials.Count * Rounds;
        GD.Print($"material copy check: per copy, Duplicate {dup / n:F3} ms, MaterialCopy {copy / n:F3} ms ({n} copies each; " +
                 $"all Duplicate {dup:F1} ms, all MaterialCopy {copy:F1} ms)");
    }
}
