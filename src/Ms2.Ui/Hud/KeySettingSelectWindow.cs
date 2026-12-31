namespace Ms2.Ui.Hud;

public enum KeySettingSelectPart { None, Panel, Bar, Column, Button }

/// <summary>A place of the control presets' window; index 0 the keyboard, 1 the mouse.</summary>
public readonly record struct KeySettingSelectHit(KeySettingSelectPart Part, int Index = 0)
{
    // the generated comparison goes through a comparer per type, which a release build compiles at the first open
    public bool Equals(KeySettingSelectHit o) => Part == o.Part && Index == o.Index;
    public override int GetHashCode() => (int)Part << 8 ^ Index;
}

[Flags]
public enum KeySettingSelectDirty { None, Back = 1, Look = 2, All = 3 }

/// <summary>
/// The choice between the two control presets without its movie: two columns that light up under the mouse, each with a button. It
/// has no close button; it goes away with the choice (or with Escape).
/// </summary>
public sealed partial class KeySettingSelectWindow : IDrawnWindow
{
    /// <summary>The picture, and the title bar, which is wider than it. The original counts the bar when it centres the window; here what
    /// shows stands in the middle.</summary>
    public const double Width = 874, Height = 568, OuterWidth = 897, BarHeight = 43;
    public const int Presets = 2;

    static readonly ChatRect[] columns = [new(12, 55, 429, 513), new(445, 55, 429, 513)];
    static readonly ChatRect[] buttons = [new(112, 427, 228, 79), new(545, 427, 228, 79)];
    public static ChatRect ColumnBox(int i) => columns[i];
    public static ChatRect ButtonBox(int i) => buttons[i];

    public KeySettingSelectModel Model { get; } = new();
    public Action Changed { get; set; }
    public Action WindowDrag, WindowDrop;
    public KeySettingSelectHit Hover { get; private set; }
    public KeySettingSelectHit Pressed { get; private set; }

    public KeySettingSelectWindow()
    {
        Model.Size = static () => (Width, Height);
        Model.Changed = () => Mark(KeySettingSelectDirty.Look);
    }

    KeySettingSelectDirty dirty = KeySettingSelectDirty.All;
    void Mark(KeySettingSelectDirty what) { dirty |= what; Changed?.Invoke(); }
    public bool Dirty => dirty != KeySettingSelectDirty.None;
    public void MarkAll() => Mark(KeySettingSelectDirty.All);
    public KeySettingSelectDirty TakeDirty() { var was = dirty; dirty = KeySettingSelectDirty.None; return was; }
    public void Wake() => MarkAll();

    public KeySettingSelectHit HitTest(double x, double y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height) return default;
        if (y < BarHeight) return new(KeySettingSelectPart.Bar);
        for (int i = 0; i < Presets; i++)
            if (columns[i].Has(x, y)) return new(buttons[i].Has(x, y) ? KeySettingSelectPart.Button : KeySettingSelectPart.Column, i);
        return new(KeySettingSelectPart.Panel);
    }

    bool Takes(KeySettingSelectHit h) => h.Part == KeySettingSelectPart.Bar || h.Part == KeySettingSelectPart.Button && Model.Enabled;

    /// <summary>A column is lit while the mouse is anywhere in it, also with the buttons locked.</summary>
    public bool Lit(int i) => Hover.Index == i && Hover.Part is (KeySettingSelectPart.Column or KeySettingSelectPart.Button);

    /// <summary>A button that is held stays down when the mouse leaves it.</summary>
    public string StateOf(int i)
    {
        var h = new KeySettingSelectHit(KeySettingSelectPart.Button, i);
        return !Model.Enabled ? "disabled" : Pressed == h ? "down" : Hover == h ? "over" : "up";
    }

    bool barTaken;
    public bool Pressing => Pressed.Part != KeySettingSelectPart.None;
    public bool Counting => false;
    public void Advance(double dt) { }

    void Look(KeySettingSelectHit hover, KeySettingSelectHit pressed)
    {
        hover = Lights.Of(hover, pressed, default);
        if (Hover == hover && Pressed == pressed) return;
        (Hover, Pressed) = (hover, pressed);
        Mark(KeySettingSelectDirty.Look);
    }

    public LitParts Lights { get; set; }

    public void MouseMove(double x, double y) => Look(HitTest(x, y), Pressed);
    public void MouseGone() { LetGo(); Look(default, default); }
    public void PressedOutside() => LetGo();

    void LetGo()
    {
        if (barTaken) { barTaken = false; WindowDrop?.Invoke(); }
        Look(Hover, default);
    }

    static readonly PressSounds PartSounds = PressSounds.Of((KeySettingSelectPart.None, "no part"), (KeySettingSelectPart.Panel, "the window's picture"),
        (KeySettingSelectPart.Bar, "the title bar"), (KeySettingSelectPart.Column, "a preset's picture, only its button chooses"));
    public PressSounds Sounds => PartSounds;
    public string PressSound(double x, double y) => HitTest(x, y) is var h && Takes(h) ? PartSounds[(int)h.Part] : null;

    public void MouseDown(double x, double y)
    {
        MouseMove(x, y);
        if (!Takes(Hover)) return;
        Look(Hover, Hover);
        if (Hover.Part != KeySettingSelectPart.Bar) return;
        barTaken = true;
        WindowDrag?.Invoke();
    }

    public void MouseUp(double x, double y, bool shift = false)
    {
        var from = Pressed;
        LetGo();
        MouseMove(x, y);
        if (from.Part != KeySettingSelectPart.None && Hover == from) Click(from);
    }

    void Click(KeySettingSelectHit on)
    {
        if (on.Part == KeySettingSelectPart.Button && Model.Enabled) Model.Chosen(on.Index == 1);
    }

    public void RightDown(double x, double y) { }
    public void RightUp(double x, double y) { }
    public bool Wheel(double x, double y, int steps) => false;
}
