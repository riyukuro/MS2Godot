using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using Godot;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2Godot.Ui;
using FlashPlayer = Ms2.Avm2.Flash.Player;

namespace Ms2Godot.Tests;

/// <summary>
/// Scene check (res://tests/press_routing.tscn, headless or on a display; needs the game data for the views' assets): which movie a press goes to.
/// The client's dialogs are clips of one movie, so a press is the top entity's under the press itself. Two
/// <see cref="As3View"/>s (two dialogs of ours) and a game node under them take presses through the viewport's own input routing:
/// a press at a point of the lower dialog reaches it though the upper dialog's 50 ms sample of the cursor (MouseOverUi) still says
/// "over" (the cursor left it a moment ago), and a press at a point of the upper dialog reaches it though its sample says "not over"
/// (the cursor came in a moment ago). The game is not a view: like CMouseController it reads the UI movie's sampled flag
/// (<see cref="As3View.AnyMouseOverUi"/>) at the press and the release (<see cref="Ms2.Ui.MouseReleaseGate"/>), so a press at no
/// dialog is still held from it while the sample says "over", and a press taken while the sample says "not over" walks on its
/// release though a dialog took the press. Quits with 0 when all hold, else 1.
/// </summary>
public partial class PressRoutingCheck : Node
{
    sealed partial class Game : Node
    {
        public int Presses;                                // releases that run the click to move (MouseMove._Input's)
        public bool Moving;                                // the move of an earlier release still runs (MouseMove.Moving, mode 2)
        readonly Ms2.Ui.MouseReleaseGate gate = new();
        public override void _Input(InputEvent ev)
        {
            Ms2Godot.Movement.MouseMove.NoteMotion(ev);
            if (ev is not InputEventMouseButton { ButtonIndex: MouseButton.Left } mb) return;
            // MouseMove._Input's reads: the flag and the control, the release's retarget of a running move not over a control
            var (over, control) = Ms2Godot.Movement.MouseMove.TakesMouse(GetViewport(), mb.Position);
            if (mb.Pressed) gate.Press(over);
            else if (gate.Release(over, Moving && !control, true)) Presses++;
        }
    }

    int frames;
    As3View lower, upper;
    AsSprite lowerBox, upperBox;
    // the real pointer rests inside the upper dialog, not on its corner: the client's fill test (HitTestFill) leaves a point on the left edge out
    static readonly Vector2 Rest = new(10, 10);
    Game game;
    int lowerDown, upperDown;
    bool controlAdded;
    ColorRect controlNode;
    readonly List<string> fails = new();

    public override void _Ready()
    {
        // the real cursor is put at the viewport's rest point (10, 10) first: a check run before this one leaves it elsewhere
        Input.WarpMouse(Rest);
        game = new Game();
        AddChild(game);
        var assets = new UiAssets(PackSet.Shared(Settings.DataDir));
        (lower, lowerBox) = Dialog(assets, 400, 300, () => lowerDown++);
        (upper, upperBox) = Dialog(assets, 0, 0, () => upperDown++);
        AddChild(lower);
        AddChild(upper);   // the last child takes the input first
    }

