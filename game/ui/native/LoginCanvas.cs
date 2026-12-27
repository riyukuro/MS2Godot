using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The login form drawn natively: the picture of <see cref="LoginWindow"/>.</summary>
public sealed partial class LoginCanvas : PlacedCanvas
{
    public const string Movie = "uilogindialog";
    const string Dialog = "login_dialog", Login = "login_btn_login", Lock = "login_btn_lock", Help = "login_btn_help", Line = "login_text_input", Label = "login_text_static", CheckBox = "export_checkbox_black";
    /// <summary>The button's own width; the panel draws it wider, with its letters as they are.</summary>
    const double LoginWide = 140;
    static readonly StringName NodeName = "LoginCanvas";

    readonly LoginWindow win;
    readonly DrawLayer[] entries = new DrawLayer[2];
    readonly NativeFieldView[] fields = new NativeFieldView[2];

    public LoginCanvas(LoginWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    static NativePicture Panel(NativePictures p) => p.Part(p.ClassOf(Dialog, "m_dialog") ?? "", "panel", static (n, _) => n == null, 0, Transform2D.Identity);

    public static void Ask(NativePictures p)
    {
        Panel(p);
        p.Get(Line); p.Get(Label);
        AskStretched(p, Login, LoginWindow.LoginWide / LoginWide);
        Rests(p, Lock);
        Rests(p, Help);
        AskCheck(p, CheckBox);
        AskCheck(p, Lock);
    }

    protected override bool HasLight => false;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Panel(pics), Vector2.Zero);
        var label = Named(pics.Get(Label), TextField);
        DrawText(back, label, assets.Str("$s_login_msg_id"), At(16, LabelY(LoginWindow.IdY)));
        DrawText(back, label, assets.Str("$s_login_msg_pwd"), At(16, LabelY(LoginWindow.PasswordY)));
    }
    static double LabelY(double line) => line == LoginWindow.IdY ? line + 1 : line;

    protected override Face? FaceOf(in Place p) => (LoginSpot)p.Part switch
    {
        LoginSpot.Login => new Face(Login, assets.Str("$s_login_msg_login")) { Wide = LoginWide },
        LoginSpot.Lock => new Face(Lock) { Selected = win.View.SaveId },
        LoginSpot.Help => new Face(Help),
        LoginSpot.LocaleName => new Face(CheckBox, assets.Str("$s_ms2godot_login_locale_name")) { Selected = win.View.LocaleName },
        _ => null,
    };

    // ---- the two lines

    protected override void Make()
    {
        base.Make();
        for (int i = 0; i < fields.Length; i++) fields[i] = NewField(entries[i] = NewLayer(), i == 0 ? win.Id : win.Password);
    }

    protected override void Fill()
    {
        base.Fill();
        var style = StyleOf(Named(pics.Get(Line), TextField));
        foreach (var field in fields)
        {
            var f = field.Field.Field;
            field.Place(style.AsInput(), Place2(f), assets.LineRatios(style.FontClass).Height * style.Size);
            field.Frame(0);
        }
        static Rect2 Place2(Ms2.Avm2.Flash.AsTextField f) => new((float)f.x, (float)f.y, (float)f.width, (float)f.height);
    }

    NativeFieldView Written => win.Written is not { } line ? null : ReferenceEquals(line, win.Id) ? fields[0] : fields[1];
    protected override bool Moves => Written != null;
    protected override void Move(double delta) => Written?.Frame(delta);
}
