using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Launch;

namespace Ms2Godot.Ui.Native;

/// <summary>The window that asks about a server's own data, drawn with the login window's glass and button as the one that makes an account
/// (<see cref="RegisterCanvas"/>).</summary>
sealed partial class ServerDataCanvas : PlacedCanvas
{
    public const string Movie = LoginCanvas.Movie;
    const string Dialog = "login_dialog", Button = "export_btn_type_a";
    const double ButtonOwn = 106;
    static readonly StringName NodeName = "ServerDataCanvas";
    static readonly Color Ground = PhoneArt.Rgb(0xe3e7ea), Dark = PhoneArt.Rgb(0x303030), Soft = PhoneArt.Rgb(0x565c63), Warns = PhoneArt.Rgb(0xb8241a), Ring = PhoneArt.Rgb(0xffd200),
        BarGround = PhoneArt.Rgb(0x8f979e), BarFull = PhoneArt.Rgb(0xf5a800);
    static readonly Func<string, string, bool> face = static (n, _) => n is null or "textField";

    readonly ServerDataWindow win;
    DrawLayer words, ring;

    public ServerDataCanvas(ServerDataWindow win, UiAssets assets, NativeWindowArt art, Action<string> missing) : base(Movie, null, win, assets, art, null, missing)
    {
        this.win = win;
        Name = NodeName;
    }

    static NativePicture Glass(NativePictures p) => p.Part(p.ClassOf(Dialog, "m_dialog") ?? "", "server data", static (n, _) => n == null, 0,
        new Transform2D(new Vector2((float)(ServerDataWindow.Wide / LoginWindow.W), 0), new Vector2(0, (float)(ServerDataWindow.High / LoginWindow.H)), Vector2.Zero), from: 1, to: 1);

    public static void Ask(NativePictures p)
    {
        Glass(p);
        AskStretched(p, Button, ServerDataWindow.ButtonWidth / ButtonOwn, part: face);
        Rests(p, Button);
    }

    // the window grows as a whole with the size of the texts
    protected override PaintStyle StyleOf(PictureText t) => t.Style;
    protected override bool HasLight => false;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        // the glass alone lets the picture behind it through; under the texts nothing of it may show, the logo of the login screen stands there
        using var ground = new StyleBoxFlat { BgColor = Ground };
        ground.SetCornerRadiusAll(12);
        ground.Draw(back.Id, new Rect2(4, 4, (float)ServerDataWindow.Wide - 8, (float)ServerDataWindow.High - 8));
        DrawPicture(back, Glass(pics), Vector2.Zero);
    }

    protected override Face? FaceOf(in Place p) => new Face(Button, (ServerDataSpot)p.Hit.Part == ServerDataSpot.Yes ? win.Form.YesText : win.Form.NoText)
    {
        Wide = ButtonOwn, Middle = true, Part = face, Room = new Rect2(8, 0, (float)ServerDataWindow.ButtonWidth - 16, (float)ServerDataWindow.ButtonHeight),
    };

    protected override void FillMore(PlacedMarks m)
    {
        if ((m & PlacedMarks.Content) == 0) return;
        words ??= NewLayer();
        ring ??= NewLayer();
        words.Clear();
        ring.Clear();
        var form = win.Form;
        const double x = ServerDataWindow.Side, w = ServerDataWindow.Wide - 2 * ServerDataWindow.Side;
        One(form.Title, 20, ServerDataWindow.TitleY, ServerDataWindow.TitleHeight, Dark);
        One(form.Subject, 17, ServerDataWindow.NameY, ServerDataWindow.NameHeight, Dark);
        var (lineY, lineHigh) = win.LineRoom;
        Lines(form.Line, 15, lineY, lineHigh, form.Warns ? Warns : Dark);
        One(form.SizeText, 15, ServerDataWindow.SizeY, ServerDataWindow.SizeHeight, Dark);
        Lines(form.What, 13, ServerDataWindow.WhatY, ServerDataWindow.WhatHeight, Soft);
        Lines(form.Note, 13, ServerDataWindow.NoteY, ServerDataWindow.NoteHeight, Soft);
        if (form.HasBar)
        {
            var bar = new Rect2((float)x, (float)ServerDataWindow.BarY, (float)w, (float)ServerDataWindow.BarThick);
            RenderingServer.CanvasItemAddRect(words.Id, bar, BarGround, false);
            if (form.Part > 0) RenderingServer.CanvasItemAddRect(words.Id, new Rect2(bar.Position, bar.Size with { X = MathF.Round(bar.Size.X * (float)form.Part) }), BarFull, false);
            One(form.Progress, 15, ServerDataWindow.CountY, ServerDataWindow.CountHeight, Dark);
        }
        if (win.Keys.Used && win.PlaceOf(new PlaceHit((int)win.Keys.At, 0)) is { } b)
        {
            var r = new Rect2((float)b.X, (float)b.Y, (float)b.Width, (float)b.Height).Grow(3);
            ServerCanvas.Outline(ring, r, 3, new Color(0, 0, 0, 0.55f));
            ServerCanvas.Outline(ring, r.Grow(-0.5f), 2, Ring);
        }

        PictureText In(float size, double y, double h)
        {
            var t = pics.Get(Button).Texts is { Count: > 0 } texts ? texts[0] : new PictureText("", new Rect2(0, 0, 1, 1), default, Vector2.One, new PaintStyle(null, null), "");
            return t with { Style = t.Style.OfSize(size), Rect = new Rect2((float)x - 2, (float)y, (float)w + 4, (float)h), Start = Vector2.Zero };
        }

        void One(string s, float size, double y, double h, Color color)
        {
            if (s.Length == 0) return;
            var t = In(size, y, h);
            DrawTextWithin(words, t, Shortened(t, s, (float)w, ServerCanvas.LeastName), Vector2.Zero, (float)w, color, true);
        }

        // in the middle of their room, made smaller when they need more
        void Lines(string s, float size, double y, double h, Color color)
        {
            if (s.Length == 0) return;
            var t = In(size, y, h);
            t = t with { Style = t.Style.Wrapped() };
            var block = LayOut(t, "<font color='#" + color.ToHtml(false) + "'>" + Plain(s) + "</font>", t.Rect.Size.X);
            if (block.Height + 4 > h) { DrawLaid(words, t, block, Vector2.Zero, true); return; }
            DrawText(words, t, block, new Rect2(t.Rect.Position + new Vector2(0, ((float)h - 4 - block.Height) / 2), t.Rect.Size));
        }
    }
}
