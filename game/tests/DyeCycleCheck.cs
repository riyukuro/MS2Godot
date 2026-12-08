using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Xml.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Net.Packets;
using Ms2.Ui.Items;
using Ms2Godot.Look;
using Ms2Godot.Movement;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check and micro-benchmark (res://tests/dye_cycle.tscn) of multi-slot dye colour cycling on worn equips
/// (CItemExtraData::AdvanceCycle @0x14059a350, itemextradata.cpp:418-431; CEquipModel::FUN_1411ffee0 @0x1411ffee0,
/// equipmodel.cpp:444-453):
/// <list type="bullet">
/// <item>own Player and RemotePc both build a <see cref="EquipApplier.DyeCycleRig"/> for a multi-slot worn item and
/// cycle shader colour parameters on the client schedule without rebuilding the override ShaderMaterial;</item>
/// <item>a single-slot worn item on the same character stays on its initial colour;</item>
/// <item>per-frame tick allocates 0 managed bytes with N=10 multi-slot items on screen vs N=0, and prints ms/frame and B/frame.</item>
/// </list>
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when all checks pass, else 1.
/// </summary>
public partial class DyeCycleCheck : Node3D
{
    const int MultiItemId = 11300210;   // CP whose ItemModel 11300210 in KMS carries multi-slot defaultColorIndex + colorDelay
    const int SingleItemId = 11400001;  // CL single-colour shirt
    const int BenchCharacters = 10;
    const int WarmupTicks = 200;
    const int BenchTicks = 2000;

    public override void _Ready()
    {
        var fails = new List<string>();
        try { Run(fails); }
        catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"dye cycle check: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static MeshInstance3D FirstItemMesh(Node3D visual, int itemId)
    {
        var skel = visual.GetNode<Skeleton3D>("Model/" + ModelBuilder.SkeletonName);
        string prefix = $"eq{itemId}_";
        foreach (var n in skel.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (n is not MeshInstance3D mi) continue;
            bool match = mi.Name.ToString().StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                || (mi.GetParent()?.Name.ToString().StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ?? false)
                || (mi.GetParent()?.GetParent()?.Name.ToString().StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ?? false);
            if (!match) continue;
            if (mi.GetSurfaceOverrideMaterial(0) is ShaderMaterial sm && !sm.GetShaderParameter(ShaderParam.Skin).AsBool())
                return mi;
        }
        return null;
    }

    static ShaderMaterial FirstItemMaterial(Node3D visual, int itemId) =>
        FirstItemMesh(visual, itemId)?.GetSurfaceOverrideMaterial(0) as ShaderMaterial;

    static Vector3 Color0Of(ShaderMaterial sm) => sm.GetShaderParameter(ShaderParam.Color0).AsVector3();

    static XElement FindMultiCustomize(PackSet packs)
    {
        if (packs.Exists("Xml", "itemmodel/113.xml"))
        {
            var doc = PackXml.Parse(packs.Read("Xml", "itemmodel/113.xml"));
            var im = doc.Descendants("ItemModel").FirstOrDefault(e => (string)e.Attribute("id") == MultiItemId.ToString());
            var cust = im?.Element("customize");
            if (cust != null && ItemModelTable.HeadOf(cust, Array.Empty<int>()).MultiColor)
                return cust;
        }
        return XElement.Parse(@"<customize color=""0"" colorPalette=""10"" defaultColorIndex=""0,1,2"" colorDelay=""500,500,500"" />");
    }

    void Run(List<string> fails)
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var palettes = ColorPalettes.Of(packs);
        var mb = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        mb.TextureArchives = new[] { EquipApplier.ItemArchive, ModelBuilder.ModelArchive, ModelBuilder.TextureArchive };
        var body = mb.LoadModel("female/f_body.nif");

        // Use the real KMS ItemModel 11300210 <customize> (whose itemdata row redirects itemPreset to 11300167),
        // or the same multi-slot <customize> on GMS2, applied onto a real worn CP mesh so both data sets test
        // real ShaderMaterial tinting, wrap, reuse, and 0-byte per-frame ticks.
        var multiCust = FindMultiCustomize(packs);
        var head = ItemModelTable.HeadOf(multiCust, Array.Empty<int>());

        ulong clock = 1000;
        var equip = new EquipApplier(packs, mb)
        {
            Palettes = palettes,
            ClockMs = () => clock,
            CustomizeOverride = id => id == MultiItemId ? multiCust : null,
        };

        var multiItems = new[]
        {
            new EquipItem { Id = MultiItemId, Uid = 101, Slot = EquipSlot.CP },
            new EquipItem { Id = SingleItemId, Uid = 102, Slot = EquipSlot.CL },
        };
        var singleOnly = new[]
        {
            new EquipItem { Id = SingleItemId, Uid = 103, Slot = EquipSlot.CL },
        };

        // 1. Own Player check
        var ownVisual = mb.Build(body, "OwnFemale");
        equip.Apply(ownVisual, body, 1, multiItems);
        var ownAnim = ownVisual.GetNode<AnimationPlayer>("Model/AnimationPlayer");
        var faceGrids = new NxController.FaceGrids();
        var ownPlayer = Player.Create(ownVisual, ownAnim, faceGrids);
        ownPlayer.DyeCycles = EquipApplier.DyeCyclesOf(ownVisual);
        AddChild(ownPlayer);

        // 2. RemotePc check
        var remVisual = mb.Build(body, "RemoteFemale");
        equip.Apply(remVisual, body, 1, multiItems);
        var remAnim = remVisual.GetNode<AnimationPlayer>("Model/AnimationPlayer");
        var remPc = RemotePc.Create("Remote0", remVisual, remAnim, null, MoveConfig.SceneGravity, Vector3.Zero, 0f, faceGrids);
        remPc.DyeCycles = EquipApplier.DyeCyclesOf(remVisual);
        AddChild(remPc.Body);

        if (ownPlayer.DyeCycles == null || ownPlayer.DyeCycles.Count != 1)
            fails.Add($"own player expected 1 cycling item, got {ownPlayer.DyeCycles?.Count ?? 0}");
        if (remPc.DyeCycles == null || remPc.DyeCycles.Count != 1)
            fails.Add($"remote pc expected 1 cycling item, got {remPc.DyeCycles?.Count ?? 0}");

        var ownCapMat = FirstItemMaterial(ownVisual, MultiItemId);
        var ownTopMat = FirstItemMaterial(ownVisual, SingleItemId);
        var remCapMat = FirstItemMaterial(remVisual, MultiItemId);
        if (ownCapMat == null) fails.Add("own cap ShaderMaterial not found");
        if (remCapMat == null) fails.Add("remote cap ShaderMaterial not found");

        if (fails.Count == 0)
        {
            Vector3 ownC0Initial = Color0Of(ownCapMat);
            Vector3 remC0Initial = Color0Of(remCapMat);
            Vector3 topC0Initial = ownTopMat != null ? Color0Of(ownTopMat) : Vector3.Zero;

            // At creation tick (1000): strict '<' means no advance
            if (ownPlayer.DyeCycles.Tick(1000) != 0) fails.Add("own advanced at initial tick");
            if (remPc.DyeCycles.Tick(1000) != 0) fails.Add("remote advanced at initial tick");

            // Step through every slot and verify wrap back to slot 0
            ulong t = 1001;
            Vector3 ownC0Slot1 = ownC0Initial;
            for (int step = 0; step < head.DefaultColors.Count; step++)
            {
                int wantIdx = (step + 1) % head.DefaultColors.Count;
                int delay = Math.Max(0, head.ColorDelay(step));
                if (ownPlayer.DyeCycles.Tick(t) != 1 || ownPlayer.DyeCycles.IndexOf(0) != wantIdx)
                    fails.Add($"own step {step} at t={t}: idx={ownPlayer.DyeCycles.IndexOf(0)}, want {wantIdx}");
                if (remPc.DyeCycles.Tick(t) != 1 || remPc.DyeCycles.IndexOf(0) != wantIdx)
                    fails.Add($"remote step {step} at t={t}: idx={remPc.DyeCycles.IndexOf(0)}, want {wantIdx}");

                if (step == 0)
                {
                    ownC0Slot1 = Color0Of(ownCapMat);
                    if (ownC0Slot1.IsEqualApprox(ownC0Initial))
                        fails.Add($"own cap color0 did not change on slot 0 -> 1 ({ownC0Initial})");
                    if (Color0Of(remCapMat).IsEqualApprox(remC0Initial))
                        fails.Add($"remote cap color0 did not change on slot 0 -> 1 ({remC0Initial})");
                }

                // Material must be reused, never rebuilt
                if (!ReferenceEquals(ownCapMat, FirstItemMaterial(ownVisual, MultiItemId)))
                    fails.Add("own cap ShaderMaterial was rebuilt on cycle tick");
                if (!ReferenceEquals(remCapMat, FirstItemMaterial(remVisual, MultiItemId)))
                    fails.Add("remote cap ShaderMaterial was rebuilt on cycle tick");

                // Inside delay: must not advance early
                ulong inside = t + (ulong)delay;
                if (ownPlayer.DyeCycles.Tick(inside) != 0 || ownPlayer.DyeCycles.IndexOf(0) != wantIdx)
                    fails.Add($"own advanced early at t={inside}");
                if (remPc.DyeCycles.Tick(inside) != 0 || remPc.DyeCycles.IndexOf(0) != wantIdx)
                    fails.Add($"remote advanced early at t={inside}");
                t = inside + 1;
            }

            Vector3 ownC0Wrapped = Color0Of(ownCapMat);
            if (!ownC0Wrapped.IsEqualApprox(ownC0Initial))
                fails.Add($"own cap color0 did not wrap back to slot 0: got {ownC0Wrapped}, want {ownC0Initial}");
            if (!Color0Of(remCapMat).IsEqualApprox(remC0Initial))
                fails.Add($"remote cap color0 did not wrap back to slot 0: got {Color0Of(remCapMat)}, want {remC0Initial}");
            if (ownTopMat != null && !Color0Of(ownTopMat).IsEqualApprox(topC0Initial))
                fails.Add("single-colour top changed colour during multi-slot cycle");

            // ModelBuilder.UseInstanceParams (ChaosLightEffect / NodeFade) replaces the surface override material;
            // DyeCycleRig must follow the mesh's current override material instead of writing to the detached copy.
            var ownCapMesh = FirstItemMesh(ownVisual, MultiItemId);
            if (ownCapMesh == null)
                fails.Add("own cap MeshInstance3D not found for UseInstanceParams check");
            else
            {
                ModelBuilder.UseInstanceParams(ownCapMesh);
                var swappedMat = ownCapMesh.GetSurfaceOverrideMaterial(0) as ShaderMaterial;
                if (swappedMat == null || ReferenceEquals(swappedMat, ownCapMat))
                    fails.Add("UseInstanceParams did not replace cap override ShaderMaterial");
                else
                {
                    if (ownPlayer.DyeCycles.Tick(t) != 1 || ownPlayer.DyeCycles.IndexOf(0) != 1)
                        fails.Add($"own failed to advance after UseInstanceParams at t={t}");
                    Vector3 afterSwapC0 = Color0Of(swappedMat);
                    if (!afterSwapC0.IsEqualApprox(ownC0Slot1))
                        fails.Add($"cap color0 froze after UseInstanceParams: got {afterSwapC0}, want {ownC0Slot1}");
                }
            }

            // RemotePc.Free() must drop its DyeCycles reference
            remPc.Free();
            if (remPc.DyeCycles != null)
                fails.Add("RemotePc.Free() left DyeCycles non-null");

            // Taking off the multi-slot cap removes the DyeCycleRig
            equip.Reapply(ownVisual, singleOnly);
            if (EquipApplier.DyeCyclesOf(ownVisual) != null)
                fails.Add("Reapply without multi-slot items left a stale DyeCycleRig");

            GD.Print($"dye cycle check: own+remote 0..{head.DefaultColors.Count - 1}->0 ok (item {MultiItemId}, n={head.DefaultColors.Count}, d0={head.ColorDelay(0)}ms, c0={ownC0Initial}->{ownC0Slot1}->{ownC0Wrapped})");
        }

        // 3. Benchmark: N=10 multi-slot items on screen vs N=0
        var withMulti = new EquipApplier.DyeCycleRig[BenchCharacters];
        var withoutMulti = new EquipApplier.DyeCycleRig[BenchCharacters];
        for (int i = 0; i < BenchCharacters; i++)
        {
            var vM = mb.Build(body, $"BenchM{i}");
            AddChild(vM);
            equip.Apply(vM, body, 1, multiItems);
            withMulti[i] = EquipApplier.DyeCyclesOf(vM);
            if (withMulti[i] == null || withMulti[i].Count != 1)
                fails.Add($"bench multi character {i} missing DyeCycleRig");

            var vS = mb.Build(body, $"BenchS{i}");
            AddChild(vS);
            equip.Apply(vS, body, 1, singleOnly);
            withoutMulti[i] = EquipApplier.DyeCyclesOf(vS);
            if (withoutMulti[i] != null) fails.Add($"single-only character {i} unexpectedly had a DyeCycleRig");
        }

        // Warm-up
        ulong tickMs = 2000;
        for (int f = 0; f < WarmupTicks; f++)
        {
            tickMs += 16;
            for (int i = 0; i < BenchCharacters; i++)
            {
                withMulti[i]?.Tick(tickMs);
                withoutMulti[i]?.Tick(tickMs);
            }
        }

        var sw = new Stopwatch();
        long allocBeforeM = GC.GetAllocatedBytesForCurrentThread();
        int transitionsM = 0;
        sw.Restart();
        for (int f = 0; f < BenchTicks; f++)
        {
            tickMs += 16;   // ~60 fps; triggers 500ms transitions every ~32 frames
            for (int i = 0; i < BenchCharacters; i++)
                if (withMulti[i] != null) transitionsM += withMulti[i].Tick(tickMs);
        }
        sw.Stop();
        long allocM = GC.GetAllocatedBytesForCurrentThread() - allocBeforeM;
        double msPerFrameM = sw.Elapsed.TotalMilliseconds / BenchTicks;

        long allocBeforeS = GC.GetAllocatedBytesForCurrentThread();
        sw.Restart();
        for (int f = 0; f < BenchTicks; f++)
        {
            tickMs += 16;
            for (int i = 0; i < BenchCharacters; i++)
                withoutMulti[i]?.Tick(tickMs);
        }
        sw.Stop();
        long allocS = GC.GetAllocatedBytesForCurrentThread() - allocBeforeS;
        double msPerFrameS = sw.Elapsed.TotalMilliseconds / BenchTicks;

        GD.Print($"dye cycle bench ({BenchTicks} frames): N={BenchCharacters} multi-slot items: {msPerFrameM:F5} ms/frame, {allocM / (double)BenchTicks:F1} B/frame (total {allocM} B, transitions={transitionsM}); N=0: {msPerFrameS:F5} ms/frame, {allocS / (double)BenchTicks:F1} B/frame (total {allocS} B)");

        if (allocM != 0) fails.Add($"N={BenchCharacters} multi-slot tick allocated {allocM} B ({allocM / (double)BenchTicks:F1} B/frame), want 0");
        if (allocS != 0) fails.Add($"N=0 tick allocated {allocS} B, want 0");
        if (transitionsM == 0) fails.Add("benchmark had 0 transitions");
    }
}
