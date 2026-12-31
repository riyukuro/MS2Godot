using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Scene check (res://tests/drop_item_look.tscn, needs a renderer) that a dropped item in one draw (DropItemDraw) looks as its model's
/// own meshes do: two layers take the same drops, a pile and a row of every grade, and run the same time; at several times of the bob
/// and the turn, seen from several sides, and while half of them fade, the picture with the one is held against the picture with
/// the other. Prints the draw calls of both; on Forward+ the one draw must take less than a tenth. "--shots folder" keeps the pictures. Quits with 0 when all hold, else 1.
/// </summary>
public partial class DropItemLookCheck : Node3D
{
    const int Pile = 60, Row = 12, First = 1000;
    const float Step = 1f / 60;
    static readonly float[] Times = { 0.3f, 0.3f, 2.1f, 2.6f, 3.75f, 4.9f, 5.2f, 6.9f };   // the first is in the throw
    const float FadeAt = 7f, FadeShot = 7.2f;   // both pictures of the fade
    static readonly Vector3 PileAt = new(-2500, 0, 0);

    readonly DropLayer[] layers = new DropLayer[2];   // the models' meshes, the one draw
    readonly Image[] shots = new Image[2];
    readonly ulong[] draws = new ulong[2];
    readonly List<string> fails = new();
    Camera3D camera;
    float time;
    bool apart;
    int shot, waited, side;
    ulong empty;

    static string Arg(string name) => Array.IndexOf(TestHooks.Args(), name) is >= 0 and var i ? TestHooks.Args()[i + 1] : null;

    void Want(bool ok, string what) { if (!ok) fails.Add(what); }

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        GlowPass.Wanted = false;
        FieldShadows.Begin(packs, 0);
        FieldShadows.ApplyLevel(packs, Arg("--shadows")?.ToInt() ?? 2);
        RendererSettings.SetDisplayColours(GetViewport(), true);
        // a day with every term of the light and the height fog in it
        RenderingServer.GlobalShaderParameterSet("ms2_ambient", new Vector3(0.25f, 0.3f, 0.35f));
        RenderingServer.GlobalShaderParameterSet("ms2_sun_color", new Vector3(0.7f, 0.65f, 0.5f));
        RenderingServer.GlobalShaderParameterSet("ms2_sun_ambient", new Vector3(0.1f, 0.12f, 0.2f));
        RenderingServer.GlobalShaderParameterSet("ms2_sun_dir", new Vector3(-0.4f, -0.8f, -0.45f).Normalized());
        RenderingServer.GlobalShaderParameterSet("ms2_env_tone", new Vector3(0.9f, 0.8f, 0.7f));
        AddChild(camera = new Camera3D { Far = 1800, Current = true });
        AddChild(new DirectionalLight3D { ShadowEnabled = true, RotationDegrees = new Vector3(-60, 30, 0) });
        var body = new StaticBody3D { CollisionLayer = 1, CollisionMask = 0, Position = new Vector3(0, -5, 0) };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(9000, 10, 4000) } });
        AddChild(body);
        AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(9000, 4000) }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.5f, 0.45f, 0.3f) } });
        var field = new FieldStub(packs);
        AddChild(field);
        var icons = packs.List("Resource/Image").Where(static n => n.StartsWith("item/", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).Order().Take(8).ToArray();
        for (int i = 0; i < layers.Length; i++)
        {
            layers[i] = new DropLayer(field, new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs), 1, static _ => true, static _ => false, d => icons.Length == 0 ? null : icons[d.ObjectId % icons.Length]);
            layers[i].SetProcess(false);
        }
        LookFrom(0);
    }

    // the even shots are of the items that stand apart, the odd ones of the pile
    void LookFrom(int from)
    {
        side = from;
        apart = from % 2 == 0;
        var at = apart ? Vector3.Zero : PileAt;
        camera.Position = at + new Vector3(0, 500, 0) + new Vector3(0, 0, 620).Rotated(Vector3.Up, from * 1.1f);
        camera.LookAt(at + new Vector3(0, 60, 0));
    }

    void Fill()
    {
        for (int l = 0; l < layers.Length; l++)
        {
            DropLayer.MeshByMesh = l == 0;
            long bytes = System.GC.GetAllocatedBytesForCurrentThread(), t = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < Pile + Row; i++)
                layers[l].Add(new FieldAddItem
                {
                    ObjectId = First + i, ItemId = 20000001, Amount = 1, Rarity = (short)(1 + i % 6), OwnerType = 2, FixedThrow = i >= Pile,
                    Position = i < Pile ? new System.Numerics.Vector3(PileAt.X, 0, 0) : new System.Numerics.Vector3(-300 + (i - Pile) % 4 * 200, 200 - (i - Pile) / 4 * 200, 0),
                });
            GD.Print($"drop item look: {Pile + Row} items {(l == 0 ? "of the models' meshes" : "of one draw")} in {System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds:0.0} ms, {(System.GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024} KB");
        }
        DropLayer.MeshByMesh = false;
    }

    void Show(int which) { for (int l = 0; l < layers.Length; l++) layers[l].Visible = l == which; }

    void RunTo(float until)
    {
        for (; time < until - Step / 2; time += Step) foreach (var l in layers) l._Process(Step);
    }

    float At(int i) => i < Times.Length ? Times[i] : FadeShot;

    int state = -20;   // the shot's step: the empty field, then per time the layers by turns

    public override void _Process(double delta)
    {
        state++;
        if (state < 0) return;
        if (state == 0)
        {
            empty = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
            Fill();
            waited = 0; shot = 0;
            RunTo(At(0));
            Show(0);
            return;
        }
        // two frames for a change to be on the screen
        if (++waited % 4 != 0) return;
        int l = waited / 4 - 1;
        shots[l] = GetViewport().GetTexture().GetImage();
        draws[l] = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame) - empty;
        if (l == 0) { Show(1); return; }
        waited = 0;
        Compare();
        if (++shot > Times.Length + 1) { End(); return; }
        if (shot == Times.Length)
        {
            RunTo(FadeAt);
            foreach (var layer in layers) for (int i = 0; i < Pile + Row; i += 2) layer.OnRemovePacket(First + i);
        }
        RunTo(At(shot));
        LookFrom(shot);
        Show(0);
    }

    void Compare()
    {
        byte[] a = Rgb(shots[0]), b = Rgb(shots[1]);
        int most = 0, off = 0, over = 0;
        long sum = 0;
        for (int i = 0; i < a.Length; i += 3)
        {
            int d = Math.Max(Math.Abs(a[i] - b[i]), Math.Max(Math.Abs(a[i + 1] - b[i + 1]), Math.Abs(a[i + 2] - b[i + 2])));
            most = Math.Max(most, d); sum += d;
            if (d > 2) off++;
            if (d > 16) over++;
        }
        GD.Print($"drop item look: {time:0.00} s, {(apart ? "apart" : "the pile")}, side {side}: {draws[0]} draws, in one {draws[1]}; the pictures differ by at most {most}, mean {sum / (a.Length / 3.0):0.0000}; {off} pixels by more than 2, {over} by more than 16");
        // apart the items are the same but for the edges' rounding, and one whose panel's sort key is the icon's to the last digit; in the pile the client's own order of panels of different items
        // that stand in each other is by single panels, and here by an item's sides
        if (apart) Want(over <= 300 && off <= 1500, $"{off} pixels differ, {over} of them much, at {time:0.00} s");
        else Want(sum / (a.Length / 3.0) < 1.5, $"the pile differs by {sum / (a.Length / 3.0):0.00} at {time:0.00} s");
        // the other renderers draw equal meshes one by one, so there the number says nothing
        if (RenderingServer.GetCurrentRenderingMethod() == "forward_plus") Want(draws[0] > draws[1] * 10, $"{draws[1]} draws in one against {draws[0]} at {time:0.00} s");
        if (Arg("--shots") is { } dir) for (int l = 0; l < 2; l++) shots[l].SavePng($"{dir}/look-{shot}-{l}.png");
    }

    static byte[] Rgb(Image i) { i.Convert(Image.Format.Rgb8); return i.GetData(); }

    void End()
    {
        foreach (var f in fails) GD.PrintErr("drop item look: " + f);
        GD.Print(fails.Count == 0 ? "drop item look: OK" : "drop item look: FAIL");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
