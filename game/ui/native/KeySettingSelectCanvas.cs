using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The control presets' window drawn natively: the picture of <see cref="KeySettingSelectWindow"/>.</summary>
public sealed partial class KeySettingSelectCanvas : GuildCanvasBase
{
    public const string Movie = "uikeysettingselectdialog";
    const string Dialog = "UIKeySettingSelectDialog", Choose = "export_btn_lobby_main";
    static readonly string[] Columns = ["UIKeySettingDialog_btn_bg", "UIKeySettingDialog_btn_bg02"], Infos = ["m_info1", "m_info2"],
        Captions = ["$s_keysetting_select_default_button", "$s_keysetting_select_mouse_button"];
    static readonly StringName NodeName = "KeySettingSelectCanvas";

    readonly KeySettingSelectWindow win;
    /// <summary>What it draws (for the scripted runs).</summary>
    public KeySettingSelectWindow Window => win;
    DrawLayer back, infos;
    readonly Part[] columns = new Part[KeySettingSelectWindow.Presets], buttons = new Part[KeySettingSelectWindow.Presets];
    readonly DrawLayer[] lights = new DrawLayer[KeySettingSelectWindow.Presets];

    public KeySettingSelectCanvas(KeySettingSelectWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    static NativePicture Info(NativePictures p, int i) => p.Get(Dialog + "/" + Infos[i], 0);

    /// <summary>Everything the window can show.</summary>
    public static void Ask(NativePictures p)
    {
        Own(p, Dialog);
        for (int i = 0; i < KeySettingSelectWindow.Presets; i++) { Rests(p, Columns[i]); Info(p, i); }
        Rests(p, Choose);
    }

    protected override void Make()
    {
        back = NewLayer();
        for (int i = 0; i < columns.Length; i++) columns[i] = NewPart(Columns[i], i, DrawColumn);
        for (int i = 0; i < buttons.Length; i++)
        {
            buttons[i] = NewPart(Choose, i, DrawButton);
            lights[i] = NewLayer(additive: true);
        }
        infos = NewLayer();
    }

    protected override void Fill()
    {
        var d = win.TakeDirty();
        if (!Filled) d = KeySettingSelectDirty.All;
        if ((d & KeySettingSelectDirty.Back) != 0)
        {
            back.Clear();
            Ground(back, Dialog, Vector2.Zero);
            infos.Clear();
            for (int i = 0; i < Infos.Length; i++)
            {
                var pic = Info(pics, i);
                var at = pics.PlaceOf(Dialog, Infos[i]) ?? Vector2.Zero;
                DrawPicture(infos, pic, at);
                foreach (var t in pic.Texts) Lines(infos, t, assets.Str(t.Initial), at);
            }
        }
        for (int i = 0; i < columns.Length; i++)
        {
            Show(columns[i], win.Lit(i) ? "over" : "up");
            Show(buttons[i], win.StateOf(i));
        }
    }

    void DrawColumn(Part p)
    {
        var box = KeySettingSelectWindow.ColumnBox(p.Index);
        DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), At(box.X, box.Y));
    }

    void DrawButton(Part p)
    {
        var box = KeySettingSelectWindow.ButtonBox(p.Index);
        var at = At(box.X, box.Y);
        var pic = pics.Get(Choose, p.Frame);
        DrawPicture(p.Layer, pic, at);
        One(p.Layer, Named(pic, TextField), assets.Str(Captions[p.Index]), at);
        lights[p.Index].Clear();
        DrawPicture(lights[p.Index], pic, at, add: true);
    }
}
