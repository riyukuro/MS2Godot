using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The picture beside the list of servers and the box that ends the game, drawn natively: <see cref="BannerWindow"/>.</summary>
public sealed partial class BannerCanvas : PlacedCanvas
{
    public const string Movie = "uibanneradvertisingdialog";
    const string Frame6 = "export_bg_06";
    const double Wide = 58, High = 55;
    static readonly StringName NodeName = "BannerCanvas";
    readonly BannerWindow win;

    public BannerCanvas(BannerHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    public static void Ask(NativePictures p) => Ground6(p);
    static NativePicture Ground6(NativePictures p) =>
        p.Get(Frame6, 0, Scaled((BannerWindow.PictureWide + 2 * BannerWindow.Rim) / Wide, BannerWindow.FrameHigh / High));

    protected override bool HasLight => false;
    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        if (!win.Shows) return;
        DrawPicture(back, Ground6(pics), Vector2.Zero);
        GroundIcon(Box(BannerWindow.Rim, BannerWindow.Rim, BannerWindow.PictureWide, BannerWindow.PictureHigh), win.View.Picture);
    }
    protected override Face? FaceOf(in Place p) => null;
}
