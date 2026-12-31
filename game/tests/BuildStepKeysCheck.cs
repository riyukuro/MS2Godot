using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Movement;
using Ms2Godot.Net;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/build_step_keys.tscn, game data) of the undo and redo keys against a player's own bindings: Z and Y are
/// bound in turn to jumping, picking up, the large map and the whisper, then Ctrl+Z and Ctrl+Y are pressed while building. The
/// step runs, and none of those does, whichever key is let go first. Z without Ctrl, and Ctrl+Z out of the build mode, do what
/// they did. Quits 0 when all hold, else 1.
/// </summary>
public partial class BuildStepKeysCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new BuildStepKeysDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class BuildStepKeysDriver : Node
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    const int Z = 0x2c, Y = 0x15;
    const long Pickup = 0x493e3;
    readonly List<string> fails = new();
    HudScene hud;
    KeyTable keys;
    LiveSession session;
    int ticks, asked, plain;

    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    static T Get<T>(object of, string name) => (T)of.GetType().GetField(name, Private)!.GetValue(of);

    static void Send(Key k, bool down, bool ctrl)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = down, CtrlPressed = ctrl });
        Input.FlushBufferedEvents();
    }

    void Mode(int mode) => typeof(CubeCraftState).GetProperty(nameof(CubeCraftState.CubeMode))!.SetValue(session.CubeCraft, mode);

    /// <summary>The key pressed with Ctrl held, <paramref name="look"/> while both are down and again with Ctrl let go first.</summary>
    void WithCtrl(Key key, Action<string> look)
    {
        Send(Key.Ctrl, true, true);
        Send(key, true, true);
        look("held with Ctrl");
        Send(Key.Ctrl, false, false);
        look("still held after Ctrl");
        Send(key, false, false);
        look("let go");
    }

    void Bind(int key, long action) =>
        Check(keys.SetBinding(key, 1, action, 0, 0) || keys.IsKeyBoundToAction(key, action), $"key 0x{key:x} did not take action 0x{action:x}");

    public override void _Process(double delta)
    {
        if (GetTree().CurrentScene is not HudScene h || !Field.LoadComplete)
        {
            if (++ticks > 1200) { Check(false, "timed out waiting for HudScene"); Done(); }
            return;
        }
        if (Get<MinimapController>(h, "minimapSide") == null || !MovieDialog.IsViewShown(Get<MovieDialog>(h, "minimap")))
        {
            if (++ticks > 1200) { Check(false, "timed out waiting for the minimap"); Done(); }
            return;
        }
        SetProcess(false);
        hud = h;
        keys = Get<UiModel>(hud, "hudModel").Keys;
        var instance = typeof(LiveSession).GetProperty("Instance")!;
        var before = instance.GetValue(null);
        session = new LiveSession();
        instance.SetValue(null, session);
        try { Run(); }
        catch (Exception e) { Check(false, e.ToString()); }
        finally { instance.SetValue(null, before); session.Free(); }
        Done();
    }

    void Run()
    {
        session.PaletteHotKey = _ => false;
        var stepOf = typeof(HudScene).GetMethod("BuildStepOfKey", Private)!.CreateDelegate<Func<InputEventKey, int>>(hud);
        session.BuildStepOf = k => { int s = stepOf(k); if (s != 0) asked++; return s; };
        Check(!InputBlock.SceneHeld && !InputBlock.TextFieldFocused() && MoveInput.IsAppActive, "the scene takes no keys here");

        // jumping: read held each frame
        foreach (var (key, id) in new[] { (Key.Z, Z), (Key.Y, Y) })
        {
            Bind(id, KeyTable.JumpAction);
            Mode(1);
            asked = 0;
            WithCtrl(key, when => Check(!MoveInput.ActionDown(KeyTable.JumpAction), $"Ctrl+{key} while building, {when}: the jump bound to {key} is down"));
            Check(asked > 0, $"Ctrl+{key} was not seen as a step");
            Send(key, true, false);
            Check(MoveInput.ActionDown(KeyTable.JumpAction), $"{key} alone while building no longer jumps");
            Send(key, false, false);
            Mode(0);
            Send(Key.Ctrl, true, true);
            Send(key, true, true);
            Check(MoveInput.ActionDown(KeyTable.JumpAction), $"Ctrl+{key} out of the build mode no longer jumps");
            Send(key, false, true);
            Send(Key.Ctrl, false, false);
        }
        // Z and Y down at once, Z let go: Y stays used up
        Mode(1);
        Send(Key.Ctrl, true, true);
        Send(Key.Z, true, true);
        Send(Key.Y, true, true);
        Send(Key.Z, false, true);
        Check(!MoveInput.ActionDown(KeyTable.JumpAction), "Ctrl+Z and Ctrl+Y together: the jump bound to Y is down");
        Send(Key.Y, false, true);
        Send(Key.Ctrl, false, false);

        // a German keyboard: Z is printed where the US one has Y, and the other way round
        int Step(Key letter, Key place)
        {
            using var k = new InputEventKey { Keycode = letter, PhysicalKeycode = place, Pressed = true, CtrlPressed = true };
            return stepOf(k);
        }
        Check(Step(Key.Z, Key.Y) == 1 && Step(Key.Y, Key.Z) == -1, "undo and redo do not follow the letters of a German keyboard");
        Check(Step(Key.Z, Key.W) == 1, "undo does not follow the letter of a French keyboard");
        Check(Step((Key)0x44f, Key.Z) == 1, "undo is not where Z is on a keyboard without Latin letters");
        Check(keys.GetActionKeyName(KeyTable.BuildUndoAction, 0) == "Ctrl+Z" && keys.GetActionKeyName(KeyTable.BuildRedoAction, 0) == "Ctrl+Y",
            $"undo is called {keys.GetActionKeyName(KeyTable.BuildUndoAction, 0)}, redo {keys.GetActionKeyName(KeyTable.BuildRedoAction, 0)}");
        // the key that was pressed is used up, not the one the letter stands for
        Bind(Y, KeyTable.JumpAction);
        Mode(1);
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Z, PhysicalKeycode = Key.Y, Pressed = true, CtrlPressed = true });
        Input.FlushBufferedEvents();
        Check(!MoveInput.ActionDown(KeyTable.JumpAction), "Ctrl+Z of a German keyboard: the jump bound to that key is down");
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Z, PhysicalKeycode = Key.Y, Pressed = false });
        Input.FlushBufferedEvents();

        Bind(Z, Pickup);
        WithCtrl(Key.Z, when => Check(!session.PickupKeyHeld, $"Ctrl+Z while building, {when}: the pick up bound to Z is down"));
        Send(Key.Z, true, false);
        Check(session.PickupKeyHeld, "Z alone while building no longer picks up");
        Send(Key.Z, false, false);

        Bind(Z, FieldShortcuts.MinimapExtendViewAction);
        var map = Get<MinimapController>(hud, "minimapSide");
        WithCtrl(Key.Z, when => Check(!map.TabHeld, $"Ctrl+Z while building, {when}: the large map bound to Z is open"));
        Send(Key.Z, true, false);
        Check(map.TabHeld, "Z alone while building no longer opens the large map");
        Send(Key.Z, false, false);

        Bind(Y, MessengerController.ActionWhisper);
        var chat = typeof(HudScene).GetMethod("ChatKey", BindingFlags.NonPublic | BindingFlags.Static)!;
        var shown = Get<System.Collections.IEnumerable>(hud, "messengers").Cast<object>()
            .Select(p => (MovieDialog)p.GetType().GetField("Item1")!.GetValue(p)).FirstOrDefault(MovieDialog.IsViewShown);
        Check(shown != null, "no chat window to look at");
        bool? Chat(bool ctrl, bool typing)
        {
            plain = 0;
            using var k = new InputEventKey { Keycode = Key.Y, PhysicalKeycode = Key.Y, Pressed = true, CtrlPressed = ctrl };
            Func<int, bool, bool> onKey = (dik, _) => { if (dik == Y) plain++; return dik == Y; };
            Func<bool> active = () => typing;
            return (bool?)chat.Invoke(null, new object[] { k, shown, onKey, active, "check" });
        }
        Check(Chat(true, false) == null && plain == 0, "Ctrl+Y while building starts the whisper bound to Y");
        Check(Chat(false, false) == true && plain == 1, "Y alone while building no longer whispers");
        Check(Chat(true, true) == true && plain == 1, "Ctrl+Y with the chat's input focused does not reach the chat");
        Mode(0);
        Check(Chat(true, false) == true && plain == 1, "Ctrl+Y out of the build mode no longer whispers");
    }

    void Done()
    {
        foreach (var f in fails) GD.PrintErr("build step keys: FAIL " + f);
        GD.Print(fails.Count == 0 ? "build step keys: PASS" : $"build step keys: FAIL ({fails.Count})");
        SetProcess(false);
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
