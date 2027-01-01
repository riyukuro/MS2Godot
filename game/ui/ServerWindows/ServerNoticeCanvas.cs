using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.ServerWindows;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="NativeServerNotice"/>: the ticker's panel, the client's own words, the server's text under them, and a cross.</summary>
public sealed partial class ServerNoticeCanvas : NativeWindowCanvas
{
    public const string Movie = ServerNoticeController.MovieName;
    const string Popup = "UICommunityPopup/m_popupText", Back = Popup + "/@1,0";
    const int FieldDepth = 4;
    const float CrossHalf = 5, CrossWide = 2;
    static readonly StringName NodeName = "ServerNotice";
    static readonly Transform2D BackPlace = new(6.875f, 0, 0, 1.071f, 0, 0);
    static readonly Color rest = new(0xffd86aff), own = new(ServerWindowDialogController.FromColor), lit = Colors.White, cross = new(0xffffffb0), under = new(0xffffff20);

    readonly NativeServerNotice part;
    DrawLayer light, from, words;
    PictureText field, small;

    public ServerNoticeCanvas(NativeServerNotice part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    public static void Ask(NativePictures pics)
    {
        pics.Get(Back, 0, BackPlace);
        pics.FieldAt(Popup, FieldDepth, 0);
    }

    protected override void Make()
    {
        DrawPicture(NewLayer(), pics.Get(Back, 0, BackPlace), Vector2.Zero);
        light = NewLayer();
        from = NewLayer();
        words = NewLayer();
        field = pics.FieldAt(Popup, FieldDepth, 0) ?? throw new InvalidOperationException($"{Movie} has no field in {Popup}");
        small = field with { Style = field.Style.OfSize(field.Style.Size - 2) };
    }

    public override void TextChanged()
    {
        base.TextChanged();
        part.MarkAll();
    }

    protected override void Fill()
    {
        if (part.TakeAnew()) Write();
        part.Drawn();
    }

    void Write()
    {
        light.Clear();
        from.Clear();
        words.Clear();
        if (part.Text.Length == 0) return;
        var panel = NativeServerNotice.Panel;
        var leave = part.LeaveBox;
        if (part.Lit == ServerNoticeSpot.Line) RenderingServer.CanvasItemAddRect(light.Id, new Rect2(3, 3, (float)leave.X - 3, (float)panel.H - 6), under, false);

        // the two lines stand in the middle of the panel together, whatever the size of the letters
        float above = part.From.Length > 0 ? High(small) : 0, below = High(field), top = ((float)panel.H - above - below) / 2;
        if (above > 0) Row(from, small, part.From, top + above / 2);
        Row(words, field, part.Text, top + above + below / 2);
        RenderingServer.CanvasItemSetModulate(from.Id, own);
        RenderingServer.CanvasItemSetModulate(words.Id, part.Lit == ServerNoticeSpot.Line ? lit : above > 0 ? rest : own);

        var at = new Vector2((float)(leave.X + leave.W / 2), (float)(panel.H / 2));
        var color = part.Lit == ServerNoticeSpot.Leave ? lit : cross;
        RenderingServer.CanvasItemAddLine(light.Id, at + new Vector2(-CrossHalf, -CrossHalf), at + new Vector2(CrossHalf, CrossHalf), color, CrossWide, true);
        RenderingServer.CanvasItemAddLine(light.Id, at + new Vector2(-CrossHalf, CrossHalf), at + new Vector2(CrossHalf, -CrossHalf), color, CrossWide, true);
    }

    float High(PictureText t) => High(StyleOf(t));
    static float High(PaintStyle s) => (float)TextMeasure.LineHeight(s.FontClass, s.Size, 0);

    /// <summary>One line whose middle stands at a height of the panel.</summary>
    void Row(DrawLayer l, PictureText t, string s, float middle)
    {
        // the movie's field stands for one line of its own size in the middle of the panel
        float more = High(t) - High(field.Style);
        var laid = LayOut(t, Cut(t, s, (float)part.TextRoom));
        RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, new Vector2((float)NativeServerNotice.TextX, NativeServerNotice.FieldY - more / 2 + middle - (float)NativeServerNotice.Panel.H / 2)));
        DrawText(l, t, laid, new Rect2(t.Rect.Position, new Vector2(laid.Width + 8, t.Rect.Size.Y + Math.Max(0, more))));
    }

    /// <summary>A text, or as much of its beginning as there is room for, as the field takes it.</summary>
    string Cut(PictureText t, string s, float room)
    {
        if (TextWidth(t, s) <= room) return Plain(s);
        int fits = 0, over = s.Length;
        while (over - fits > 1)
        {
            int n = (fits + over) / 2;
            if (TextWidth(t, Start(n)) <= room) fits = n; else over = n;
        }
        return Plain(Start(fits));

        string Start(int n) => s[..(n > 0 && char.IsHighSurrogate(s[n - 1]) ? n - 1 : n)].TrimEnd() + "\u2026";
    }
}
