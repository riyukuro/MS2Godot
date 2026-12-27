using Godot;
using Ms2.Ui.Launch;
using Ms2.Ui.Phone;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui.Launch;

/// <summary>The window that makes an account as a page over the whole screen of a phone (<see cref="RegisterPhoneWindow"/>).</summary>
/// <remarks>STILL-OPEN: the engine's text fields give a phone's password manager no hints ("new user name", "new password"), and the
/// keyboard's own key no word ("next", "done"): it is Enter on every field.</remarks>
sealed partial class RegisterPhonePage : RegisterPage
{
    /// <summary>The window has no movie and no stage of the client under it: the page brings it the finger.</summary>
    sealed class Host(RegisterPhoneWindow window) : PhoneWindowHost(LoginCanvas.Movie, window, 1, 1)
    {
        public override void Release() { }
    }

    sealed partial class Drawing(Host host, UiAssets assets, PhoneSet set, Action<string> missing) : PhoneCanvas(LoginCanvas.Movie, host, assets, set.Art, set.Ink, _ => null, missing);

    readonly UiAssets assets;
    internal RegisterPhoneWindow Window { get; }
    internal PhoneSet Look { get; }
    readonly Drawing canvas;
    /// <summary>The part of the screen the fields move in; nothing of them is seen or pressed beside it.</summary>
    readonly Control view = new() { Name = "Fields", ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };

    public RegisterPhonePage(RegisterForm form, UiAssets assets, PhoneSet set, Action close, Action<string> missing) : base(form)
    {
        (this.assets, Look) = (assets, set);
        Name = "RegisterPhonePage";
        Window = new RegisterPhoneWindow(form, set.Kit()) { CloseAsked = close, Streaming = Settings.StreamerMode };
        canvas = new Drawing(new Host(Window), assets, set, missing) { Name = "RegisterPhoneCanvas" };
        Fields = new RegisterFields(view, form, assets, Colors.White, _ => { });
        foreach (var e in Fields.Edits)
        {
            // a press on a field that is not being written may begin a swipe: it is the page's
            e.MouseFilter = MouseFilterEnum.Ignore;
            e.FocusEntered += FocusMoved;
            e.FocusExited += FocusMoved;
        }
    }

    public override void _Ready()
    {
        AddChild(canvas);
        AddChild(view);
        Window.FieldsChanged = PlaceFields;
        Window.FieldWanted = (n, choose) =>
        {
            if (n < 0) { Fields.Release(); return; }
            Fields.Follow();        // after an answer they can be written in again
            Fields.Focus(n, choose);
            FrontEndPadLayer.AskKeyboard();
        };
        PlaceFields();
    }

    internal override void StreamingChanged()
    {
        Window.Streaming = Settings.StreamerMode;
        base.StreamingChanged();
    }

    public override void _Notification(int what)
    {
        if (what is (int)NotificationApplicationFocusOut or (int)NotificationApplicationPaused) Window?.HidePasswords();
    }

    void FocusMoved() => Callable.From(() =>
    {
        if (!IsInsideTree()) return;
        Window.Written = Fields.Written;
        for (int i = 0; i < 3; i++) Fields.Edits[i].MouseFilter = i == Fields.Written ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
        PlaceFields();
    }).CallDeferred();

    bool placing;
    void PlaceFields()
    {
        if (placing) return;        // laying the page out tells of it
        placing = true;
        Window.Settle();
        placing = false;
        Fields.Shown = Window.Shows;
        var at = PhonePainter.R(Window.View);
        (view.Position, view.Size) = (at.Position, at.Size);
        int size = Window.LineSize;
        var font = assets.FontFor("$Font_SD_Neo_1", false, 0, UiAssets.HalfSubpixel(size));
        for (int i = 0; i < 3; i++) Fields.Place(i, PhonePainter.R(Window.TextOf(i)), font, size);
    }

    public override void _Process(double delta) => Window.Keyboard = (int)TouchDisplay.Keyboard(GetViewport());

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouse mouse) return;
        var at = mouse.Position;
        switch (e)
        {
            case InputEventMouseMotion: Window.MouseMove(at.X, at.Y); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } b:
                if (b.Pressed) Window.MouseDown(at.X, at.Y); else Window.MouseUp(at.X, at.Y, false);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } b:
                Window.Wheel(at.X, at.Y, b.ButtonIndex == MouseButton.WheelUp ? 1 : -1);
                break;
            default: return;
        }
        if (Window.Counting) Window.Wake();
        if (IsInsideTree()) AcceptEvent();
    }

    internal override string FocusName => Window.Focus.ToString();

    internal override bool Pressed(InputEventKey k)
    {
        switch (k.Keycode)
        {
            case Key.Tab or Key.Backtab: Window.Step(k.ShiftPressed || k.Keycode == Key.Backtab ? -1 : 1); return true;
            case Key.Up: Window.Step(-1); return true;
            case Key.Down: Window.Step(1); return true;
            case Key.Enter or Key.KpEnter: if (!k.Echo) Window.Enter(); return true;
            case Key.Escape: if (!k.Echo) Window.Back(); return true;
            default: return false;
        }
    }

    /// <summary>The device's back key: with the keyboard up it puts that away, then it is Cancel.</summary>
    internal override void GoBack()
    {
        if (TouchDisplay.Keyboard(GetViewport()) > 0f && Fields.Written >= 0) Fields.Release(); else Window.Back();
    }
}
