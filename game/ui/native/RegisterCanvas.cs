using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Launch;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws the desktop's window that makes an account (<see cref="RegisterWindow"/>) with the login window's glass, letters and
/// the client's shared fields and buttons. It lies in the units of the movies; the page scales it, its texts with it. Nothing runs while
/// nothing changes.</summary>
sealed partial class RegisterCanvas : NativeWindowCanvas
{
    public const string Movie = LoginCanvas.Movie;
    internal const string Dialog = "login_dialog", Label = "login_text_static", Button = "export_btn_type_a", Input = "export_input_text_common", Good = "export_check";
    static readonly StringName NodeName = "RegisterCanvas";
    static readonly Color Dark = PhoneArt.Rgb(0x303030), Soft = PhoneArt.Rgb(0x565c63), Warns = PhoneArt.Rgb(0xb8241a), Ground = PhoneArt.Rgb(0xe3e7ea) with { A = 0.94f }, Ring = PhoneArt.Rgb(0xffd200);

    readonly RegisterWindow win;
    readonly Part[] fields = new Part[3], buttons = new Part[2];
    DrawLayer back, words, ring;

    public RegisterCanvas(RegisterWindow win, UiAssets assets, NativeWindowArt art, Action<string> missing) : base(Movie, null, win, assets, art, null, missing)
    {
        this.win = win;
        Name = NodeName;
    }

    static Vector2 At(double x, double y) => new((float)x, (float)y);

    /// <summary>The login window's own glass, the first of the parts that lie on each other in it, made as large as this window.</summary>
    static NativePicture Glass(NativePictures p) => p.Part(p.ClassOf(Dialog, "m_dialog") ?? "", "register", static (n, _) => n == null, 0,
        new Transform2D(new Vector2((float)(RegisterWindow.Width / LoginWindow.W), 0), new Vector2(0, (float)(RegisterWindow.Height / LoginWindow.H)), Vector2.Zero), from: 1, to: 1);
    static NativePicture InputOf(NativePictures p, int frame) =>
        p.Stretch(Input, (float)RegisterWindow.FieldWidth, (float)RegisterWindow.FieldHeight, "face", static (n, _) => n == null, frame);

    public static void Ask(NativePictures p)
    {
        Glass(p);
        p.Get(Label); p.Get(Good);
        Rests(p, Button);
        Rests(p, Input, f => InputOf(p, f));
    }

    // the window grows as a whole with the size of the texts
    protected override PaintStyle StyleOf(PictureText t) => t.Style;

    static PictureText First(NativePicture p) => p.Texts.Count > 0 ? p.Texts[0] : new PictureText("", new Rect2(0, 0, 1, 1), default, Vector2.One, new PaintStyle(null, null), "");
    static PictureText Over(PictureText t, double x, double y, double w, double h) => t with { Rect = new Rect2((float)x - 2, (float)y, (float)w + 4, (float)h), Start = Vector2.Zero };
    PictureText Named => First(pics.Get(Label));
    PictureText Written => First(pics.Get(Input));
    PictureText small, title, said;
    PictureText Small => small ??= First(pics.Get(Button)) is var t ? t with { Style = t.Style.OfSize(13) } : null;
    PictureText Title => title ??= First(pics.Get(Button)) is var t ? t with { Style = t.Style.OfSize(20) } : null;
    PictureText Said => said ??= First(pics.Get(Button)) is var t ? t with { Style = t.Style.OfSize(15).Wrapped() } : null;

    /// <summary>One line in the middle of its box's height, made smaller when it has no room.</summary>
    void Put(DrawLayer l, PictureText t, string s, double x, double y, double w, double h, Color color, float most = 1) => DrawTextWithin(l, Over(t, x, y, w, h), s, Vector2.Zero, (float)w, color, true, most);

    string NameOf(int field) => win.Form.Text(field == 0 ? RegisterText.Id : field == 1 ? RegisterText.Password : RegisterText.Again);
    /// <summary>The names of the fields have one size, that of the longest.</summary>
    float NamesSize(double room)
    {
        float wide = 1;
        for (int i = 0; i < fields.Length; i++) wide = Math.Max(wide, text.WholeWidth(Named.Style, NameOf(i), 1));
        return Math.Min(1, (float)room / wide);
    }

    protected override void Make()
    {
        back = NewLayer();
        for (int i = 0; i < fields.Length; i++) fields[i] = NewPart(Input, i, DrawField);
        words = NewLayer();
        for (int i = 0; i < buttons.Length; i++) buttons[i] = NewPart(Button, i, DrawButton);
        ring = NewLayer();
    }

    void DrawField(Part p)
    {
        var box = win.BoxOf(AccountSpot.Id + p.Index);
        InputOf(pics, p.Frame).Draw(p.Layer.Id, At(box.X, box.Y), Colors.White);
    }

