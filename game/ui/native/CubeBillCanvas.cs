using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The bill of a piece or a blueprint drawn by the engine (<see cref="CubeBillWindow"/>) from the pictures of the game's own movie.</summary>
public sealed partial class CubeBillCanvas : PlacedCanvas
{
    public const string Movie = "uiugccubebilldialog";
    const string Dialog = "ugccubebill_dialog", Amount = "ugccubebill_bluemerat", Part = "ugccubebill_merats", Back = "export_bg_06", Goods = "export_bg_goods", Paper = "m_background1", Buy = "export_btn_type_b_156",
        Name1 = "m_name", Money = "m_money";
    static readonly StringName NodeName = "CubeBillCanvas";

    readonly CubeBillWindow win;

    public CubeBillCanvas(CubeBillWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    public CubeBillWindow Window => win;
    protected override bool HasLight => false;

    static NativePicture PaperOf(NativePictures p, double lower) => p.Fitted(Dialog, Paper, 0, At(471, 215 + lower));

    public static void Ask(NativePictures p)
    {
        AskPlain(p, null, 0);
        p.Stretch(Back, 100, 100); p.Stretch(Goods, 100, 100); PaperOf(p, 0);
        foreach (string s in new[] { "m_title", "m_billDescription" }) Only(p, Dialog, s);
        foreach (string s in new[] { Name1, Money }) { Only(p, Amount, s); Only(p, Part, s); }
        Rests(p, Buy);
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var view = win.View;
        double lower = win.Lower;
        DrawPicture(back, pics.Stretch(Back, (float)win.Width, (float)win.Height), Vector2.Zero);
        DrawPicture(back, pics.Stretch(Goods, 472, (float)(216 + lower)), At(7, 7));
        DrawPicture(back, PaperOf(pics, lower), At(8, 8));
        One(back, Middle(Field(Dialog, "m_title")), assets.Str(view.Title), Vector2.Zero);
        Lines(back, Field(Dialog, "m_billDescription"), view.Words, Vector2.Zero);
        double y = CubeBillWindow.LineY;
        foreach (var line in view.Lines)
        {
            string symbol = line.Part ? Part : Amount;
            var at = At(line.Part ? CubeBillWindow.PartX : CubeBillWindow.LineX, y);
            One(back, symbol, Name1, Words(line.Name), at);
            Lines(back, Field(symbol, Money), line.Money, at);
            y += CubeBillWindow.HighOf(line);
        }
    }

    protected override Face? FaceOf(in Place p) => (CubeBillSpot)p.Part switch
    {
        CubeBillSpot.Buy => new(Buy, win.View.Button) { State = win.View.Waits ? "disabled" : null },
        CubeBillSpot.Close => new(Exit),
        _ => null,
    };
}
