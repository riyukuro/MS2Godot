using System;
using System.Text.Json.Nodes;
using Godot;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2Godot.Ui;
using FlashPlayer = Ms2.Avm2.Flash.Player;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/nine_sync_alloc.tscn, needs the game data for the view's assets): a scale-9 sprite drawn
/// at twice its size, a sprite in it and a symbol shape in that, where every sync walks the grid sprite, the sprite and
/// the shape again (their alpha changes, which leaves the grid as it was). The scale-9 contexts and the shape's content key are
/// not made again when their values stay (they were new objects every sync): each sync stays under <see cref="Bound"/>
/// bytes and the shape keeps its node. A grid sprite scaled again still gives the shape a new node. Quits with 0 when all hold, else 1.
/// </summary>
public partial class NineSyncAllocCheck : Node
{
    const long Bound = 64;

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { GD.PrintErr($"nine sync alloc: {e}"); GetTree().Quit(1); }
    }

    async System.Threading.Tasks.Task Run()
    {
        var fails = new System.Collections.Generic.List<string>();
        void Is(bool ok, string what) { if (!ok) fails.Add(what); }
        var assets = new UiAssets(PackSet.Shared(Settings.DataDir));
        var rt = new Runtime();
        var layout = new JsonObject { ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 }, ["symbols"] = new JsonObject(), ["root"] = new JsonObject() };
        var player = new FlashPlayer(rt, layout);
        player.Start();
        var view = new As3View(player, assets) { AutoPlay = false };
        AddChild(view);

        AsSprite Sprite(string name, AsContainer parent)
        {
            var s = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
            s.name = name;
            parent.addChild(s);
            return s;
        }
        var grid = Sprite("grid", player.Stage);
        grid.Symbol = new JsonObject
        {
            ["scale9"] = new JsonObject { ["x"] = 4.0, ["y"] = 4.0, ["w"] = 32.0, ["h"] = 12.0 },
            ["bounds"] = new JsonObject { ["x"] = 0.0, ["y"] = 0.0, ["w"] = 40.0, ["h"] = 20.0 },
        };
        grid.scaleX = 2;
        var kid = Sprite("kid", grid);
        kid.x = 3;
        var shape = (AsShape)rt.GetClass("flash.display.Shape").Construct();
        shape.name = "shape";
        shape.Symbol = new JsonObject { ["paths"] = new JsonArray(new JsonObject { ["pts"] = new JsonArray(0.0, 0.0, 40.0, 0.0, 40.0, 20.0, 0.0, 20.0), ["fill"] = "#ff0000" }) };
        shape.Scope = new SymbolScope { Key = "t", Layout = layout };
        kid.addChild(shape);
        view.Sync();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Node Content() => view.FindChild("shape", true, false)?.GetChildOrNull<Node>(0);
        var first = Content();
        Is(first is ShapeNode { Nine: not null }, "the shape is not drawn through the grid");

        void Round(int i) { double a = i % 2 == 0 ? 0.5 : 1; grid.alpha = a; kid.alpha = a; shape.alpha = a; view.Sync(); }
        bool checks = view.Checks;
        view.Checks = false;                                      // the full check sync allocates by design
        for (int i = 0; i < 20; i++) Round(i);
        long b0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) Round(i);
        long per = (GC.GetAllocatedBytesForCurrentThread() - b0) / 200;
        view.Checks = checks;
        GD.Print($"nine sync alloc: {per} B/sync");
        Is(per < Bound, $"a sync under a grid allocates {per} B");
        Is(Content() == first, "the shape's node was made again with the grid unchanged");

        grid.scaleX = 3;
        view.Sync();
        Is(Content() != first && Content() is ShapeNode { Nine.Sx: 3 }, "a grid scaled again kept the shape's old node");

        GD.Print($"nine sync alloc: {(fails.Count == 0 ? "ok" : "FAIL " + string.Join("; ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
