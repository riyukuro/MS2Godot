using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/npc_emoticons_frame.tscn, needs the game data): the npc emoticon layer's frame on a field
/// with no npcs allocates under <see cref="Bound"/> bytes. Its projections were local functions over the frame's layer
/// flags (a closure and two delegates every frame), its PC walks went through a SortedDictionary (a stack each walk) and
/// the field lookup converted the group name each frame until a field is in. Quits with 0 when it holds, else 1.
/// </summary>
public partial class NpcEmoticonsFrameCheck : Node3D
{
    const long Bound = 32;

    public override async void _Ready()
    {
        try
        {
            var packs = PackSet.Shared(Settings.DataDir);
            AddChild(new Camera3D { Current = true, Position = new Vector3(0, 300, 600) });
            var layer = new NpcEmoticons(FieldContents.Ui(packs), FieldContents.Constants(packs), null, new List<FieldNpcs.Placed>());
            AddChild(layer);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (layer.Controller == null) throw new InvalidOperationException("the emoticon movie did not load");
            for (int i = 0; i < 30; i++) layer._Process(1.0 / 60);
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300; i++) layer._Process(1.0 / 60);
            long per = (GC.GetAllocatedBytesForCurrentThread() - b0) / 300;
            GD.Print($"npc emoticons frame: {per} B a frame");
            bool ok = per < Bound;
            GD.Print($"npc emoticons frame: {(ok ? "ok" : $"FAIL a frame allocates {per} B")}");
            GetTree().Quit(ok ? 0 : 1);
        }
        catch (Exception e) { GD.PrintErr($"npc emoticons frame: {e}"); GetTree().Quit(1); }
    }
}
