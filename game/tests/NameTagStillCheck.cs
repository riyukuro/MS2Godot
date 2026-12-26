using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2Godot.Net;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/name_tag_still.tscn): the name tags of players and npcs that stand still before a still camera are
/// not written again each frame, and every step that moves one is followed at once: a step of one body, a turn of the camera, a
/// body behind the camera and back, one that fades with its distance, the hidden layer, a zoom, a mount, another window size. After each step every tag is where a
/// layer built new for it has it. Run once per data set (MS2_DATA). Quits with 0 when all hold, else 1.
/// </summary>
public partial class NameTagStillCheck : Node3D
{
    readonly List<string> fails = new();
    readonly List<Node3D> bodies = new(), models = new();
    PackSet packs;
    NpcRow npcRow;
    LiveNameTags tags;
    Movement.RideData mount;   // under the first body
    int steps;

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        foreach (var r in NpcTable.For(packs).Rows) if (r.Nametag && !string.IsNullOrEmpty(r.Name)) { npcRow = r; break; }
        var camera = new Camera3D { Current = true, Position = new Vector3(0, 200, 900), Near = 1, Far = 20000 };
        AddChild(camera);
        for (int i = 0; i < 6; i++)
        {
            var body = new Node3D { Position = new Vector3(i * 120 - 300, 0, i * 40) };
            AddChild(body);
            var model = new Node3D { Name = "Model" };
            body.AddChild(model);
            bodies.Add(body); models.Add(model);
        }
        tags = Layer();
        tags._Process(0.016);
        Step("built", () => { }, 0, 0);
        Step("one body steps", () => bodies[2].Position += new Vector3(30, 0, 0), 1, 2);
        Step("the camera turns", () => camera.RotateY(0.1f), 6, 12);
        Step("one goes behind the camera", () => bodies[1].Position = new Vector3(0, 0, 4000), 1, 1);
        Step("and comes back", () => bodies[1].Position = new Vector3(0, 0, 0), 2, 3);
        Step("one far away", () => bodies[4].Position = new Vector3(0, 0, -1500), 1, 3);
        Step("one near again", () => bodies[4].Position = new Vector3(60, 0, 60), 1, 3);
        // what moves every tag though nobody moves
        Step("the camera zooms", () => camera.Fov = 50, 6, 12);
        Step("the camera's own offset", () => camera.HOffset = 40, 6, 12);
        Step("a mount lifts one", () => tags.Ride(bodies[0], mount = new Movement.RideData { Id = 1, NameTagOffsetY = -60 }), 1, 1);
        Step("a mount that hides it", () => tags.Ride(bodies[0], mount = new Movement.RideData { Id = 1, NameTagHide = true }), 1, 1);
        Step("off the mount", () => tags.Ride(bodies[0], mount = null), 2, 3);
        Step("a talk hides the layer", () => Ui.MovieLayerHost.Layers.EnterTalk(), 6, 6);
        Step("the camera turns behind it", () => camera.RotateY(-0.05f), 0, 0);
        Step("the talk ends", () => Ui.MovieLayerHost.Layers.LeaveTalk(), 12, 18);
        Step("another window size", () => { GetWindow().Size = new Vector2I(1600, 1200); tags.Resize(GetViewport().GetVisibleRect().Size); }, 6, 12);
        foreach (var f in fails) GD.Print("name tag still: FAIL " + f);
        GD.Print($"name tag still: {(fails.Count == 0 ? "ok" : "FAIL")}, {steps} steps");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    LiveNameTags Layer()
    {
        var layer = new LiveNameTags(packs);
        AddChild(layer);
        for (int i = 0; i < bodies.Count; i++)
        {
            if (i == 5 && npcRow != null) layer.AddNpc(bodies[i], models[i], npcRow);
            else layer.AddPc(bodies[i], models[i], "Model", new FieldAddUser { ObjectId = i + 1, User = new UserBlock { CharacterId = i + 10, Name = "Name" + i, Level = 50 } }, false);
        }
        if (mount != null) layer.Ride(bodies[0], mount);
        return layer;
    }

    /// <summary>What <paramref name="change"/> writes in one frame, then nothing for 30 frames, and all as in a new layer.</summary>
    void Step(string name, Action change, int atLeast, int atMost)
    {
        steps++;
        change();
        int before = tags.Writes;
        tags._Process(0.016);
        int wrote = tags.Writes - before;
        if (wrote < atLeast || wrote > atMost) fails.Add($"{name}: {wrote} writes, expected {atLeast} to {atMost}");
        before = tags.Writes;
        for (int i = 0; i < 30; i++) tags._Process(0.016);
        if (tags.Writes != before) fails.Add($"{name}: {tags.Writes - before} writes in 30 still frames");
        var fresh = Layer();
        fresh._Process(0.016);
        for (int i = 0; i < bodies.Count; i++)
        {
            var (pa, va, ma) = Of(tags.TagNode(bodies[i])); var (pb, vb, mb) = Of(fresh.TagNode(bodies[i]));
            if (va != vb || va && (pa != pb || ma != mb)) fails.Add($"{name}: tag {i} is {va} {pa} {ma}, a new layer's {vb} {pb} {mb}");
        }
        fresh.Free();
    }

    static (Vector2, bool, Color) Of(CanvasItem n) => (n is Node2D d ? d.Position : ((Control)n).Position, n.Visible, n.Modulate);
}
