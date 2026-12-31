using System;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Pad;
using Ms2Godot.Movement;

namespace Ms2Godot.Ui;

/// <summary>
/// Port extension, not in the client: the lobby's windows drawn by the engine used with the pad alone, as the field's are
/// (<see cref="PadFocus"/>, HudScene.PadFocus.cs). The window that came last has the focus. The mouse, a finger or a key hides the mark;
/// the pad's next press only brings it back. Windows without places for the pad keep the scene's own way.
/// </summary>
public partial class FrontEndPadLayer
{
    readonly PadFocus focus = new();
    PadFocusView focusView;
    CanvasLayer focusLayer;
    MovieDialog focusDialog;
    Vector2I focusMouse;
    Func<string, Texture2D> focusImage;

    /// <summary>The focus of the pad, for the checks.</summary>
    internal PadFocus WindowFocus => focus;

    static MovieDialog TopWindow()
    {
        var all = MovieDialog.Natives;
        for (int i = all.Count - 1; i >= 0; i--)
            if (all[i].PadWindow is IPadWindow { TakesPad: true } && MovieDialog.IsViewShown(all[i])) return all[i];
        return null;
    }

    /// <summary>One frame of the focus. True: the step was the window's, the scene gets none of it.</summary>
    bool TickWindowFocus(Node scene, in FrontEndPad.Step s, bool padHere, double delta)
    {
        bool boxed = MessageBoxLayer.Instance?.Drawn == true;
        var dialog = padHere && !cursorShown && !boxed ? TopWindow() : null;
        if (dialog == null)
        {
            if (focus.Window == null) return false;
            // under a message box the mark rests and stands where it was when the box is gone
            if (padHere && focusDialog is { } under && IsInstanceValid(under) && MovieDialog.IsViewShown(under)) focus.Hide(); else focus.Leave();
            ShowWindowFocus();
            return false;
        }
        IPadWindow window = dialog.PadWindow;
        var mouse = DisplayServer.MouseGetPosition();
        if (mouse != focusMouse) { focusMouse = mouse; focus.Hide(); }
        bool pressed = s.Confirm || s.Cancel || s.TabNext || s.NavX != 0 || s.NavY != 0;
        focusDialog = dialog;
        if (focus.Window == window && scene is LoginScene && (s.TabNext || s.Confirm && !focus.Shown) && TypingIn(dialog))
        {
            focus.Hide();
            ShowWindowFocus();
            return false;
        }
        if (focus.Window != window) focus.Enter(window, shown: true);
        else if (!focus.Shown)
        {
            if (pressed) focus.Show();
            ShowWindowFocus();
            return pressed;
        }
        else
        {
            focus.Tick(0, 0, 0, delta);     // the time a window that came by itself takes no confirm for; the steps repeat in the reader
            if (pressed) Use(s);
        }
        ShowWindowFocus();
        return pressed;

        void Use(FrontEndPad.Step step)
        {
            if (step.NavX != 0 || step.NavY != 0) focus.Move(step.NavX, step.NavY);
            if (step.Confirm) focus.Act(PadAct.Confirm);
            else if (step.Cancel) { if (!focus.Act(PadAct.Cancel)) SendKey(Key.Escape); }
            else if (step.TabNext) focus.Act(PadAct.TabAfter);
        }
    }

    /// <summary>The id or the password has the caret. The buttons are then the keys of the login, as with its movie: the one for Tab goes to
    /// the other line, and confirm, with no mark to press on, logs in.</summary>
    static bool TypingIn(MovieDialog dialog) => As3View.FocusedInputField(out var view) != null && view?.GetParent() == dialog;

    /// <summary>The mouse, a finger or a key is the device in use.</summary>
    void HideWindowFocus(InputEvent e)
    {
        if (!focus.Shown) return;
        switch (e)
        {
            case InputEventMouseMotion m when m.Relative == Vector2.Zero:
            case InputEventKey k when !k.Pressed || k.Device == HudScene.PadKeyDevice:
            case not (InputEventMouse or InputEventKey or InputEventScreenTouch or InputEventScreenDrag):
                return;
        }
        focus.Hide();
        ShowWindowFocus();
    }

    void LeaveWindowFocus()
    {
        focus.Leave();
        focusDialog = null;
        focusImage = null;
        if (focusLayer != null && IsInstanceValid(focusLayer)) focusLayer.QueueFree();
        focusLayer = null;
        focusView = null;
    }

    void ShowWindowFocus()
    {
        if (!focus.Shown || focusDialog is not { PadWindow: { } window } d || !IsInstanceValid(d)) { focusView?.Off(); return; }
        if (focusView == null)
        {
            var assets = d.Assets;
            var keys = TextTables.PopupKeys.Get(assets.Packs, assets.Language);
            focusLayer = new CanvasLayer { Name = "PadFocusLayer", Layer = UiCanvasOrder.PadFocus };
            AddChild(focusLayer);
            focusView = new PadFocusView(focus, assets, sign => (keys.PadGlyph(GamePadKeys.KeyOfButton(sign switch
            {
                PadSign.Confirm => 0, PadSign.Cancel => 1, _ => 2,
            }, PadPoll.Kind)), null));
            focusLayer.AddChild(focusView);
        }
        var place = d.View.GetGlobalTransformWithCanvas();
        focusView.Sync(place * OnStage(window.PanelOnStage),
            focus.On && ((IPadWindow)window).MarkOf(focus.At) is var at ? place * OnStage(window.OnStage(at.X, at.Y, at.Width, at.Height)) : default, 1,
            focusImage ??= path => focusDialog.View.ResolveImage(path));
    }

    static Rect2 OnStage((double X, double Y, double Width, double Height) r) => new((float)r.X, (float)r.Y, (float)r.Width, (float)r.Height);
}
