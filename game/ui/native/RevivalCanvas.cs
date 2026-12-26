using Godot;
using Ms2.Ui.Hud;
using Dirty = Ms2.Ui.Hud.RevivalState.Dirty;

namespace Ms2Godot.Ui.Native;

/// <summary>The dialog a dead player picks the way back in, drawn natively: the picture of <see cref="RevivalWindowHost"/>'s window
/// (<see cref="NativeWindowCanvas"/>).</summary>
public sealed partial class RevivalCanvas : NativeWindowCanvas
{
    public const string Movie = "uirevivaldialog";
    const string Dialog = "revival_dialog", Frame = Dialog + "/m_dialog", Ground = Dialog + "/m_bg", Tomb = Dialog + "/m_tomb";
    const string TitleField = "m_msgMain", MessageField = "m_msg", Button = "revival_dialog_btn_type_a_342", CheckBox = "export_checkbox_white", TextField = "textField";
    static readonly StringName NodeName = "RevivalCanvas";

    readonly RevivalWindow win;
    readonly Part[] buttons = new Part[2];
    readonly DrawLayer[] lights = new DrawLayer[2];
    DrawLayer back, message;
    Part coupon;

    public RevivalCanvas(RevivalWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
        win.TextHeight = text => string.IsNullOrEmpty(text) ? 0 : BlockOf(Named(Fields(pics), MessageField), text).Height;
    }

    static Vector2 At(double x, double y) => new((float)x, (float)y);
    static Vector2 At((double X, double Y, double Width, double Height) box) => At(box.X, box.Y);

    // ---- the pictures

    static NativePicture Fields(NativePictures p) => p.Part(Dialog, "texts", static (name, _) => name is TitleField or MessageField, 0, Transform2D.Identity);
    static NativePicture GroundOf(NativePictures p, double height) => p.Stretch(Ground, (float)RevivalWindow.GroundWidth, (float)height);
    static NativePicture FrameOf(NativePictures p, double height) => p.Stretch(Frame, (float)RevivalWindow.Width, (float)height);
    static NativePicture TombOf(NativePictures p, bool dark) => p.Get(Tomb, dark ? p.FrameOf(Tomb, "dark") : 0);

    /// <summary>Everything the dialog can show.</summary>
    public static void Ask(NativePictures p)
    {
        Fields(p);
        GroundOf(p, RevivalWindow.GroundHeight);
        FrameOf(p, 297.95);
        TombOf(p, false);
        TombOf(p, true);
        Rests(p, Button);
        Rests(p, CheckBox);
    }

    PictureText Named(NativePicture p, string name)
    {
        foreach (var t in p.Texts) if (t.Name == name) return t;
        pics.Fail("no text field " + name);
        return new PictureText(name, new Rect2(0, 0, 1, 1), default, Vector2.One, new PaintStyle(null, null), "");
    }

    // ---- layers, from the back to the front

    protected override void Make()
    {
        back = NewLayer();
        message = NewLayer();
        coupon = NewPart(CheckBox, 0, DrawCoupon);
        for (int i = 0; i < buttons.Length; i++)
        {
            buttons[i] = NewPart(Button, i, DrawButton);
            lights[i] = NewLayer(true);
        }
    }

    string StateOf(RevivalSpot on) => !win.Enabled(on) ? "disabled" : win.Hover != on ? "up" : win.Pressed == on ? "down" : "over";

    protected override void Fill()
    {
        win.Measure();        // the text size may be another one
        var d = win.TakeDirty();
        if ((d & Dirty.Panel) != 0) DrawBack();
        if ((d & (Dirty.Panel | Dirty.Message)) != 0) DrawMessage();
        if ((d & (Dirty.Panel | Dirty.Coupon)) != 0)
        {
            coupon.State = null;
            string state = StateOf(RevivalSpot.Coupon);
            Show(coupon, win.CouponOn ? "selected_" + state : state);
        }
        ShowButton(0, RevivalSpot.Free, (d & (Dirty.Panel | Dirty.Free)) != 0);
        ShowButton(1, RevivalSpot.Paid, (d & (Dirty.Panel | Dirty.Paid)) != 0);
    }

    void ShowButton(int index, RevivalSpot on, bool anew)
    {
        if (!anew) return;
        if (!win.Offers(index + 1)) { Hide(buttons[index]); lights[index].Clear(); return; }
        Show(buttons[index], StateOf(on));
    }

    // ---- what they show

    void DrawBack()
    {
        back.Clear();
        DrawPicture(back, FrameOf(pics, win.WholeHeight), Vector2.Zero);
        DrawPicture(back, GroundOf(pics, win.Height), At(RevivalWindow.GroundX, RevivalWindow.GroundX));
    }

    void DrawMessage()
    {
        message.Clear();
        DrawPicture(message, TombOf(pics, win.Dark), At(RevivalWindow.TombX, RevivalWindow.TombY));
        var fields = Fields(pics);
        var title = Named(fields, TitleField);
        DrawTextWithin(message, title, assets.Str(win.Dark ? RevivalState.DarkTitleKey : RevivalState.TitleKey), Vector2.Zero, title.Rect.Size.X - 4);
        if (win.Message == "") return;
        var t = Named(fields, MessageField);
        var block = BlockOf(t, win.Message);
        // the field is a rim higher than the text, which stands in its middle
        DrawBlock(message, t, block, At(0, Math.Max(0, (win.MessageHeight - block.Height - 4) / 2)));
    }

    void DrawCoupon(Part p)
    {
        var box = win.CouponBox;
        var at = At(box);
        var pic = pics.Get(CheckBox, p.Frame);
        DrawPicture(p.Layer, pic, at);
        var t = Named(pic, TextField);
        const float left = (float)MessageBoxLayout.CheckLabelX;
        float room = (float)box.Width - left;
        DrawTextWithin(p.Layer, t with { Rect = new Rect2(left, t.Rect.Position.Y, room, t.Rect.Size.Y) }, assets.Str(RevivalState.CouponKey), at, room - 4);
    }

    void DrawButton(Part p)
    {
        var at = At(win.ButtonBox(p.Index + 1));
        var pic = pics.Get(Button, p.Frame);
        DrawPicture(p.Layer, pic, at);
        lights[p.Index].Clear();
        if (pic.HasAdd) DrawPicture(lights[p.Index], pic, at, true);
        // the price's sign makes the line higher than the field: only a line too wide for it gets smaller. The movie's line begins at
        // the field's top; a larger one has its middle where the button has it,
        // and keeps off the button's rim
        var t = Named(pic, TextField);
        var field = LargeText ? t.Rect.GrowIndividual(-6, 4, -6, 4) : t.Rect.GrowIndividual(0, 0, 0, 8);
        DrawRich(p.Layer, t with { Rect = field }, win.LabelOf(p.Index + 1), at, middle: LargeText, shrinks: true);
    }
}
