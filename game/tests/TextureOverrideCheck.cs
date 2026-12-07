using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot.Net;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/texture_override.tscn, game data) of the textureoverride part (<see cref="TextureOverrideEffect"/>)
/// on a built item model:
/// - the freeze keep's part loads its texture and puts it on every character mesh surface of the owner as the base texture,
///   with the control map dropped; the surfaces' own materials are not changed;
/// - leaving the tree gives each surface back what it had; a chaos layer that went on meanwhile (the INSTANCE_PARAMS form)
///   gets the old material in that form; an override replaced by something else is left;
/// - a part that lasts ends by itself and restores; a part with no owner makes none;
/// - a region skill spawn of the freeze keep makes the part on the actor; 1000 frames of a running part allocate 0 B.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class TextureOverrideCheck : Node3D
{
    const string Items = "Resource/Model/Item", Freeze = "additional/freeze/eff_additional_freeze_keep.xml",
        Bleed = "additional/bleed/eff_additional_bleed_keep.xml";
    readonly List<string> fails = new();
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    public override void _Ready() => Run();

    static Texture2D Base(MeshInstance3D mi, int i) => mi.GetActiveMaterial(i) is ShaderMaterial sm ? sm.GetShaderParameter(ShaderParam.BaseTex).As<Texture2D>() : null;
    static bool Ctrl(MeshInstance3D mi, int i) => mi.GetActiveMaterial(i) is ShaderMaterial sm && sm.GetShaderParameter(ShaderParam.HasCtrl).AsBool();

    async void Run()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var builder = new ModelBuilder(spec, packs);
        var effects = new EffectTable(packs);
        var skills = new RegionSkills(packs, builder);
        AddChild(skills);

        // an item with character meshes, one with a dye control map
        Node3D actor = null;
        foreach (var entry in packs.List(Items))
        {
            if (!entry.StartsWith("1/") || !entry.EndsWith(".nif", System.StringComparison.OrdinalIgnoreCase)) continue;
            ModelData md;
            try { md = ModelData.Load(NifFile.Load(spec, packs.Read(Items, entry))); } catch { continue; }
            var a = builder.Build(md, "Actor");
            AddChild(a);
            var probe = new List<MeshInstance3D>();
            Marked(a, probe);
            if (probe.Exists(mi => Ctrl(mi, 0))) { actor = a; GD.Print($"texture override: the owner is {entry}"); break; }
            RemoveChild(a); a.Free();
        }
        Check(actor != null, "no item with a dyed character mesh");
        if (actor == null) { Done(); return; }
        var marked = new List<MeshInstance3D>();
        Marked(actor, marked);
        var own = new List<(MeshInstance3D Mi, int I, Material Over, Material Active, Texture2D Tex, bool Ctrl)>();
        foreach (var mi in marked)
            for (int i = 0; i < mi.Mesh.GetSurfaceCount(); i++)
                if (mi.GetActiveMaterial(i) is ShaderMaterial sm && ModelBuilder.IsCharacterShader(sm.Shader))
                    own.Add((mi, i, mi.GetSurfaceOverrideMaterial(i), sm, Base(mi, i), Ctrl(mi, i)));

        var part = Part(effects, Freeze);
        Check(part != null && part.Loop && part.OverrideTexture == "Model/Effect/Textures/textureoverride_ice.dds", $"{Freeze}: the part");
        if (part == null) { Done(); return; }
        Check(TextureOverrideEffect.Make(part, null, builder) == null, "no owner: a part was made");

        // on: every surface shows the texture, no dye
        var fx = TextureOverrideEffect.Make(part, actor, builder);
        Check(fx != null && fx.Texture != null, "the freeze texture did not load");
        if (fx == null) { Done(); return; }
        actor.AddChild(fx);
        Check(fx.Swapped == own.Count, $"{fx.Swapped} surfaces swapped for {own.Count}");
        foreach (var o in own)
            Check(Base(o.Mi, o.I) == fx.Texture && !Ctrl(o.Mi, o.I) && o.Mi.Mesh.SurfaceGetMaterial(o.I) is ShaderMaterial sm0
                && sm0.GetShaderParameter(ShaderParam.HasCtrl).AsBool() == (o.Over == null ? o.Ctrl : sm0.GetShaderParameter(ShaderParam.HasCtrl).AsBool()),
                $"on: {o.Mi.Name}/{o.I} base {Base(o.Mi, o.I)?.ResourcePath} ctrl {Ctrl(o.Mi, o.I)}");

        // 1000 frames of a running part
        for (int i = 0; i < 50; i++) fx._Process(1 / 60.0);
        long before = System.GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) fx._Process(1 / 60.0);
        long bytes = System.GC.GetAllocatedBytesForCurrentThread() - before;
        Check(bytes == 0, $"1000 frames allocated {bytes} B");

        // off: the old materials
        actor.RemoveChild(fx); fx.Free();
        foreach (var o in own)
            Check(o.Mi.GetSurfaceOverrideMaterial(o.I) == o.Over && Base(o.Mi, o.I) == o.Tex && Ctrl(o.Mi, o.I) == o.Ctrl, $"off: {o.Mi.Name}/{o.I} not restored");

        // a chaos layer on meanwhile: off gives the old texture in the instance form
        var bleed = effects.Get(Bleed)?.Find(p => p.TypeId == EffectSkipTable.TypeChaosLight && p.ChaosLight != null);
        if (bleed != null)
        {
            var fx2 = TextureOverrideEffect.Make(part, actor, builder);
            actor.AddChild(fx2);
            var cl = ChaosLightEffect.Make(bleed, actor);
            actor.AddChild(cl);
            foreach (var o in own)
                Check(Base(o.Mi, o.I) == fx2.Texture && o.Mi.GetActiveMaterial(o.I) is ShaderMaterial s1 && ModelBuilder.HasInstanceParams(s1.Shader),
                    $"chaos on: {o.Mi.Name}/{o.I} lost the texture or the form");
            actor.RemoveChild(fx2); fx2.Free();
            foreach (var o in own)
                Check(Base(o.Mi, o.I) == o.Tex && Ctrl(o.Mi, o.I) == o.Ctrl && o.Mi.GetActiveMaterial(o.I) is ShaderMaterial s2 && ModelBuilder.HasInstanceParams(s2.Shader),
                    $"chaos on, override off: {o.Mi.Name}/{o.I} base {Base(o.Mi, o.I)?.ResourcePath} ctrl {Ctrl(o.Mi, o.I)}");
            actor.RemoveChild(cl); cl.Free();
        }
        else Check(false, $"{Bleed}: no chaoslight part");

        // an override replaced since: left as it is
        {
            var fx3 = TextureOverrideEffect.Make(part, actor, builder);
            actor.AddChild(fx3);
            var o = own[0];
            var other = new ShaderMaterial();
            o.Mi.SetSurfaceOverrideMaterial(o.I, other);
            actor.RemoveChild(fx3); fx3.Free();
            Check(o.Mi.GetSurfaceOverrideMaterial(o.I) == other, "a replaced override was taken back");
            o.Mi.SetSurfaceOverrideMaterial(o.I, o.Over);
        }

        // a dye-less INSTANCE_PARAMS override with a different BaseTex is not clobbered on Stop
        {
            var fxTex = TextureOverrideEffect.Make(part, actor, builder);
            actor.AddChild(fxTex);
            var o = own[0];
            var instMat = ModelBuilder.InstanceCopy((ShaderMaterial)(o.Over ?? o.Mi.Mesh.SurfaceGetMaterial(o.I)));
            instMat.SetShaderParameter(ShaderParam.HasCtrl, false);
            instMat.SetShaderParameter(ShaderParam.HasTex, true);
            using var origTex = Variant.From(o.Tex);
            instMat.SetShaderParameter(ShaderParam.BaseTex, origTex);
            o.Mi.SetSurfaceOverrideMaterial(o.I, instMat);
            actor.RemoveChild(fxTex); fxTex.Free();
            Check(o.Mi.GetSurfaceOverrideMaterial(o.I) == instMat, "a different-BaseTex INSTANCE_PARAMS override was clobbered");
            o.Mi.SetSurfaceOverrideMaterial(o.I, o.Over);
            instMat.Dispose();
        }

        // 20-cycle ObjectCount check without forcing GC: s.Mine wrappers must be disposed on Stop
        {
            // warm up one cycle so caches are settled
            var warm = TextureOverrideEffect.Make(part, actor, builder);
            actor.AddChild(warm);
            actor.RemoveChild(warm); warm.Free();
            long startObj = (long)Performance.GetMonitor(Performance.Monitor.ObjectCount);
            for (int c = 0; c < 20; c++)
            {
                var cyc = TextureOverrideEffect.Make(part, actor, builder);
                actor.AddChild(cyc);
                actor.RemoveChild(cyc); cyc.Free();
            }
            long endObj = (long)Performance.GetMonitor(Performance.Monitor.ObjectCount);
            Check(endObj == startObj, $"20-cycle ObjectCount grew by {endObj - startObj} without GC ({startObj} -> {endObj})");
        }

        // mesh cleared (Mesh = null) and mesh freed mid-override: Stop must not fail bounds checks
        {
            var o = own[0];
            var savedMesh = o.Mi.Mesh;
            var fxNull = TextureOverrideEffect.Make(part, actor, builder);
            actor.AddChild(fxNull);
            o.Mi.Mesh = null;
            actor.RemoveChild(fxNull); fxNull.Free();
            o.Mi.Mesh = savedMesh;
            foreach (var r in own) r.Mi.SetSurfaceOverrideMaterial(r.I, r.Over);

            var tempOwner = new Node3D { Name = "TempOwner" };
            var tempMesh = new MeshInstance3D { Name = "TempMesh", Mesh = savedMesh };
            tempMesh.SetMeta(ChaosLayers.Meta, true);
            tempOwner.AddChild(tempMesh);
            AddChild(tempOwner);
            var fxFree = TextureOverrideEffect.Make(part, tempOwner, builder);
            tempOwner.AddChild(fxFree);
            Check(fxFree.Swapped > 0, "mesh-freed setup did not swap");
            tempOwner.RemoveChild(tempMesh); tempMesh.Free();
            tempOwner.RemoveChild(fxFree); fxFree.Free();
            RemoveChild(tempOwner); tempOwner.Free();
        }

        // two overlapping overrides on one actor: first stops before second -> every surface restores with no ObjectDisposedException
        {
            var fxA = TextureOverrideEffect.Make(part, actor, builder);
            actor.AddChild(fxA);
            var fxB = TextureOverrideEffect.Make(part, actor, builder);
            actor.AddChild(fxB);
            actor.RemoveChild(fxA); fxA.Free();
            foreach (var o in own)
                Check(Base(o.Mi, o.I) == fxB.Texture && !Ctrl(o.Mi, o.I), $"stacked mid: {o.Mi.Name}/{o.I} lost second override");
            try
            {
                actor.RemoveChild(fxB); fxB.Free();
            }
            catch (System.Exception ex)
            {
                Check(false, $"stacked override stop threw {ex.GetType().Name}: {ex.Message}");
            }
            foreach (var o in own)
                Check(o.Mi.GetSurfaceOverrideMaterial(o.I) == o.Over && Base(o.Mi, o.I) == o.Tex && Ctrl(o.Mi, o.I) == o.Ctrl,
                    $"stacked off: {o.Mi.Name}/{o.I} not restored");
            foreach (var o in own) o.Mi.SetSurfaceOverrideMaterial(o.I, o.Over);
        }

        // two overlapping overrides on one actor: second stops before first -> first stays on until it stops
        {
            var fxA = TextureOverrideEffect.Make(part, actor, builder);
            actor.AddChild(fxA);
            var fxB = TextureOverrideEffect.Make(part, actor, builder);
            actor.AddChild(fxB);
            actor.RemoveChild(fxB); fxB.Free();
            foreach (var o in own)
                Check(Base(o.Mi, o.I) == fxA.Texture && !Ctrl(o.Mi, o.I), $"stacked lifo mid: {o.Mi.Name}/{o.I} lost first override");
            actor.RemoveChild(fxA); fxA.Free();
            foreach (var o in own)
                Check(o.Mi.GetSurfaceOverrideMaterial(o.I) == o.Over && Base(o.Mi, o.I) == o.Tex && Ctrl(o.Mi, o.I) == o.Ctrl,
                    $"stacked lifo off: {o.Mi.Name}/{o.I} not restored");
            foreach (var o in own) o.Mi.SetSurfaceOverrideMaterial(o.I, o.Over);
        }

        // a part that lasts: ends by itself
        {
            var p = new EffectPart { Type = "textureoverride", TypeId = EffectSkipTable.TypeTextureOverride, OverrideTexture = part.OverrideTexture, Duration = 0.1f };
            var fx4 = TextureOverrideEffect.Make(p, actor, builder);
            actor.AddChild(fx4);
            Check(fx4.Swapped == own.Count, "lasting: not on");
            ulong until = Time.GetTicksMsec() + 3000;
            while (IsInstanceValid(fx4) && Time.GetTicksMsec() < until) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Check(!IsInstanceValid(fx4), "lasting: still there after its duration");
            foreach (var o in own) Check(Base(o.Mi, o.I) == o.Tex, $"lasting: {o.Mi.Name}/{o.I} not restored");
        }

        // a region skill spawn
        int made = TextureOverrideEffect.Made;
        int h = skills.SpawnOn(Freeze, actor, 0);
        Check(h != 0 && TextureOverrideEffect.Made == made + 1, $"spawn: handle {h}, made {TextureOverrideEffect.Made - made}");
        Check(own.TrueForAll(o => Base(o.Mi, o.I) != o.Tex), "spawn: the texture is not on");
        Done();
    }

    static EffectPart Part(EffectTable effects, string file)
    {
        var list = effects.Get(file);
        if (list != null) foreach (var p in list) if (p.TypeId == EffectSkipTable.TypeTextureOverride) return p;
        return null;
    }

    static void Marked(Node n, List<MeshInstance3D> into)
    {
        if (n is MeshInstance3D mi && mi.HasMeta(ChaosLayers.Meta) && mi.Mesh != null) into.Add(mi);
        for (int i = 0; i < n.GetChildCount(); i++) Marked(n.GetChild(i), into);
    }

    void Done()
    {
        foreach (var f in fails) GD.PrintErr("texture override: " + f);
        GD.Print(fails.Count == 0 ? "texture override: PASS" : $"texture override: FAIL ({fails.Count})");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
