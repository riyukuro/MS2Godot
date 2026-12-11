using System.Collections.Generic;
using System.Reflection;
using Godot;
using Ms2.Ui;
using Ms2Godot.Movement;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/pad_input.tscn, game data) of the game pad in the field through Godot's joypad input
/// (Input.ParseInputEvent of InputEventJoypadMotion / InputEventJoypadButton on pad 0), with the pad option on and no --gamepad
/// switch, over DefaultXboxKey.xml (MS2InputService over NiInputGamePad, ms2inputservice.cpp; CKeyTable's gated reads):
/// - the game scene's start with the pad on loads the pad file over a saved key table without pad rows (UISceneGamePlay::vfunc_11);
/// - the left stick pushed up is a forward move of the own player (<see cref="MoveInput.Read"/>);
/// - the bottom face button reads down as its key id (the held casts' and camera's key read, HudScene.KeyIdDown);
/// - the right d-pad button with the left trigger held is the quick slot combo, not the inventory's row: the inventory stays shut;
/// - the right d-pad button alone opens the inventory (400001);
/// - the select button switches the cursor mode and its cursor, type 10 (ToggleCursorMode, ms2inputservice.cpp:643/649); the pad
///   option page's save in the cursor mode puts the hand back (gameoptiongamepad.cpp:195-201); select again leaves the mode.
/// Quits 0 when all hold, else 1.
/// </summary>
public partial class PadInputCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new PadInputDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class PadInputDriver : Node
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;
    readonly List<string> fails = new();
    HudScene hud;
    int ticks, step, wait;
    bool prevUse;

    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    static void Axis(JoyAxis a, float v) =>
        Input.ParseInputEvent(new InputEventJoypadMotion { Device = 0, Axis = a, AxisValue = v });

    static void Button(JoyButton b, bool down) =>
        Input.ParseInputEvent(new InputEventJoypadButton { Device = 0, ButtonIndex = b, Pressed = down, Pressure = down ? 1f : 0f });

    static bool KeyIdDown(int id) => (bool)typeof(HudScene).GetMethod("KeyIdDown", PrivateStatic)!.Invoke(null, new object[] { id })!;

    public override void _Process(double delta)
    {
        if (hud == null)
        {
            if (GetTree().CurrentScene is HudScene h && Field.LoadComplete) hud = h;
            else if (++ticks > 1200) { Check(false, "timed out waiting for HudScene"); Done(); }
            return;
        }
        if (wait > 0) { wait--; return; }
        wait = 3;   // the buffered input reaches Input's state in the next frame; the HUD's frame reads it after
        switch (step++)
        {
            case 0:
                prevUse = GameOptions.GamePad.Use;
                MoveInput.GamePad = false;
                GameOptions.GamePad.Use = true;
                // a saved key table without pad rows (one keyboard jump key), then the game scene's start with the pad option on
                var model = (UiModel)typeof(HudScene).GetField("hudModel", Private)!.GetValue(hud);
                var saved = new Ms2.Net.Packets.ServerKeyTable();
                saved.Apply(new Maple2.PacketLib.Tools.ByteReader(Ms2.Net.Packets.ServerKeyTable.Write(0, false,
                    new[] { new Ms2.Net.Packets.KeyBinding(46, 2, 300001, 0, 0) }, 0,
                    System.Array.Empty<IReadOnlyList<(int, Ms2.Net.Packets.QuickSlotEntry)>>())));
                model.Keys.Apply(saved);
                Check(model.Keys.FindKeyByActionAndPriority(KeyTable.PadMarkerAction, 2) == 0, "the saved table has a pad key");
                typeof(HudScene).GetMethod("EnterScenePad", Private)?.Invoke(hud, null);
                Check(model.Keys.FindKeyByActionAndPriority(KeyTable.PadMarkerAction, 2) != 0,
                    "the game scene's start with the pad on loaded no pad key file over a saved table without pad rows");
                if (hud.InventoryOpen) typeof(HudScene).GetMethod("ToggleInventory", Private)!.Invoke(hud, null);
                Axis(JoyAxis.LeftY, -1f);
                break;
            case 1:
                var s = MoveInput.Read();
                Check(s.Move.Y > 0.5f && Mathf.Abs(s.Move.X) < 0.01f, $"left stick up: move {s.Move}, want forward");
                Axis(JoyAxis.LeftY, 0f);
                Button(JoyButton.A, true);
                break;
            case 2:
                Check(MoveInput.Read().Move == Vector2.Zero, "the stick let go still moves");
                Check(KeyIdDown(GamePadKeys.South), "the bottom face button does not read down as key 0x9b");
                Button(JoyButton.A, false);
                Axis(JoyAxis.TriggerLeft, 1f);
                break;
            case 3:
                Button(JoyButton.DpadRight, true);
                break;
            case 4:
                Check(!hud.InventoryOpen, "the right d-pad button with the left trigger held opened the inventory");
                Button(JoyButton.DpadRight, false);
                Axis(JoyAxis.TriggerLeft, 0f);
                break;
            case 5:
                Button(JoyButton.DpadRight, true);
                break;
            case 6:
                Check(hud.InventoryOpen, "the right d-pad button alone did not open the inventory");
                Button(JoyButton.DpadRight, false);
                Button(JoyButton.Back, true);
                break;
            case 7:
                Button(JoyButton.Back, false);
                Check(PadInput.Shared.CursorMode, "the select button did not switch the cursor mode on");
                Check(MouseCursorLayer.Cursor?.GetCursorType() == 10,
                    $"the cursor mode's cursor is type {MouseCursorLayer.Cursor?.GetCursorType()}, want the pad cursor 10");
                // the pad option page's save in the cursor mode: the cursor is unlocked and shows the hand, the mode stays on
                typeof(HudScene).GetMethod("EnsureOptionHost", Private)!.Invoke(hud, null);
                var host = (GameOptionHost)typeof(HudScene).GetField("optionHost", Private)!.GetValue(hud);
                host.ResetPadCursorIfCursorMode();
                Check(MouseCursorLayer.Cursor?.GetCursorType() == MouseCursorController.Hand && PadInput.Shared.CursorMode,
                    $"the pad page's save in the cursor mode left cursor type {MouseCursorLayer.Cursor?.GetCursorType()}");
                break;
            case 8:
                Button(JoyButton.Back, true);
                break;
            case 9:
                Button(JoyButton.Back, false);
                Check(!PadInput.Shared.CursorMode, "the select button did not switch the cursor mode off");
                Done();
                break;
        }
    }

    void Done()
    {
        GameOptions.GamePad.Use = prevUse;
        foreach (var f in fails) GD.PrintErr("pad input: " + f);
        GD.Print(fails.Count == 0 ? "pad input: PASS" : $"pad input: FAIL ({fails.Count})");
        SetProcess(false);
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
