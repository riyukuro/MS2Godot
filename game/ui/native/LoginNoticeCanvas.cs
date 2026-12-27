using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The notice at the character list drawn natively: the picture of <see cref="LoginNoticeWindow"/>.</summary>
public sealed partial class LoginNoticeCanvas : PlacedCanvas
{
    public const string Movie = "uiloginnotice";
    const string Dialog = "UILoginNotice", CreateButton = "export_btn_lobby_main", CloseButton = "UILoginNotice_CloseButton";
    static readonly StringName NodeName = "LoginNoticeCanvas";
    static readonly Func<string, string, bool> unnamed = static (n, _) => n is null;

    public LoginNoticeCanvas(LoginNoticeWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing) => Name = NodeName;

    static NativePicture Ground(NativePictures p) => p.Part(Dialog, "ground", unnamed, 0, Transform2D.Identity);

    public static void Ask(NativePictures p)
    {
        Ground(p);
        Rests(p, CreateButton);
        Rests(p, CloseButton);
    }

    protected override bool HasLight => false;
    protected override void DrawGround(DrawLayer back, DrawLayer front) => DrawPicture(back, Ground(pics), Vector2.Zero);
    protected override Face? FaceOf(in Place p) => (LoginNoticeSpot)p.Part switch
    {
        LoginNoticeSpot.Create => new(CreateButton, LoginNoticeWindow.CreateWord) { Off = new Vector2(-6, -5), Most = LobbyButtonRoom },
        // the cross's "up" has no stop of its own: it runs on into "over" and rests there, so the client's notice shows the light one always
        LoginNoticeSpot.Close => new(CloseButton) { State = StateOf(p.Hit) == "up" ? "over" : null },
        _ => null,
    };
}
