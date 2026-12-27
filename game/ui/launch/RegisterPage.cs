using Godot;
using Ms2.Ui.Launch;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui.Launch;

/// <summary>One look of the window that makes an account, over the login screen: the desktop's or the page for fingers. What it shows and
/// does is the <see cref="RegisterForm"/>'s, which outlives a change of the look. It takes the whole screen's mouse and fingers, so
/// nothing of the login window is reached under it.</summary>
abstract partial class RegisterPage : Control
{
    public RegisterForm Form { get; }
    internal RegisterFields Fields { get; private protected init; }

    protected RegisterPage(RegisterForm form)
    {
        Form = form;
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
    }

    /// <summary>A key, or the pad's press as one: whether the page used it.</summary>
    internal abstract bool Pressed(InputEventKey key);
    /// <summary>The part the keys and the pad stand on, by name; for the checks.</summary>
    internal abstract string FocusName { get; }
    /// <summary>The screen's size, the interface's or the texts' changed.</summary>
    internal virtual void Relayout() { }
    /// <summary>A device's back key.</summary>
    internal abstract void GoBack();
    /// <summary>The streamer mode went on or off.</summary>
    internal virtual void StreamingChanged() => Fields.Follow();
}

/// <summary>
/// The three text fields of the window: the engine's own, over the boxes the page draws, so that the clipboard, a device's keyboard and a
/// password manager that types work in them as in every other field. The two passwords are never readable, but while the player asks for
/// it on a phone (<see cref="Shown"/>), cannot be copied, and take no letters that are put together from several keys.
/// </summary>
sealed class RegisterFields
{
    readonly RegisterForm form;
    readonly LineEdit[] edits = new LineEdit[3];
    internal IReadOnlyList<LineEdit> Edits => edits;
    readonly PhoneInk ink;
    readonly Color color, dimmed;
    bool shown;

    /// <param name="took">A field got the keys, by a press on it.</param>
    public RegisterFields(Control on, RegisterForm form, UiAssets assets, Color color, Action<int> took)
    {
        (this.form, this.color, dimmed) = (form, color, color with { A = 0.5f });
        ink = new PhoneInk(assets, _ => 0);
        using var none = new StyleBoxEmpty();
        for (int i = 0; i < edits.Length; i++)
        {
            int n = i;
            var e = edits[i] = new LineEdit
            {
                Name = i == 0 ? "NewId" : i == 1 ? "NewPassword" : "NewPasswordAgain", Flat = true, CaretBlink = true, SecretCharacter = "*", ContextMenuEnabled = false, MaxLength = RegisterForm.Longest,
                VirtualKeyboardType = i == 0 ? LineEdit.VirtualKeyboardTypeEnum.Url : LineEdit.VirtualKeyboardTypeEnum.Password,
                AccessibilityName = form.Text(i == 0 ? RegisterText.Id : i == 1 ? RegisterText.Password : RegisterText.Again),
            };
            foreach (var s in new[] { "normal", "focus", "read_only" }) e.AddThemeStyleboxOverride(s, none);
            e.AddThemeColorOverride("font_color", color);
            e.AddThemeColorOverride("font_uneditable_color", dimmed);
            e.AddThemeColorOverride("caret_color", color);
            e.AddThemeConstantOverride("minimum_character_width", 0);
            e.TextChanged += text => { form.Type(RegisterField.Id + n, text); Stand(n); };
            e.FocusEntered += () => { if (n > 0) NoComposing(e); took(n); };
            on.AddChild(e);
        }
        Follow();
    }

    /// <summary>The engine turns the composing of letters on for the field that got the keys; a password is of single signs.</summary>
    static void NoComposing(LineEdit e) => Callable.From(() =>
    {
        if (GodotObject.IsInstanceValid(e) && e.HasFocus() && DisplayServer.HasFeature(DisplayServer.Feature.Ime)) DisplayServer.WindowSetImeActive(false);
    }).CallDeferred();

    /// <summary>Both passwords can be read.</summary>
    public bool Shown { get => shown; set { shown = value; Follow(); } }

    /// <summary>The field with the keys, -1 for none.</summary>
    public int Written { get { for (int i = 0; i < edits.Length; i++) if (edits[i].HasFocus()) return i; return -1; } }

    /// <summary>The fields hold what the form has, and can be written in while it takes something. The id cannot be read on a stream.</summary>
    public void Follow()
    {
        bool open = !form.Busy && !form.Done;
        for (int i = 0; i < edits.Length; i++)
        {
            var e = edits[i];
            string text = i == 0 ? form.Id : i == 1 ? form.Password : form.Again;
            if (e.Text != text) { e.Text = text; if (e.HasFocus()) FrontEndPadLayer.ControlTextChanged(); Stand(i); }
            bool secret = i == 0 ? Settings.StreamerMode : !shown || Settings.StreamerMode;
            if (e.Secret != secret) { e.Secret = secret; Stand(i); }
            if (e.Editable == open) continue;
            e.Editable = open;
            e.FocusMode = open ? Control.FocusModeEnum.All : Control.FocusModeEnum.None;
        }
    }

    public void Focus(int field, bool choose)
    {
        var e = edits[field];
        if (!e.Editable) return;
        if (!e.HasFocus()) { e.GrabFocus(); e.CaretColumn = e.Text.Length; }
        if (choose) e.SelectAll();
    }

    public void Release() { foreach (var e in edits) if (e.HasFocus()) e.ReleaseFocus(); }

    readonly (Rect2 Box, Font Font, int Size)[] places = new (Rect2, Font, int)[3];

