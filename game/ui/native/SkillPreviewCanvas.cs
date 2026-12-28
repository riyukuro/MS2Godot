using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The look at an emote drawn natively: the picture of <see cref="SkillPreviewWindow"/>.</summary>
public sealed partial class SkillPreviewCanvas : PlacedCanvas
{
    public const string Movie = "uiskillpreviewdialog";
    const string Dialog = "UISkillPreviewDialog";
    /// <summary>The depth of the light between the panel, which has its resting tiles, and its icon, and that of the figure.</summary>
    const int LightDepth = 2, FigureDepth = 7;
    static readonly StringName NodeName = "SkillPreviewCanvas";

    readonly SkillPreviewWindow win;
    readonly Func<Texture2D> figure;

    /// <param name="figure">The picture of the figure, null while there is none.</param>
    public SkillPreviewCanvas(SkillPreviewWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Func<Texture2D> figure, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, this.figure) = (host.Window, figure);
        Name = NodeName;
    }

    static readonly Func<string, string, bool> unnamed = static (n, _) => string.IsNullOrEmpty(n), hint = static (n, _) => string.IsNullOrEmpty(n) || n is "m_mouseRClick" or "m_mouseWheel";
    static NativePicture Panel(NativePictures p) => p.Part(Dialog, "panel", static (n, s) => string.IsNullOrEmpty(n) || s == Efc, 0, Transform2D.Identity, to: LightDepth);
    static NativePicture Icon(NativePictures p) => p.Part(Dialog, "icon", unnamed, 0, Transform2D.Identity, from: LightDepth + 1, to: FigureDepth - 1);
    static NativePicture Hints(NativePictures p) => p.Part(Dialog, "hints", hint, 0, Transform2D.Identity, from: FigureDepth + 1);

    public static void Ask(NativePictures p)
    {
        AskCommon(p, null, 0);
        Panel(p); Icon(p); Hints(p);
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Panel(pics), Vector2.Zero);
        DrawPicture(front, Icon(pics), Vector2.Zero);
        DrawText(front, Named(pics.Get("export_label_title"), TextField), assets.Str(SkillPreviewView.TitleLabel), pics.PlaceOf(Dialog, "m_title") ?? At(78, 19));
        if (win.View.FigureShown && figure() is { } tex)
        {
            front.Pages.Add(tex);
            RenderingServer.CanvasItemAddTextureRect(front.Id, Box(SkillPreviewWindow.FigureX, SkillPreviewWindow.FigureY, SkillPreviewView.FigureWide, SkillPreviewView.FigureHigh), tex.GetRid(), false, Colors.White);
        }
        DrawPicture(front, Hints(pics), Vector2.Zero);
    }

    protected override Face? FaceOf(in Place p) => (SkillPreviewSpot)p.Part == SkillPreviewSpot.Close ? new(Exit) : null;
}
