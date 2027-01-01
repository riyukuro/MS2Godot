using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Launch;
using Ms2.Ui.Phone;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui.Launch;

/// <summary>The question about a server's own data over the whole screen: what lies under it takes no press.</summary>
public abstract partial class ServerDataPage : Control
{
    public readonly ServerDataForm Form;

    protected ServerDataPage(ServerDataForm form)
    {
        Form = form;
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
    }

    /// <summary>The form shows something else.</summary>
    public abstract void Follow();
    public abstract void Relayout();
    protected abstract void Step(int by);
    protected abstract void Enter();

    /// <summary>A key while nothing lies over the page.</summary>
    public void Pressed(InputEventKey e)
    {
        switch (e.Keycode)
        {
            case Key.Tab: Step(e.ShiftPressed ? -1 : 1); break;
            case Key.Backtab or Key.Up or Key.Left: Step(-1); break;
            case Key.Down or Key.Right: Step(1); break;
            case Key.Enter or Key.KpEnter when !e.Echo: Enter(); break;
            case Key.Escape when !e.Echo: Form.Back(); break;
        }
    }
}

/// <summary>The question with a mouse, the keys and a pad: a window in the middle of the screen.</summary>
public sealed partial class ServerDataDesktopPage : ServerDataPage
{
    const float Edge = 8, OverMovies = 1.2f;
    static readonly Color shade = new(0, 0, 0, 0.45f);

    public readonly ServerDataWindow Window;
    internal readonly ServerDataCanvas Canvas;
    /// <summary>Screen pixels of one of the window's, and where its corner is.</summary>
    public float Unit { get; private set; }
    public Vector2 Corner { get; private set; }

    internal ServerDataDesktopPage(ServerDataForm form, UiAssets assets, NativeWindowArt art, Action<string> missing) : base(form)
    {
        Window = new ServerDataWindow(form);
        Canvas = new ServerDataCanvas(Window, assets, art, missing);
    }

    public override void _Ready()
    {
        MouseExited += Window.MouseGone;
        Relayout();
        AddChild(Canvas);
        Canvas.TextChanged();
    }

    public override void _Draw() => DrawRect(new Rect2(Vector2.Zero, Size), shade);

    public override void Follow() => Window.Follow();

    public static float UnitFor(Vector2 screen, float movies, float texts)
    {
        float k = Math.Max(1, OverMovies * movies) * Math.Max(1, texts);
        return Math.Min(k, Math.Min(screen.X / ((float)ServerDataWindow.Wide + 2 * Edge), screen.Y / ((float)ServerDataWindow.High + 2 * Edge)));
    }

    public override void Relayout()
    {
        Vector2 screen = ScreenMode.PixelSize(GetWindow());
        Unit = UnitFor(screen, (float)UiScale.For(screen), Settings.TextSize / 100f);
        Corner = ((screen - new Vector2((float)ServerDataWindow.Wide, (float)ServerDataWindow.High) * Unit) / 2).Round();
        (Canvas.Position, Canvas.Scale) = (Corner, new Vector2(Unit, Unit));
        if (Canvas.IsInsideTree()) Canvas.TextChanged();
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouse mouse) return;
        var at = (mouse.Position - Corner) / Unit;
        switch (mouse)
        {
            case InputEventMouseMotion: Window.MouseMove(at.X, at.Y); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }:
                if (Window.PressSound(at.X, at.Y) is { } sound) Ms2.Ui.UiSound.PlayName(sound);     // no host plays it for this window
                Window.MouseDown(at.X, at.Y);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left }: Window.MouseUp(at.X, at.Y, mouse.ShiftPressed); break;
        }
        if (IsInsideTree()) AcceptEvent();
    }

    protected override void Step(int by) => Window.Step(by);
    protected override void Enter() => Window.Enter();
}

/// <summary>The question on a phone.</summary>
public sealed partial class ServerDataPhonePage : ServerDataPage
{
    sealed class Host(ServerDataPhoneWindow window) : PhoneWindowHost(LoginCanvas.Movie, window, 1, 1)
    {
        public override void Release() { }
    }

    sealed partial class Drawing(Host host, UiAssets assets, PhoneSet set, Action<string> missing)
        : PhoneCanvas(LoginCanvas.Movie, host, assets, set.Art, set.Ink, _ => null, missing);

    public readonly ServerDataPhoneWindow Window;
    readonly PhoneCanvas canvas;

    internal ServerDataPhonePage(ServerDataForm form, UiAssets assets, PhoneSet set, Action<string> missing) : base(form)
    {
        Window = new ServerDataPhoneWindow(form, set.Kit());
        canvas = new Drawing(new Host(Window), assets, set, missing);
    }

    public override void _Ready() => AddChild(canvas);
    public override void Follow() => Window.Follow();
    public override void Relayout() { }     // another screen gets another page

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouse mouse) return;
        double x = mouse.Position.X, y = mouse.Position.Y;
        switch (mouse)
        {
            case InputEventMouseMotion: Window.MouseMove(x, y); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }: Window.MouseDown(x, y); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left }: Window.MouseUp(x, y, false); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true }: Window.Wheel(x, y, 1); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true }: Window.Wheel(x, y, -1); break;
            default: return;
        }
        if (Window.Counting) Window.Wake();
        if (IsInsideTree()) AcceptEvent();
    }

    protected override void Step(int by) => Window.Step(by);
    protected override void Enter() => Window.Enter();
}
