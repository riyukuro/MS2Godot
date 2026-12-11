using System.Collections.Generic;
using Godot;
using Ms2.Ui;
using Ms2Godot.Movement;

namespace Ms2Godot.Ui;

/// <summary>
/// The game pad in the field (MS2InputService over NiInputGamePad, read each frame into <see cref="PadInput.Shared"/> by
/// <see cref="PadPoll"/>): the pad keys pressed this frame by the gated read go to the pad menu bar, the cancel action, the
/// field's action key rows and the own casts as a keyboard key does; the held pickup and attack actions; the cursor mode
/// (MS2InputService::OnTick, ToggleCursorMode). The move and jump are the own player's (<see cref="MoveInput"/>), the held
/// casts and the camera zoom read the pad through <see cref="KeyIdDown"/>.
/// </summary>
public partial class HudScene
{
    readonly List<int> padPressed = new();
    bool padPickupHeld, padAttackHeld, padCursorShown;

    /// <summary>The cancel action (DefaultXboxKey 300041: the right face button): CInputKeyHandler::IsEscapePressed
    /// (WasKeyPressedGated(1) || IsActionKeyPressed(0x49409)) takes it as the Escape key.</summary>
    const long CancelAction = 0x49409;

    /// <summary>The mouse cursor's type in the pad's cursor mode (ToggleCursorMode @0x140d8bd00: ChangeType(10), then locked).</summary>
    const int PadCursorKind = 10;

    /// <summary>One frame of the pad (UISceneGame::vfunc_13's action rows and MyPC's cast keys read its presses).</summary>
    void TickPad(double delta)
    {
        var pad = PadPoll.Poll(hudModel?.Keys);
        if (!pad.Present)
        {
            if (padCursorShown) ShowPadCursor(false);
            PadHeldActions(pad);
            return;
        }
        PadCursor(pad, delta);
        if (!FieldMoveCover.Up && hudModel?.Keys != null)
        {
            pad.PressedKeys(padPressed);
            for (int i = 0; i < padPressed.Count; i++) PadKeyPressed(padPressed[i]);
        }
        PadHeldActions(pad);
    }

    /// <summary>
    /// A pad key pressed this frame (a button, a stick direction or a combo key, <see cref="PadInput.PressedKeys"/>): the bar first
    /// (UIGamePadMenuDialog::vfunc_13), then the cancel action as Escape, then the field's action key rows by the key's binding
    /// (ExecuteActionKey, as <see cref="FieldShortcutKey"/>), then the own cast (MyPC::vfunc_104 over the key, as
    /// <see cref="CastKeys"/>: a dialog's short key casts nothing).
    /// </summary>
    bool PadKeyPressed(int id)
    {
        if (id == 0) return false;
        if (GamePadMenuOpen && gamePadMenu.KeyPressed(id)) return true;
        if (UiFocus.IsTyping) return false;
        var keys = hudModel.Keys;
        if (keys.GetKeyAction(id) == CancelAction) { SendPadKey(Key.Escape); return true; }
        bool actions = Ms2.Ui.InputBlock.ActionKeys && !observerActionKeysDisabled;   // FUN_141431fc0
        if (actions && MovieLayerHost.Layers.InFieldScene && FieldShortcutKeyId(id)) return true;
        if (stateObserver.Active || Ms2.Ui.InputBlock.OwnKeysBlocked || keys.IsShortKey(id)) return false;
        return CastKey(id) == true;
    }

    /// <summary>A key press and release through Godot's input, so the dialogs' key handlers see it as the keyboard's.</summary>
    static void SendPadKey(Key k)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = true });
        Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = false });
    }

    /// <summary>The held pickup and attack actions from the pad, as <see cref="TrackPickupKey"/> keeps them from the keyboard:
    /// a change of the pad's level sets the live state.</summary>
    void PadHeldActions(PadInput pad)
    {
        if (Net.LiveSession.Instance is not { } live) return;
        bool pick = pad.Present && pad.IsActionKeyDown(PickupAction);
        if (pick != padPickupHeld) { padPickupHeld = pick; live.PickupKeyHeld = pick; }
        bool attack = pad.Present && pad.IsActionKeyDown(AttackAction);
        if (attack != padAttackHeld) { padAttackHeld = attack; live.AttackKeyHeld = attack; }
    }

    /// <summary>
    /// MS2InputService::OnTick's cursor mode (@0x140d8a880, :153-210) over the pad rows' buttons (FindKeyByActionAndPriority with
    /// priority 2, GetGamePadButtonForSetting): the left stick moves the mouse cursor, the left / right click rows' buttons press
    /// and release the mouse buttons at it, the cursor row's button switches the mode (ToggleCursorMode).
    /// </summary>
    void PadCursor(PadInput pad, double delta)
    {
        var keys = hudModel?.Keys;
        if (keys == null) return;
        var gp = GameOptions.GamePad;
        var s = pad.TickCursor(gp.SensitivityH, gp.SensitivityV, (float)(delta * 60.0),
            keys.FindKeyByActionAndPriority(PadInput.LeftClickSetting, 2),
            keys.FindKeyByActionAndPriority(PadInput.RightClickSetting, 2),
            keys.FindKeyByActionAndPriority(PadInput.CursorModeSetting, 2));
        if (s.Toggled) ShowPadCursor(pad.CursorMode);
        if (s.Dx == 0 && s.Dy == 0 && !s.LeftDown && !s.LeftUp && !s.RightDown && !s.RightUp) return;
        var size = DisplayServer.WindowGetSize();
        var at = DisplayServer.MouseGetPosition() - DisplayServer.WindowGetPosition();
        if (s.Dx != 0 || s.Dy != 0)
        {
            at = new Vector2I(Mathf.Clamp(at.X + s.Dx, 0, Mathf.Max(0, size.X - 1)), Mathf.Clamp(at.Y + s.Dy, 0, Mathf.Max(0, size.Y - 1)));
            Input.WarpMouse(at);   // CWindowService::MoveCursor
        }
        if (s.LeftDown || s.LeftUp) SendPadClick(MouseButton.Left, s.LeftDown, at);     // WM_LBUTTONDOWN / UP
        if (s.RightDown || s.RightUp) SendPadClick(MouseButton.Right, s.RightDown, at); // WM_RBUTTONDOWN / UP
    }

    static void SendPadClick(MouseButton b, bool down, Vector2 at)
    {
        var mask = !down ? 0 : b == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right;
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = b, Pressed = down, Position = at, GlobalPosition = at, ButtonMask = mask });
    }

    /// <summary>ToggleCursorMode's cursor (ms2inputservice.cpp:635-660): on, the pad's cursor type, locked; off, unlocked, the hand.</summary>
    void ShowPadCursor(bool on)
    {
        padCursorShown = on;
        if (MouseCursorLayer.Cursor is not { } c) return;
        if (on) { c.ChangeType(PadCursorKind); c.Lock(); }
        else { c.Unlock(); c.ChangeType(MouseCursorController.Hand); }
    }
}
