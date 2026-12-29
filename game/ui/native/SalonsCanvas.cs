using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The list of the salons drawn natively: the picture of <see cref="SalonsWindow"/>.</summary>
public sealed partial class SalonsCanvas : PlacedCanvas
{
    public const string Movie = "uibeautylistdialog";
    const string Dialog = "UIBeautyListDialog", Salon = "UIBeautyListDialog_btn", Icon = "UIBeautyListDialog_fla.beauty_icon_5";
    /// <summary>The frames of the clip of signs, from the first button to the last, and where the signs stand on theirs.</summary>
    const int IconStep = 10;
    static readonly Vector2[] iconAt = [new(12, 8), new(12, 8), new(12, 9)];
    static readonly StringName NodeName = "SalonsCanvas";
    static readonly Func<string, string, bool> ground = static (n, _) => n != "icon";

    readonly SalonsWindow win;

    public SalonsCanvas(SalonsWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        AskCommon(p, null, 0);
        Frame(p, Dialog);
        Rests(p, Salon, f => p.Part(Salon, "face", ground, f, Transform2D.Identity));
        for (int i = 0; i < iconAt.Length; i++) p.Get(Icon, i * IconStep);
    }

    protected override bool HasLight => false;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var frame = Frame(pics, Dialog);
        DrawPicture(back, frame, Vector2.Zero);
        foreach (var t in frame.Texts) DrawTextWithin(front, t, assets.Str(t.Initial), Vector2.Zero, t.Rect.Size.X - 4);
        for (int i = 0; i < iconAt.Length; i++)
            DrawPicture(Over, pics.Get(Icon, i * IconStep), At(SalonsWindow.ButtonX, SalonsWindow.ButtonY + i * SalonsWindow.ButtonHigh) + iconAt[i]);
    }

    protected override Face? FaceOf(in Place p) => (SalonsSpot)p.Part switch
    {
        SalonsSpot.Close => new(Exit),
        SalonsSpot.Salon => new(Salon, SalonsView.Salons[p.Index].Label) { Part = ground },
        _ => null,
    };
}
