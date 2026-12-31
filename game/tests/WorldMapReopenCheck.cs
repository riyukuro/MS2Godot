using System.Reflection;
using Godot;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/world_map_reopen.tscn): a repeat open of a recently closed window reads and decodes no
/// image again, even after a collection, because the UI's recent images (<see cref="UiAssets.RecentImageBytes"/>) keep
/// what the closed movie drew. On the HUD (offline) it opens the world map, waits until its tiles are drawn, closes it,
/// collects, and opens it again: the second open makes no archive read on the main thread, no read on the read-ahead
/// worker and no decode. Quits with 0 when that holds, else 1.
/// </summary>
public partial class WorldMapReopenCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);   // a headless window is 64x64
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new WorldMapReopenDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

/// <summary>The check's driver, at the tree root so it outlives the scene change to the HUD.</summary>
public partial class WorldMapReopenDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    HudScene hud;
    UiAssets assets;
    int stage, wait, still, lastDecodes;
    int reads, workerReads, decodes, firstDecodes;
    readonly ulong startMs = Time.GetTicksMsec();

    static object Get(object o, string name) => o?.GetType().GetField(name, Private)?.GetValue(o);
    void Toggle() => hud.GetType().GetMethod("ToggleWorldMap", Private)!.Invoke(hud, null);

    void Finish(bool ok, string what)
    {
        GD.Print("world map reopen: " + (ok ? "ok " : "FAIL ") + what);
        GetTree().Quit(ok ? 0 : 1);
        SetProcess(false);
    }

    // the pictures a worker decodes count as well as those of the main thread
    int Decodes => assets.ImageDecodes + assets.ImagesSoon;

    // the open's tiles are drawn: 60 frames on, and no decode for the last 30
    bool Drawn()
    {
        if (Decodes != lastDecodes) { lastDecodes = Decodes; still = 0; }
        return ++wait >= 60 && ++still >= 30;
    }

    void Mark() { reads = assets.ImageArchiveReads; workerReads = assets.ImageWorkerReads; decodes = Decodes; }

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 300_000) { Finish(false, $"timed out at stage {stage}"); return; }
        switch (stage)
        {
            case 0:
                if (GetTree().CurrentScene is not HudScene h || !Field.LoadComplete) return;
                if (++wait < 30) return;
                hud = h; wait = 0;
                assets = (UiAssets)Get(hud, "assets");
                Mark();
                Toggle();
                stage = 1;
                return;
            case 1:
                if (!hud.WorldMapOpenScripted()) { if (++wait > 600) Finish(false, "the world map did not open"); return; }
                if (!Drawn()) return;
                firstDecodes = Decodes - decodes;
                if (firstDecodes == 0) { Finish(false, "the first open decoded no image"); return; }
                hud.CloseWorldMapScripted();
                wait = 0; stage = 2;
                return;
            case 2:
                if (Get(hud, "worldMap") != null) { if (++wait > 600) Finish(false, "the world map did not unload"); return; }
                System.GC.Collect(); System.GC.WaitForPendingFinalizers(); System.GC.Collect();
                Mark();
                Toggle();
                wait = 0; still = 0; stage = 3;
                return;
            case 3:
                if (!hud.WorldMapOpenScripted()) { if (++wait > 600) Finish(false, "the world map did not open again"); return; }
                if (!Drawn()) return;
                int r = assets.ImageArchiveReads - reads, w = assets.ImageWorkerReads - workerReads, d = Decodes - decodes;
                Finish(r == 0 && w == 0 && d == 0, $"first open {firstDecodes} decodes; repeat open after a collection: {r} archive reads, {w} worker reads, {d} decodes; recent images {assets.RecentImageBytesHeld / 1048576.0:F1} MB");
                return;
        }
    }
}