    void DrawButton(Part p)
    {
        var part = AccountSpot.Send + p.Index;
        var box = win.BoxOf(part);
        DrawPicture(p.Layer, pics.Part(Button, "face", static (n, _) => n == null, p.Frame, Transform2D.Identity), At(box.X, box.Y));
        var t = First(pics.Get(Button, p.Frame));
        string label = win.Form.Text(part == AccountSpot.Send ? RegisterText.Send : win.Form.Done ? LaunchText.Ok : LaunchText.Cancel);
        DrawTextWithin(p.Layer, Over(t, box.X + 8, box.Y + (p.State == "down" ? 1 : 0), box.W - 16, box.H), label, Vector2.Zero, (float)box.W - 16, null, true);
    }

    protected override void Fill()
    {
        win.Drawn();
        var form = win.Form;
        if (!Filled)
        {
            // the glass alone lets too much of the picture behind it through
            using var ground = new StyleBoxFlat { BgColor = Ground };
            ground.SetCornerRadiusAll(12);
            ground.Draw(back.Id, new Rect2(4, 4, (float)RegisterWindow.Width - 8, (float)RegisterWindow.Height - 8));
            DrawPicture(back, Glass(pics), Vector2.Zero);
        }
        words.Clear();
        Put(words, Title, form.Text(RegisterText.Title), RegisterWindow.Side, RegisterWindow.TitleY, RegisterWindow.Width - 2 * RegisterWindow.Side, RegisterWindow.TitleHeight, Dark);
        double names = win.BoxOf(AccountSpot.Id).X - RegisterWindow.Side - 12;
        float size = NamesSize(names);
        for (int i = 0; i < fields.Length; i++)
        {
            var field = RegisterField.Id + i;
            var part = AccountSpot.Id + i;
            var box = win.BoxOf(part);
            Put(words, Named, NameOf(i), RegisterWindow.Side, box.Y, names, box.H, Dark, size);
            if (i < 2)
            {
                // the style is of words in the middle of a button: a box as wide as the line lets it begin where the field does
                string rule = i == 0 ? form.IdRule : form.PasswordRule;
                double most = RegisterWindow.Width - RegisterWindow.Side - box.X - 2;
                Put(words, Small, rule, box.X + 2, box.Bottom + RegisterWindow.RuleGap, Math.Min(most, Math.Ceiling(text.WholeWidth(Small.Style, rule, 1))), RegisterWindow.RuleHeight, form.TooLong(field) ? Warns : Soft);
            }
            if (form.Done || form.Good(field))
            {
                var tick = pics.Get(Good);
                DrawPicture(words, tick, At(box.Right + RegisterWindow.MarkGap + RegisterWindow.MarkSize / 2, box.Y + box.H / 2) - tick.Bounds.GetCenter());
            }
            Show(fields[i], !win.Enabled(part) ? "disabled" : win.Focus == part ? "focused" : win.Hover == part ? "over" : "default");
        }
        if (form.Note.Length > 0) Paragraph(form.Note, form.Busy || form.Done ? Dark : Warns);
        for (int i = 0; i < buttons.Length; i++)
        {
            var part = AccountSpot.Send + i;
            if (win.BoxOf(part).W <= 0) { Hide(buttons[i]); continue; }
            // the one button that is left has another word
            if (part == AccountSpot.Cancel && closes != form.Done) { closes = form.Done; Hide(buttons[i]); }
            Show(buttons[i], !win.Enabled(part) ? "disabled" : win.Hover != part ? "up" : win.Pressed == part ? "down" : "over");
        }
        DrawRing();
    }
    bool closes;

    /// <summary>The note in the lines kept for it, in their middle, made smaller when it needs more.</summary>
    void Paragraph(string s, Color color)
    {
        double w = RegisterWindow.Width - 2 * RegisterWindow.Side;
        var t = Over(Said, RegisterWindow.Side, RegisterWindow.NoteY, w, RegisterWindow.NoteHeight);
        var block = LayOut(t, "<font color='#" + color.ToHtml(false) + "'>" + Plain(s) + "</font>", t.Rect.Size.X);
        if (block.Height + 4 > t.Rect.Size.Y) { DrawLaid(words, t, block, Vector2.Zero, true); return; }
        DrawText(words, t, block, new Rect2(t.Rect.Position + new Vector2(0, (t.Rect.Size.Y - 4 - block.Height) / 2), t.Rect.Size));
    }

    void DrawRing()
    {
        ring.Clear();
        if (!win.KeysUsed || RegisterWindow.IsField(win.Focus) || win.Focus == AccountSpot.None) return;
        var b = win.BoxOf(win.Focus);
        var r = new Rect2((float)b.X, (float)b.Y, (float)b.W, (float)b.H).Grow(3);
        ServerCanvas.Outline(ring, r, 3, new Color(0, 0, 0, 0.55f));
        ServerCanvas.Outline(ring, r.Grow(-0.5f), 2, Ring);
    }

    /// <summary>How the letters in the fields are drawn, for the text fields over them.</summary>
    internal (string Font, float Size) FieldText => (Written.Style.FontClass, Written.Style.Size);
}
