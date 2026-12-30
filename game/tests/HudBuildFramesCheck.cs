using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/hud_build_frames.tscn) that the game scene opened behind setup's cover (Field.SetupCover) builds
/// its HUD over several frames, with nothing of it running and the field's load waiting until it is whole, and that this gives the
/// same nodes in the same order as the build in one go. It opens hud.tscn once without the cover and once with it. Before, the
/// whole HUD was built in one frame and the window stood still for it. Quits with 0 when it holds, 1 when not, 2 when a load
/// does not end in time.
/// </summary>
public partial class HudBuildFramesCheck : Node
{
    const double LoadSeconds = 280;
    const int LeastFrames = 1;       // frames that came while it was built: none in one go
    const int SettleFrames = 60;     // the movies make their nodes in their first frames
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(), gap = new();
    List<string> whole, pieces;
    bool covered, ran, early;
    int frames, settled;
    double longest;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        CallDeferred(MethodName.Move);   // stay on the root across the scene changes
    }

    void Move()
    {
        var root = GetTree().Root;
        GetParent().RemoveChild(this);
        root.AddChild(this);
        GetTree().ChangeSceneToFile("res://ui/hud.tscn");
        gap.Start();
    }

    public override void _Process(double delta)
    {
        if (!gap.IsRunning) return;
        if (clock.Elapsed.TotalSeconds > LoadSeconds) { GD.Print("hud build: FAIL a load did not end"); Quit(2); return; }
        double ms = gap.Elapsed.TotalMilliseconds;
        gap.Restart();
        if (GetTree().CurrentScene is not Ui.HudScene hud) return;
        if (Ui.HudScene.Building)
        {
            if (frames++ > 0) longest = Math.Max(longest, ms);
            ran |= hud.CanProcess();
            early |= Field.LoadComplete;
            return;
        }
        if (!Field.LoadComplete || hud.PortraitComes || settled++ < SettleFrames) return;     // the portrait comes after the rest
        settled = 0;
        // the nodes of the HUD itself; the field's own come and go with its npcs
        var nodes = hud.GetChildren().Where(static n => n is not Field).SelectMany(static n => Tree(n, 0)).ToList();
        if (whole == null)
        {
            whole = nodes;
            if (frames > 0) { GD.Print("hud build: FAIL built over frames without setup's cover"); Quit(1); return; }
            Field.SetupCover = static _ => { };
            Ui.HudScene.BuildBudgetMs = 1;      // a fast PC builds it all within the game's own budget
            covered = true;
            var empty = new PackedScene();
            var node = new Node();
            empty.Pack(node);
            node.Free();
            GetTree().ChangeSceneToPacked(empty);     // the first field goes before the second one comes
            GetTree().CreateTimer(1).Timeout += () => GetTree().ChangeSceneToFile("res://ui/hud.tscn");
            return;
        }
        if (!covered || pieces != null) return;
        pieces = nodes;
        SetProcess(false);
        int at = Enumerable.Range(0, Math.Min(whole.Count, pieces.Count)).FirstOrDefault(i => whole[i] != pieces[i], -1);
        bool same = at < 0 && whole.Count == pieces.Count;
        GD.Print($"hud build: {frames} frames, longest {longest:0} ms, {pieces.Count} nodes");
        if (!same) GD.Print($"hud build: other nodes than in one go: {whole.Count} there, the first other one {(at < 0 ? "after the shorter list" : whole[at] + " / " + pieces[at])}");
        if (ran) GD.Print("hud build: the HUD ran before it was whole");
        if (early) GD.Print("hud build: the field was loaded before the HUD was whole");
        bool ok = same && !ran && !early && frames >= LeastFrames && hud.CanProcess();
        GD.Print(ok ? "hud build: ok" : "hud build: FAIL");
        Quit(ok ? 0 : 1);
    }

    static IEnumerable<string> Tree(Node n, int depth)
    {
        yield return new string(' ', depth) + n.GetType().Name + (n.Name.ToString().StartsWith('@') ? "" : " " + n.Name);     // the engine's own names count on
        if (depth < 3)
            foreach (var c in n.GetChildren())
                foreach (var line in Tree(c, depth + 1)) yield return line;
    }

    void Quit(int code)
    {
        Field.SetupCover = null;
        GetTree().Quit(code);
    }
}
