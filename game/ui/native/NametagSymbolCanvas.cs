using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The name's symbols drawn natively: the picture of <see cref="NametagSymbolWindow"/>.</summary>
public sealed partial class NametagSymbolCanvas : PlacedCanvas
{
    public const string Movie = "uinametagsymbolsettingdialog";
    const string Dialog = "UINametagSymbolDialog", Row = "UINametagSymbolSettingDialog_renderer", Radio = "UINametagSymbol_radio", Info = "UINametagSymbolDialog_info", Bar = "export_scroll", Mark = "nametag_medium_mark_";
    /// <summary>The frame of a row without a description, and that of a symbol that is earned.</summary>
    const int TitleOnly = 10, Earned = 10;
    /// <summary>The original's texts stand a little lower than their fields, and a title without a description in the middle of the row.</summary>
    static readonly Vector2 titleDown = At(-.2, 2.1), textDown = At(-.2, .9), aloneDown = At(0, 11.6);
    static readonly StringName NodeName = "NametagSymbolCanvas";

    readonly NametagSymbolWindow win;
    readonly NametagSymbolView view;

    public NametagSymbolCanvas(NametagSymbolWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, view) = (host.Window, host.Window.View);
        Name = NodeName;
    }

    static NativePicture RowOf(NativePictures p, bool two) => p.Part(Row, "row", static (n, _) => n is null or "m_title" or "m_desc" or "title", two ? 0 : TitleOnly, Transform2D.Identity);
    static NativePicture Panel(NativePictures p) => p.Part(Dialog, "frame", static (n, _) => n is null or TextField, 0, Transform2D.Identity);
    static NativePicture IconOf(NativePictures p, in NameSymbol s) => p.Get(Mark + s.Icon, s.Locked ? 0 : Earned);

    protected override bool HasLight => false;

    public static void Ask(NativePictures p)
    {
        AskPlain(p, Bar, EmoteWindow.BarWide, NametagSymbolWindow.ListHigh - 2 * EmoteWindow.Arrow);
        Panel(p);
        RowOf(p, true); RowOf(p, false);
        Rests(p, Radio); Rests(p, Info); Rests(p, ButtonA);
    }

    protected override string BarOf(int list) => Bar;
    protected override bool BarStays(int list) => true;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Panel(pics), Vector2.Zero);
        DrawText(back, Named(Panel(pics), TextField), assets.Str("$s_nametag_symbol_title"), Vector2.Zero);
    }

    protected override void DrawRow(int list, int row, RowView v)
    {
        var s = view.Symbols[row];
        bool two = !string.IsNullOrEmpty(s.Text);
        var ground = RowOf(pics, two);
        DrawPicture(v.Under, ground, Vector2.Zero);
        DrawPicture(v.Over, IconOf(pics, s), At(53, 20));
        DrawText(v.Over, Named(ground, two ? "m_title" : "title"), s.Title, two ? titleDown : aloneDown);
        if (two) DrawWhole(v.Over, Named(ground, "m_desc"), s.Text, textDown, middle: true);
    }

    protected override Face? FaceOf(in Place p) => (SymbolSpot)p.Part switch
    {
        SymbolSpot.Symbol => new(Radio) { Off = At(15, 26), Selected = p.Index == view.Chosen },
        SymbolSpot.Info => new(Info),
        SymbolSpot.Accept => new(ButtonA, "$s_common_confirm"),
        SymbolSpot.Cancel => new(ButtonA, "$s_common_cancel"),
        _ => null,
    };
}
