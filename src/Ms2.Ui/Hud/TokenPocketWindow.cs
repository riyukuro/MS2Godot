namespace Ms2.Ui.Hud;

public enum TokenPocketPart { None, Panel, Bar, Close, Row }

/// <summary>A place of the token pocket.</summary>
public readonly record struct TokenPocketHit(TokenPocketPart Part, int Index = 0)
{
    // the generated comparison goes through a comparer per type, which a release build compiles at the first open
    public bool Equals(TokenPocketHit o) => Part == o.Part && Index == o.Index;
    public override int GetHashCode() => (int)Part << 8 ^ Index;
}

[Flags]
public enum TokenPocketDirty { None, Rows = 1, Look = 2, All = 3 }

/// <summary>
/// The token pocket without its movie: a title bar, and a row with sign and amount per currency. The two backgrounds
/// grow with the rows (OnLoadComplete @0x141351af0).
/// </summary>
public sealed partial class TokenPocketWindow : IDrawnWindow
{
    public const double Width = 184, BarHeight = 48, InnerX = 7, InnerY = 46, InnerWidth = 170;
    /// <summary>The first row, the step to the next (AddTokenSlot @0x141352cf0) and a row's own size.</summary>
    public const double RowX = 0xe, RowY = 0x32, RowStep = 0x17, RowWidth = 160, RowHeight = 24;
    public static readonly ChatRect Close = new(148, 11, 26, 27);

    public TokenPocketModel Model { get; } = new();
    public Action Changed { get; set; }
    public Action CloseAsked, WindowDrag, WindowDrop;
    /// <summary>The mouse went from one place to another.</summary>
    public Action<TokenPocketHit, TokenPocketHit> Hovered;
    public TokenPocketHit Hover { get; private set; }
    public TokenPocketHit Pressed { get; private set; }

    public TokenPocketWindow()
    {
        Model.Size = () => (Width, Height);
        Model.Changed = () => Mark(TokenPocketDirty.Rows);
    }

    /// <summary>The dark picture behind the rows, and the window around it.</summary>
    public static double InnerHeightOf(int rows) => RowY + rows * RowStep - 0x2c;
    public static double HeightOf(int rows) => InnerHeightOf(rows) + 0x37;
    public double Height => HeightOf(Model.Rows.Count);

    public static ChatRect RowBox(int i) => new(RowX, RowY + i * RowStep, RowWidth, RowStep);

    TokenPocketDirty dirty = TokenPocketDirty.All;
    void Mark(TokenPocketDirty what) { dirty |= what; Changed?.Invoke(); }
    public bool Dirty => dirty != TokenPocketDirty.None;
    public void MarkAll() => Mark(TokenPocketDirty.All);
    public TokenPocketDirty TakeDirty() { var was = dirty; dirty = TokenPocketDirty.None; return was; }
    public void Wake() => MarkAll();

    public TokenPocketHit HitTest(double x, double y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height) return default;
        if (Close.Has(x, y)) return new(TokenPocketPart.Close);
        if (y < BarHeight) return new(TokenPocketPart.Bar);
        int row = (int)Math.Floor((y - RowY) / RowStep);
        return row >= 0 && row < Model.Rows.Count && RowBox(row).Has(x, y) ? new(TokenPocketPart.Row, row) : new(TokenPocketPart.Panel);
    }

    public static bool Takes(TokenPocketPart p) => p is TokenPocketPart.Close or TokenPocketPart.Bar;

    public string StateOf(TokenPocketHit h) => Pressed == h && Hover == h ? "down" : Hover == h ? "over" : "up";

    /// <summary>A row says what its currency is for (AddTokenSlot: tooltipAlign 5).</summary>
    public (string Key, ChatRect At, int Align)? TooltipOf(TokenPocketHit h) =>
        h.Part == TokenPocketPart.Row && h.Index < Model.Rows.Count
            ? (Model.Rows[h.Index].TextKey, new(RowX, RowY + h.Index * RowStep, RowWidth + 2, RowHeight + 2), 5) : null;

    bool barTaken;
    public bool Pressing => Pressed.Part != TokenPocketPart.None;
    public bool Counting => false;
    public void Advance(double dt) { }

    void Look(TokenPocketHit hover, TokenPocketHit pressed)
    {
        hover = Lights.Of(hover, pressed, default);
        if (Hover == hover && Pressed == pressed) return;
        var from = Hover;
        (Hover, Pressed) = (hover, pressed);
        Mark(TokenPocketDirty.Look);
        if (from != hover) Hovered?.Invoke(from, hover);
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

    static readonly PressSounds PartSounds = PressSounds.Of((TokenPocketPart.None, "no part"), (TokenPocketPart.Panel, "the window's picture"),
        (TokenPocketPart.Bar, "the title bar"), (TokenPocketPart.Row, "a currency, which only has a text"));
    public PressSounds Sounds => PartSounds;
    public string PressSound(double x, double y) => HitTest(x, y).Part is var p && Takes(p) ? PartSounds[(int)p] : null;

    public void MouseDown(double x, double y)
    {
        MouseMove(x, y);
        if (!Takes(Hover.Part)) return;
        Look(Hover, Hover);
        if (Hover.Part != TokenPocketPart.Bar) return;
        barTaken = true;
        WindowDrag?.Invoke();
    }

    public void MouseUp(double x, double y, bool shift = false)
    {
        var from = Pressed;
        LetGo();
        MouseMove(x, y);
        if (from.Part != TokenPocketPart.None && Hover == from) Click(from);
    }

    void Click(TokenPocketHit on)
    {
        if (on.Part == TokenPocketPart.Close) CloseAsked?.Invoke();
    }

    public void RightDown(double x, double y) { }
    public void RightUp(double x, double y) { }
    public bool Wheel(double x, double y, int steps) => false;
}
