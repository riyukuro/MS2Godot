using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/npc_monologue_stagger.tscn, needs the game data): the idle monologue balloons of npcs added
/// on one frame (a field load) do not all open on the same frame. The client's npc setup from its row (CNpc::vfunc_124
/// @0x141090d60, npcactorandvibrate.cpp:2115) ends with ResetMonologueTimer, which draws each npc's head start (m_nDE4)
/// from its object id; CNpc::UpdateMonologue (:2049) shows the first monologue once m_nDE0 + m_nDE4 reaches
/// MonologueInterval + MonologueRandom. With every head start left at the constructor's 0 the whole field spoke at
/// once. The layer is ticked at a fixed 60 fps for one full Interval + Random; each npc whose balloon opened must have
/// opened by then, and the opens must fall on more than one frame. Quits with 0 when it holds, else 1.
/// </summary>
public partial class NpcMonologueStaggerCheck : Node3D
{
    const int Wanted = 8;

    public override async void _Ready()
    {
        try
        {
            var packs = PackSet.Shared(Settings.DataDir);
            var constants = FieldContents.Constants(packs);
            AddChild(new Camera3D { Current = true, Position = new Vector3(0, 300, 600) });
            var talk = new NpcTalk(packs, new List<FieldNpcs.Placed>(), null, constants);
            var scripts = talk.ScriptTable ?? throw new InvalidOperationException("no npc scripts");
            var table = NpcTable.For(packs);
            // friendly npcs whose kind-9 monologues always pick one (a first roll of 99 passes), so every timer that runs out
            // opens a balloon
            var placed = new List<FieldNpcs.Placed>();
            for (int id = 11000001; id < 11010000 && placed.Count < Wanted; id++)
            {
                var row = table.Find(id);
                if (row == null || row.Friendly == 0 || scripts.PickMonologue(id, 9, Always) == null) continue;
                var root = new Node3D { Name = $"Npc{id}", Position = new Vector3(placed.Count * 100, 0, 0) };
                var body = new Node3D { Name = "Body" };
                root.AddChild(body);
                AddChild(root);
                placed.Add(new FieldNpcs.Placed { Row = row, Root = root, Body = body });
            }
            if (placed.Count < 3) throw new InvalidOperationException($"only {placed.Count} npcs with monologues");
            var layer = new NpcEmoticons(FieldContents.Ui(packs), constants, talk, placed);
            AddChild(layer);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (layer.Balloons == null) throw new InvalidOperationException("the balloon movie did not load");
            int intervalMs = (int)(constants.Float("MonologueInterval", 0) * 1000f), randomMs = (int)(constants.Float("MonologueRandom", 0) * 1000f);
            const int frameMs = 16;     // (int)(1 / 60 s * 1000), FUN_14028d260's truncation
            int frames = (intervalMs + randomMs) / frameMs + 2;
            var firstOpen = new Dictionary<int, int>();
            for (int f = 1; f <= frames; f++)
            {
                layer._Process(1.0 / 60);
                foreach (var (objectId, e) in layer.Balloons.Entities)
                    if (e.Active && !firstOpen.ContainsKey(objectId)) firstOpen[objectId] = f;
            }
            var opens = firstOpen.Values.OrderBy(x => x).ToList();
            int distinct = opens.Distinct().Count();
            GD.Print($"npc monologue stagger: {placed.Count} npcs, interval {intervalMs} ms + random {randomMs} ms, {frames} frames;"
                + $" first opens at frames [{string.Join(",", opens)}], {distinct} distinct");
            string fail = randomMs == 0 ? null                                    // no MonologueRandom: the client has no stagger either
                : opens.Count < 3 ? $"only {opens.Count} balloons opened"
                : distinct < 2 ? $"all {opens.Count} balloons opened on frame {opens[0]}"
                : null;
            GD.Print($"npc monologue stagger: {(fail == null ? "ok" : "FAIL " + fail)}");
            GetTree().Quit(fail == null ? 0 : 1);
        }
        catch (Exception e) { GD.PrintErr($"npc monologue stagger: {e}"); GetTree().Quit(1); }
    }

    static uint Always() => 99;
}