    // again with each change of the text, for a letter of another font changes the line
    void Stand(int field)
    {
        if (places[field] is not { Font: { } font } p) return;
        edits[field].Position = new Vector2(MathF.Round(p.Box.Position.X), MathF.Round(p.Box.Position.Y + ink.FieldTop(edits[field], font, p.Size, p.Box.Size.Y)));
    }

    /// <summary>Puts a field where its text is written, the capitals of its line in the box's middle as the drawn labels have theirs.</summary>
    public void Place(int field, Rect2 box, Font font, int size)
    {
        var e = edits[field];
        if (places[field].Font != font || places[field].Size != size)
        {
            e.AddThemeFontOverride("font", font);
            e.AddThemeFontSizeOverride("font_size", size);
        }
        e.Size = box.Size;
        places[field] = (box, font, size);
        Stand(field);
    }
}

/// <summary>The window of the client's art in the middle of the screen, for a mouse, the keys and a pad.</summary>
sealed partial class RegisterDesktopPage : RegisterPage
{
    const float Edge = 8, TextSide = 10;
    /// <summary>The window's units over those of the login screen's movies: its fields and letters are as large as the form's.</summary>
    const float OverMovies = 1.2f;
    static readonly Color Shade = new(0, 0, 0, 0.45f);

    internal RegisterWindow Window { get; }
    internal RegisterCanvas Canvas { get; }
    readonly UiAssets assets;
    /// <summary>Pixels of a unit, and the window's corner.</summary>
    internal float Unit { get; private set; } = 1;
    internal Vector2 Corner { get; private set; }

    public RegisterDesktopPage(RegisterForm form, UiAssets assets, NativeWindowArt art, Action close, Action<string> missing) : base(form)
    {
        this.assets = assets;
        Name = "RegisterDesktopPage";
        Window = new RegisterWindow(form) { CloseAsked = close };
        Canvas = new RegisterCanvas(Window, assets, art, missing);
        Fields = new RegisterFields(this, form, assets, Colors.White, field => Window.Took(AccountSpot.Id + field));
    }

    public override void _Ready()
    {
        MouseExited += Window.MouseGone;
        Window.FieldsChanged = FollowFields;
        Relayout();
        AddChild(Canvas);
        MoveChild(Canvas, 0);
        Canvas.TextChanged();
        FollowFields();
    }

    public override void _Draw() => DrawRect(new Rect2(Vector2.Zero, Size), Shade);

    /// <summary>The pixels of a unit: it goes with the login form (screen, size of the interface), and the size of the texts makes the whole
    /// window larger, never larger than fits. On a small screen it stays large enough to read.</summary>
    internal static float UnitFor(Vector2 screen, float movies, double texts)
    {
        double k = Math.Max(1, OverMovies * movies) * Math.Max(1, texts);
        return (float)Math.Min(k, Math.Min(screen.X / (RegisterWindow.Width + 2 * Edge), screen.Y / (RegisterWindow.Height + 2 * Edge)));
    }

    internal override void Relayout()
    {
        Vector2 screen = ScreenMode.PixelSize(GetWindow());
        Unit = UnitFor(screen, UiScale.For(screen), Settings.TextSize / 100.0);
        Corner = ((screen - new Vector2((float)RegisterWindow.Width, (float)RegisterWindow.Height) * Unit) / 2).Round();
        (Canvas.Position, Canvas.Scale) = (Corner, new Vector2(Unit, Unit));
        if (!Canvas.IsInsideTree()) return;
        Canvas.TextChanged();
        PlaceFields();
    }

    void FollowFields()
    {
        Fields.Follow();
        PlaceFields();
        if (RegisterWindow.IsField(Window.Focus)) Fields.Focus(Window.Focus - AccountSpot.Id, Window.TakeChoice()); else Fields.Release();
    }

    void PlaceFields()
    {
        var (name, units) = Canvas.FieldText;
        int size = Math.Max(1, (int)MathF.Round(units * Unit));
        var font = assets.FontFor(name, false, 0, UiAssets.HalfSubpixel(size));
        for (int i = 0; i < 3; i++)
        {
            var b = Window.BoxOf(AccountSpot.Id + i);
            Fields.Place(i, new Rect2(Corner + new Vector2((float)b.X + TextSide, (float)b.Y) * Unit, new Vector2((float)b.W - 2 * TextSide, (float)b.H) * Unit), font, size);
        }
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouse mouse) return;
        var at = (mouse.Position - Corner) / Unit;
        if (e is InputEventMouseMotion) Window.MouseMove(at.X, at.Y);
        else if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } b) { if (b.Pressed) Window.MouseDown(at.X, at.Y); else Window.MouseUp(at.X, at.Y); }
        if (IsInsideTree()) AcceptEvent();
    }

    internal override string FocusName => Window.Focus.ToString();
    internal override void GoBack() => Window.Escape();

    internal override bool Pressed(InputEventKey k)
    {
        bool typing = Fields.Written >= 0;
        switch (k.Keycode)
        {
            case Key.Tab or Key.Backtab: Window.Tab(k.ShiftPressed || k.Keycode == Key.Backtab ? -1 : 1); return true;
            case Key.Up: Window.Arrow(0, -1); return true;
            case Key.Down: Window.Arrow(0, 1); return true;
            case Key.Left when !typing: Window.Arrow(-1, 0); return true;
            case Key.Right when !typing: Window.Arrow(1, 0); return true;
            case Key.Enter or Key.KpEnter: if (!k.Echo) Window.Enter(); return true;
            case Key.Escape: if (!k.Echo) Window.Escape(); return true;
            default: return false;
        }
    }
}
