using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>What is picked up by itself drawn natively: the picture of <see cref="LootOptionWindow"/>.</summary>
public sealed partial class LootOptionCanvas : PlacedCanvas
{
    public const string Movie = "uiitemgetoptiondialog";
    const string Dialog = "itemgetopt_dialog", Ground = "export_bg_06", Goods = "export_bg_goods";
    static readonly StringName NodeName = "LootOptionCanvas";
    static readonly double[] heights = [LootOptionWindow.Whole, LootOptionWindow.Whole - LootOptionWindow.Step, LootOptionWindow.Whole - 2 * LootOptionWindow.Step, LootOptionWindow.Whole - 3 * LootOptionWindow.Step];

    readonly LootOptionWindow win;
    readonly LootOptionView view;

    public LootOptionCanvas(LootOptionWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, view) = (host.Window, host.Window.View);
        Name = NodeName;
    }

    /// <summary>The panel and the darker field in it, as high as the lines need.</summary>
    static (NativePicture Panel, NativePicture Field) Grounds(NativePictures p, double high) =>
        (p.Fitted(Dialog, "m_bg", 0, At(LootOptionWindow.Wide, high)), p.Fitted(Dialog, "m_bg2", 0, At(343.95, high - 96)));

    static NativePicture Title(NativePictures p) => p.Part(Dialog, "title", static (n, _) => n == TextField, 0, Transform2D.Identity);

    protected override bool HasLight => false;

    public static void Ask(NativePictures p)
    {
        AskPlain(p, null, 0);
        foreach (double high in heights) Grounds(p, high);
        Title(p);
        Rests(p, CheckBox); Rests(p, ButtonA);
        AskStretched(p, DropDown, LootOptionWindow.GradeWide / DropDownWide);
        AskStretched(p, ListRow, LootOptionWindow.RowWide / ListRowWide);
        p.Get(ListGround, 0, Scaled(LootOptionWindow.GradeWide / ListGroundSize, LootOptionWindow.RowsHigh / ListGroundSize));
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var (panel, field) = Grounds(pics, win.Height);
        DrawPicture(back, panel, Vector2.Zero);
        DrawPicture(back, field, At(7, LootOptionWindow.GoodsY));
        DrawText(back, Named(Title(pics), TextField), assets.Str(LootOptionView.TitleLabel), Vector2.Zero);
    }

    protected override void DrawBox(DrawLayer back, DrawLayer front) => DrawChoices(back, LootOptionWindow.GradeX, LootOptionWindow.RowsY, LootOptionWindow.GradeWide, LootOptionWindow.RowsHigh);

    protected override Face? FaceOf(in Place p)
    {
        switch ((LootOptionSpot)p.Part)
        {
            case LootOptionSpot.Kind:
                var kind = (LootKind)p.Index;
                return new(CheckBox, LootOptionView.LabelOf(kind)) { Selected = view.On(kind), Room = Box(29, 1, p.Width - 28, 26), Off = At(0, LootOptionWindow.KindUp) };
            case LootOptionSpot.Grade: return new(DropDown, LootOptionView.GradeLabel(view.Grade)) { Html = true, Wide = DropDownWide, Selected = win.GradesOpen };
            case LootOptionSpot.GradeRow: return Choice(p, assets.Str(LootOptionView.GradeLabel(p.Index)), p.Index == view.Grade);
            case LootOptionSpot.Accept: return new(ButtonA, LootOptionView.OkLabel);
            case LootOptionSpot.Cancel: return new(ButtonA, LootOptionView.CancelLabel);
            default: return null;
        }
    }
}
