using Godot;
using Ms2.Ui;

namespace Ms2Godot.Ui;

/// <summary>
/// The press sound of the engine's plain controls, which our own pages without the client's art are made of (the setup's forms, the server
/// select page without game files, the banners): the sound every button of the original's windows asks for as its down state starts
/// (<see cref="UiSound.ButtonClick"/>). Resting the pointer on one is silent there: the button_over row names no sound.
/// </summary>
static class ButtonClicks
{
    public static void Click() => UiSound.Play(UiSound.ButtonClick);

    /// <summary>A button, a check box or a drop-down list, whose rows click too. On a phone the tap clicks (<see cref="ClicksOnTap"/>).</summary>
    public static T Clicks<T>(this T b) where T : BaseButton
    {
        if (Settings.Phone) b.ClicksOnTap(); else b.ButtonDown += Click;
        if (b is OptionButton list) list.GetPopup().IndexPressed += _ => Click();
        return b;
    }

    /// <summary>For a finger: a press may begin a swipe there, so the tap clicks, as in the phone windows. Comes before what the tap does.</summary>
    public static T ClicksOnTap<T>(this T b) where T : BaseButton
    {
        b.Pressed += Click;
        return b;
    }

    public static ConfirmationDialog Clicks(this ConfirmationDialog d)
    {
        d.GetOkButton().ButtonDown += Click;
        d.GetCancelButton().ButtonDown += Click;
        d.CloseRequested += Click;
        return d;
    }

    /// <summary>A game pad's A is not bound to ui_accept (the front end's pad layer does that for its own screens): it presses the button here.</summary>
    public static T TakesPad<T>(this T b) where T : BaseButton
    {
        b.GuiInput += e =>
        {
            if (e is not InputEventJoypadButton { ButtonIndex: JoyButton.A, Pressed: true }) return;
            b.AcceptEvent();
            if (b.Disabled) return;
            b.EmitSignal(BaseButton.SignalName.ButtonDown);     // one of the two clicks
            b.EmitSignal(BaseButton.SignalName.Pressed);
        };
        return b;
    }
}