    (As3View, AsSprite) Dialog(UiAssets assets, double x, double y, Action onDown)
    {
        var rt = new Runtime();
        var layout = new JsonObject { ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 }, ["symbols"] = new JsonObject(), ["root"] = new JsonObject() };
        var p = new FlashPlayer(rt, layout);
        p.Start();
        var s = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
        s.graphics.beginFill(0xff0000);
        s.graphics.drawRect(0, 0, 100, 100);
        s.x = x; s.y = y;
        p.Stage.addChild(s);
        p.Call(s, "addEventListener", "mouseDown", new AsPlainFunction(rt, new NativeMethod("down", (_, __) => { onDown(); return null; })), false, 0, false);
        return (new As3View(p, assets) { AutoPlay = false }, s);
    }

    void PressNoMotion(float x, float y)
    {
        var at = new Vector2(x, y);
        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = at, GlobalPosition = at, ButtonMask = MouseButtonMask.Left }, true);
        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = at, GlobalPosition = at }, true);
    }

    void Press(float x, float y)
    {
        var at = new Vector2(x, y);
        GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);   // the hover follows the cursor, as a real click's motion
        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = at, GlobalPosition = at, ButtonMask = MouseButtonMask.Left }, true);
        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = at, GlobalPosition = at }, true);
    }

    void Is(bool ok, string what) { if (!ok) fails.Add(what); }

    /// <summary>Every sample of the check is built on the real pointer resting at the viewport's rest point (10, 10): a display that ignores the
    /// warp, or a pointer moved during the run, fails here with its place instead of as a routing failure.</summary>
    void PointerAtOrigin(string when)
    {
        var pointer = GetViewport().GetMousePosition();
        Is(pointer.DistanceTo(Rest) < 1, $"setup ({when}): the pointer is at {pointer}, not at {Rest}");
    }

    public override void _Process(double delta)
    {
        frames++;
        // the views sample the real pointer (Viewport.GetMousePosition), not the pushed events: it rests at the viewport's
        // rest point, put there once the window is mapped, so the check does not depend on
        // where the display left it (the screen's centre on a fresh X server)
        if (frames == 3) Input.WarpMouse(Rest);
        // by frame 15 the real cursor is at the viewport's rest point (10, 10): the upper dialog, drawn there, sampled "over"
        if (frames == 15)
        {
            PointerAtOrigin("frame 15");
            Is(upper.MouseOverUi, "setup: the upper dialog did not sample the cursor over it");
            // 1. a press at the lower dialog's point, the upper's sample stale (over)
            int g0 = game.Presses; lowerDown = upperDown = 0;
            Press(450, 350);
            Is(lowerDown == 1, $"a press on the lower dialog did not reach it (lower {lowerDown}, upper {upperDown}) while the upper one's sample was over");
            Is(upperDown == 0 && game.Presses == g0, "the lower dialog's press also went to the upper dialog or the game");
            // 2. the upper dialog moves away from under the cursor; its sample stays "over" until the next one
            upperBox.x = 200;
            g0 = game.Presses; lowerDown = upperDown = 0;
            Press(250, 50);
            Is(upperDown == 1, "a press on the upper dialog (moved) did not reach it");
            // 3. a press at neither dialog while the sample says "over": the client's flag (m_10) holds it from the game
            g0 = game.Presses; lowerDown = upperDown = 0;
            Press(700, 500);
            Is(lowerDown == 0 && upperDown == 0 && game.Presses == g0, $"a press at no dialog reached the game while the sample said over (lower {lowerDown}, upper {upperDown}, game +{game.Presses - g0})");
        }
        if (frames == 40 && !controlAdded)
        {
            // 4. the sample is "not over" now (the dialog stands at x 200, the cursor at 0); the dialog moves under the cursor and a press follows at once:
            //    the dialog gets it (its hit test) and the game takes it too (the flag read at the press is clear: mode 3, the release runs)
            // 5. a press at no dialog with the sample "not over" walks
            PointerAtOrigin("frame 40");
            Is(!upper.MouseOverUi, "setup: the upper dialog still samples the cursor over it");
            upperBox.x = 0;
            int g0 = game.Presses; lowerDown = upperDown = 0;
            Press(50, 50);
            Is(upperDown == 1 && game.Presses == g0 + 1, $"a press on the upper dialog whose sample was not over: upper {upperDown} (want 1), game +{game.Presses - g0} (want 1)");
            upperBox.x = 200;
            g0 = game.Presses; lowerDown = upperDown = 0;
            Press(700, 500);
            Is(lowerDown == 0 && upperDown == 0 && game.Presses == g0 + 1, $"a press at no dialog with the sample not over did not reach the game (game +{game.Presses - g0})");
            // 6. a Godot Control (the creative menu, a text input) over the ground takes the click: the game does not walk, as when it
            //    ran after the GUI; a press next to it walks
            var control = controlNode = new ColorRect { Position = new Vector2(600, 400), Size = new Vector2(100, 100), MouseFilter = Control.MouseFilterEnum.Stop };
            AddChild(control);
            controlAdded = true;
        }
        if (controlAdded && frames == 45)
        {
            int g0 = game.Presses; lowerDown = upperDown = 0;
            Press(650, 450);
            Is(game.Presses == g0, $"a press on a Godot control over the ground walked (game +{game.Presses - g0})");
            g0 = game.Presses;
            Press(750, 550);
            Is(game.Presses == g0 + 1, $"a press next to the control did not walk (game +{game.Presses - g0})");
            var away = new Vector2(750, 550);
            GetViewport().PushInput(new InputEventMouseMotion { Position = away, GlobalPosition = away }, true);
        }
        if (controlAdded && frames == 50)
        {
            int g0;
            // 7. a tap with no motion before it (touch): the viewport's hover still says "no control" at the old cursor point, the
            //    press point is on the control
            g0 = game.Presses;
            PressNoMotion(650, 450);
            Is(game.Presses == g0, $"a tap on a Godot control with no motion before it walked (game +{game.Presses - g0})");
            // 8. a hidden control takes nothing
            controlNode.Visible = false;
            g0 = game.Presses;
            PressNoMotion(650, 450);
            Is(game.Presses == g0 + 1, $"a tap on a hidden control did not walk (game +{game.Presses - g0})");
            Is(Ms2Godot.Movement.MouseMove.LastWalkNodes > 0, "a tap with no motion before it did not hit-test the controls");
            controlNode.Visible = true;
            // 9. a press with motion before it asks the viewport's hover: no walk of the scene (a loaded field holds ~26,000 nodes)
            g0 = game.Presses;
            Press(750, 550);
            Is(game.Presses == g0 + 1 && Ms2Godot.Movement.MouseMove.LastWalkNodes == 0,
                $"a press with motion walked the scene ({Ms2Godot.Movement.MouseMove.LastWalkNodes} nodes) or did not walk (game +{game.Presses - g0})");
            Press(650, 450);
            Is(Ms2Godot.Movement.MouseMove.LastWalkNodes == 0, "a press on a control with motion before it walked the scene");
            // the upper dialog goes under the cursor (the real one rests at the viewport's 0, 0): its sample turns "over"
            upperBox.x = 0;
        }
        if (controlAdded && frames == 60)
        {
            PointerAtOrigin("frame 60");
            Is(upper.MouseOverUi, "setup: the upper dialog did not sample the cursor over it");
            // 10. mode 2 (the move of an earlier release still runs): a release over a dialog retargets it, as the client's
            //     m_nMode != 1 branch; without a move the press taken over the dialog does not walk
            int g0 = game.Presses;
            game.Moving = false;
            Press(50, 50);
            Is(game.Presses == g0, $"a click on a dialog walked with no move running (game +{game.Presses - g0})");
            game.Moving = true;
            g0 = game.Presses;
            Press(50, 50);
            Is(game.Presses == g0 + 1, $"a release over a dialog did not retarget the running move (game +{game.Presses - g0})");
            // 11. over a Godot control the GUI takes both halves of the click: a running move is not retargeted
            g0 = game.Presses;
            Press(650, 450);
            Is(game.Presses == g0, $"a release over a Godot control retargeted the running move (game +{game.Presses - g0})");
            game.Moving = false;
            foreach (var f in fails) GD.PrintErr("press routing: " + f);
            GD.Print(fails.Count == 0 ? "press routing: ok" : $"press routing: {fails.Count} failed");
            GetTree().Quit(fails.Count == 0 ? 0 : 1);
        }
    }
}
