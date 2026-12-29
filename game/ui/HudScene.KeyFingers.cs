using Godot;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>Fingers on the keys of a window that takes several at once (<see cref="IFingerKeys"/>): such a finger is the window's from the
/// press to the release and neither the mouse nor one of the touch controls. Every other finger goes on to those.</summary>
public partial class HudScene
{
    const int KeyMouse = 10;                // the mouse, for a page without one of its own
    uint keyFingers;                        // the fingers that lie on keys
    IFingerKeys keyWindow;                  // whose keys they are

    IFingerKeys KeyWindow => InstrumentOpen ? instrumentMovie?.PadWindow as IFingerKeys : null;

    /// <summary>Before all else in <see cref="_Input"/>: true when the event was such a finger's.</summary>
    bool KeyFingerEvent(InputEvent e, Viewport vp)
    {
        if (keyFingers == 0 && !InstrumentOpen) return false;
        bool took = e switch
        {
            InputEventScreenTouch { Pressed: true } t => KeyFingerDown(t.Index, t.Position, vp),
            InputEventScreenTouch t => KeyFingerUp(t.Index),
            InputEventScreenDrag d => KeyFingerMove(d.Index, d.Position),
            InputEventMouseButton { ButtonIndex: MouseButton.Left } b when b.Device != InputEvent.DeviceIdEmulation =>
                b.Pressed ? KeyWindow is { TakesMouse: true } && KeyFingerDown(KeyMouse, b.Position, vp) : KeyFingerUp(KeyMouse),
            InputEventMouseMotion m when m.Device != InputEvent.DeviceIdEmulation => KeyFingerMove(KeyMouse, m.Position),
            _ => false,
        };
        if (took) vp.SetInputAsHandled();
        return took;
    }

    bool KeyFingerDown(int finger, Vector2 at, Viewport vp)
    {
        if ((uint)finger >= HeldKeys.Fingers || KeyWindow is not { } keys || instrumentMovie.View is not { } view || As3View.TopAt(vp, at) != view) return false;
        var on = view.ToStage(at);
        if (!keys.FingerDown(finger, on.X, on.Y)) return false;
        keyFingers |= 1u << finger;
        keyWindow = keys;
        return true;
    }

    bool KeyFingerMove(int finger, Vector2 at)
    {
        if ((uint)finger >= HeldKeys.Fingers || (keyFingers & 1u << finger) == 0) return false;
        if (KeyWindow is { } keys && keys == keyWindow && instrumentMovie.View is { } view)
        {
            var on = view.ToStage(at);
            keys.FingerMove(finger, on.X, on.Y);
        }
        return true;
    }

    bool KeyFingerUp(int finger)
    {
        if ((uint)finger >= HeldKeys.Fingers || (keyFingers & 1u << finger) == 0) return false;
        keyFingers &= ~(1u << finger);
        if (KeyWindow == keyWindow) keyWindow?.FingerUp(finger);
        if (keyFingers == 0) keyWindow = null;
        return true;
    }

    /// <summary>The program lost the focus: no release of a key or a finger comes any more, so no note goes on.</summary>
    void ReleaseInstrumentKeys()
    {
        keyFingers = 0;
        keyWindow = null;
        instrumentKeys.Clear();         // a press of this frame would begin a note that nothing ends
        if (InstrumentOpen) instrumentDialog.ReleaseNotes();
    }
}
