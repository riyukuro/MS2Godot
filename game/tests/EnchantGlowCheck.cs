using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Net.Packets;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/enchant_glow.tscn) of the enchant glow (CEquipItem::FUN_1411dd280, equipitem.cpp:499-518;
/// CEquipModel::FUN_141200230 / FUN_141203830, equipmodel.cpp:546-559, 1284-1320) and the option toggle over the field's
/// characters (worldservice_1.cpp:7271-7292):
/// <list type="bullet">
/// <item>a weapon enchanted to 13 hangs its glow on the weapon's Point01 node; one at 3 hangs none;</item>
/// <item>the option off takes every glow off, on puts it back; an applier that does not show the glow (a dialog's avatar)
/// hangs none;</item>
/// <item>20 toggles leave the engine's node count where it was;</item>
/// <item>12 characters with glowing weapons: no managed bytes per frame more with the glow than without.</item>
/// </list>
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class EnchantGlowCheck : Node
{
    public override async void _Ready()
    {
        var fails = new List<string>();
        try { await Run(fails); }
        catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"enchant glow: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static EquipItem Weapon(int id, int enchant) => new() { Id = id, Uid = id, Slot = EquipSlot.RH, Enchant = new ItemEnchant { Level = enchant } };

    async System.Threading.Tasks.Task Run(List<string> fails)
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var mb = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var md = mb.LoadModel("male/m_body.nif");
        var applier = new EquipApplier(packs, mb) { EnchantGlow = true };
        EquipApplier.EnchantEffectShown = () => true;

        // the first weapons of each one-handed and two-handed prefix that hang a glow at 13
        var weapons = new List<int>();
        var tried = 0;
        foreach (int prefix in Enumerable.Range(130, 30))
        {
            string entry = $"itemmodel/{prefix}.xml";
            IEnumerable<int> ids = packs.Exists("Xml", entry)
                ? PackXml.Parse(packs.Read("Xml", entry)).Descendants("ItemModel").Select(e => (int)e.Attribute("id"))
                : Ms2.Formats.World.PerFileTable.ItemModels(packs, prefix)?.Descendants("ItemModel").Select(e => (int)e.Attribute("id")) ?? Enumerable.Empty<int>();
            foreach (int id in ids.Where(i => i / 100000 == prefix).Take(4))
            {
                tried++;
                var probe = mb.Build(md, "Male"); AddChild(probe);
                applier.Apply(probe, md, 0, new[] { Weapon(id, 13) });
                if (applier.GlowNodes(probe) > 0) { weapons.Add(id); probe.Free(); break; }
                probe.Free();
            }
            if (weapons.Count >= 6) break;
        }
        GD.Print($"enchant glow: {weapons.Count} glowing weapons of {tried} tried: {string.Join(" ", weapons)}; glows hung {applier.EnchantGlows}, left out {applier.EnchantGlowsOpen}");
        if (weapons.Count == 0) { fails.Add($"no weapon of {tried} hangs an enchant glow at level 13"); return; }

        int w = weapons[0];
        var v = mb.Build(md, "Male"); AddChild(v);
        applier.Apply(v, md, 0, new[] { Weapon(w, 13) });
        await Settle();
        var glows = v.FindChildren("itemenchant_RH", "", true, false);
        if (glows.Count == 0) fails.Add($"weapon {w} at 13: no itemenchant_RH node");
        foreach (var g in glows)
        {
            if (g.GetParent() is not MeshInstance3D and not Skeleton3D) fails.Add($"glow node under {g.GetParent()?.GetType().Name}, not the weapon");
            if (g.GetChildCount() == 0) fails.Add("glow node holds no effect");
        }

        applier.Reapply(v, new[] { Weapon(w, 3) }, EquipSlot.RH); await Settle();
        if (applier.GlowNodes(v) != 0) fails.Add($"weapon {w} at 3: {applier.GlowNodes(v)} glow nodes, want none (no grade below 5)");
        applier.Reapply(v, new[] { Weapon(w, 15) }, EquipSlot.RH); await Settle();
        if (applier.GlowNodes(v) == 0) fails.Add($"weapon {w} put on again at 15: no glow");

        applier.RefreshEnchantGlow(v, false); await Settle();
        if (applier.GlowNodes(v) != 0 || v.FindChildren("itemenchant_*", "", true, false).Count != 0) fails.Add("option off: a glow stays");
        applier.RefreshEnchantGlow(v, true); await Settle();
        if (applier.GlowNodes(v) == 0) fails.Add("option on again: no glow");

        var avatar = new EquipApplier(packs, mb);
        var a = mb.Build(md, "Male"); AddChild(a);
        avatar.Apply(a, md, 0, new[] { Weapon(w, 13) }); await Settle();
        if (avatar.GlowNodes(a) != 0) fails.Add("an applier without EnchantGlow hung a glow");
        a.Free();

        GC.Collect(); GC.WaitForPendingFinalizers(); await Settle();
        int nodes0 = (int)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
        for (int i = 0; i < 20; i++) { applier.RefreshEnchantGlow(v, i % 2 == 1); await Settle(); }
        GC.Collect(); GC.WaitForPendingFinalizers(); await Settle();
        int nodes1 = (int)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
        if (nodes1 != nodes0) fails.Add($"engine node count {nodes0} -> {nodes1} after 20 toggles");
        v.Free();

        // 12 characters, each with a glowing weapon
        var crowd = new List<Node3D>();
        for (int i = 0; i < 12; i++)
        {
            var c = mb.Build(md, "Male"); AddChild(c);
            c.Position = new Vector3(i * 2f, 0, 0);
            applier.Apply(c, md, 0, new[] { Weapon(weapons[i % weapons.Count], 5 + i % 11) });
            crowd.Add(c);
        }
        await Settle();
        int crowdGlows = crowd.Sum(applier.GlowNodes);
        int glowSubtree = crowd.Sum(c => c.FindChildren("itemenchant_*", "", true, false).Sum(g => Count(g)));
        await Measure(240);     // the crowd's first frames are not the glow's
        double bytesOn = await Measure(240);
        foreach (var c in crowd) applier.RefreshEnchantGlow(c, false);
        await Settle();
        double bytesOff = await Measure(240);
        GD.Print($"enchant glow: 12 characters, {crowdGlows} glow nodes ({glowSubtree} nodes under them); " +
                 $"managed {bytesOn:F1} B/frame with the glow, {bytesOff:F1} B/frame without (the check's own awaits)");
        if (bytesOn > bytesOff + 1) fails.Add($"the glow allocates per frame: {bytesOn:F1} B/frame against {bytesOff:F1}");
        if (crowdGlows < 12) fails.Add($"12 characters hung {crowdGlows} glows");
        foreach (var c in crowd) c.Free();
    }

    /// <summary>The main thread's managed bytes per frame over <paramref name="frames"/> frames (the frame time is the live
    /// frame probe's: a headless frame waits for its cap).</summary>
    async System.Threading.Tasks.Task<double> Measure(int frames)
    {
        for (int i = 0; i < 30; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        long b0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < frames; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        long b1 = GC.GetAllocatedBytesForCurrentThread();
        return (b1 - b0) / (double)frames;
    }

    static int Count(Node n) { int c = 1; foreach (var ch in n.GetChildren()) c += Count(ch); return c; }

    async System.Threading.Tasks.Task Settle()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}
