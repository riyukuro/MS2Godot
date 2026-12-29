using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Options;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Movement;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary><c>--part pad-menu</c>: a pad's menu bar on a phone, worked with a pad and with a finger. Every entry of every list is on
/// the screen, clear of its unsafe edge, as high as a finger; a held button or stick steps no further, and the bar goes with the pad.</summary>
public partial class TouchHudDriver
{
    static void PadButton(JoyButton b, bool down) => Input.ParseInputEvent(new InputEventJoypadButton { Device = 0, ButtonIndex = b, Pressed = down });

    IEnumerator<int> PadMenu()
    {
        Settings.TouchMode = TouchOptions.Mode.On;
        var windows = Settings.TouchWindows;
        Settings.TouchWindows = TouchOptions.Mode.On;
        Settings.SaveTouchHelpRead();
        (MoveInput.GamePad, GameOptions.GamePad.Use) = (true, true);
        yield return Settle();
        Check(PadInput.Shared.Present, "there is no pad");
        Call("OpenGamePadMenu");
        var c = (GamePadMenuController)Get("gamePadMenu");
        c.FilterPasses = _ => true;       // with every event there is the longest list
        c.Close();
        Call("OpenGamePadMenu");
        yield return Settle();
        var part = c.Native;
        if (part == null) { Check(false, "the movie shows the bar"); yield break; }
        var metrics = PhoneUi.MetricsFor(GetTree().Root, PhoneHouseWindow.LayoutWidth);
        double stage = part.Stage.W, pixels = metrics.Screen.Width / stage, tap = metrics.Tap / pixels;
        Say($"bar: {part.Groups.Count} groups, unit {part.Unit:0.00}, a finger {tap:0.0}, stage {part.Stage}");
        for (int g = 0; g < part.Groups.Count; g++)
        {
            var open = part.Open;
            var (rows, columns) = part.ListShape(open);
            string when = $"list {open.Name}";
            Say($"{when}: {open.Rows.Length} entries in {columns} columns of {rows}");
            var spots = Enumerable.Range(-1, open.Rows.Length + 1).Select(i => (Row: i, Box: part.Box(new(c.Page, i)))).ToList();
            foreach (var (row, b) in spots)
            {
                Check(b.X * pixels >= metrics.SafeLeft - 1 && b.Y * pixels >= metrics.SafeTop && (b.X + b.W) * pixels <= metrics.SafeRight + 1 && (b.Y + b.H) * pixels <= metrics.SafeBottom, $"{when}: entry {row} at {b} leaves the screen");
                Check(b.H >= tap - .5 || part.Unit * NativeGamePadMenu.Apart * part.Count >= stage - 2 * part.Side - 1, $"{when}: entry {row} is {b.H:0.0} high");
                foreach (var (other, o) in spots) if (other > row) Check(b.X + b.W <= o.X + .01 || o.X + o.W <= b.X + .01 || b.Y + b.H <= o.Y + .01 || o.Y + o.H <= b.Y + .01, $"{when}: entries {row} and {other} lie on each other");
            }
            Check(!open.Rows.Any(r => part.WordsOf(r).Contains('[')), $"{when}: names keys while a pad is in use");
            Shot("pad-menu-" + open.Name);
            yield return 1;
            // held for half a second it is one step
            int was = c.Page;
            PadButton(JoyButton.DpadRight, true);
            yield return Settle(500);
            Check(c.Page == (was + 1) % part.Count, $"{when}: the held button went from group {was} to {c.Page}");
            PadButton(JoyButton.DpadRight, false);
            yield return Settle(300);
        }
        // a keyboard at the phone names its keys once it is used, until the pad is again
        SystemKeyboard.Test(this, 0);
        SystemKeyboard.TestHardwareKeyboard = true;
        PadButton(JoyButton.DpadRight, true);       // to a group whose entries have keys
        yield return Settle(300);
        PadButton(JoyButton.DpadRight, false);
        yield return Settle(300);
        bool Named() => part.Groups.Any(g => g.Rows.Any(r => part.WordsOf(r).EndsWith(']')));
        Check(!Named(), "a keyboard that is only there names its keys");
        foreach (bool down in new[] { true, false }) Input.ParseInputEvent(new InputEventKey { Keycode = Key.F15, PhysicalKeycode = Key.F15, Pressed = down });
        yield return Settle(300);
        Check(Named() && part.Groups[c.Page].Rows.Any(r => part.WordsOf(r).Contains('[')), "a keyboard in use does not name its keys");
        Shot("pad-menu-keyboard");
        yield return 1;
        PadButton(JoyButton.DpadRight, true);
        yield return Settle(300);
        PadButton(JoyButton.DpadRight, false);
        yield return Settle(300);
        Check(!Named(), "the keys are still named after the pad was used");
        SystemKeyboard.TestHardwareKeyboard = false;
        var cursor = (c.Page, c.Item);
        Input.ParseInputEvent(new InputEventJoypadMotion { Device = 0, Axis = JoyAxis.LeftX, AxisValue = 1 });
        yield return Settle(500);
        Input.ParseInputEvent(new InputEventJoypadMotion { Device = 0, Axis = JoyAxis.LeftX, AxisValue = 0 });
        Check(cursor == (c.Page, c.Item), "the stick moves the cursor");
        // a finger: another group, then one of its entries
        Tap(part, new(3, -1));
        yield return Settle(800);
        Check(c.Page == 3 && !c.IsClosed, $"a tapped group is not open: {c.Page}");
        Tap(part, new(3, 0));
        yield return Settle(500);
        Check(c.IsClosed, "a tapped entry does nothing");
        Shot("pad-menu-tapped");
        yield return 1;
        foreach (var form in new[] { TouchOptions.Mode.On, TouchOptions.Mode.Off })
        {
            Settings.TouchWindows = form;
            (MoveInput.GamePad, GameOptions.GamePad.Use) = (true, true);
            yield return Settle(500);
            Call("OpenGamePadMenu");
            yield return Settle(800);
            Check(!c.IsClosed && c.Native.Fingers == (form == TouchOptions.Mode.On), "the bar does not open again");
            (MoveInput.GamePad, GameOptions.GamePad.Use) = (false, false);
            yield return Settle(500);
            Check(c.IsClosed, "the bar stays without a pad");
        }
        Settings.TouchWindows = windows;
    }

    void Tap(NativeGamePadMenu part, NativeGamePadMenu.Spot spot)
    {
        var b = part.Box(spot);
        var view = ((MovieDialog)Get("gamePadMenuMovie")).View;
        var at = view.GetGlobalTransformWithCanvas() * new Vector2((float)(b.X + b.W / 2), (float)(b.Y + b.H / 2));
        foreach (bool down in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at });
        }
    }
}
