using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.ServerWindows;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="NativeServerNotice"/>: the ticker's panel, the title of the window a server has to show, and a cross.</summary>
public sealed partial class ServerNoticeCanvas : NativeWindowCanvas
{
    public const string Movie = ServerNoticeController.MovieName;
    const string Popup = "UICommunityPopup/m_popupText", Back = Popup + "/@1,0";
    const int FieldDepth = 4;
    const float CrossHalf = 5, CrossWide = 2;
    static readonly StringName NodeName = "ServerNotice";
    static readonly Transform2D BackPlace = new(6.875f, 0, 0, 1.071f, 0, 0);
    static readonly Color rest = new(0xffd86aff), lit = Colors.White, cross = new(0xffffffb0), under = new(0xffffff20);

    readonly NativeServerNotice part;
    DrawLayer light, words;
    PictureText field;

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
        words = NewLayer();
        field = pics.FieldAt(Popup, FieldDepth, 0) ?? throw new InvalidOperationException($"{Movie} has no field in {Popup}");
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
        words.Clear();
        if (part.Text.Length == 0) return;
        var panel = NativeServerNotice.Panel;
        var leave = part.LeaveBox;
        if (part.Lit == ServerNoticeSpot.Line) RenderingServer.CanvasItemAddRect(light.Id, new Rect2(3, 3, (float)leave.X - 3, (float)panel.H - 6), under, false);

        var style = StyleOf(field);
        // larger letters stand in the middle of the panel too
        float more = (float)(TextMeasure.LineHeight(style.FontClass, style.Size, 0) - TextMeasure.LineHeight(style.FontClass, field.Style.Size, 0));
        var laid = LayOut(field, Cut(part.Text, (float)part.TextRoom));
        RenderingServer.CanvasItemSetTransform(words.Id, new Transform2D(0, new Vector2((float)NativeServerNotice.TextX, NativeServerNotice.FieldY - more / 2)));
        DrawText(words, field, laid, new Rect2(field.Rect.Position, new Vector2(laid.Width + 8, field.Rect.Size.Y + more)));
        RenderingServer.CanvasItemSetModulate(words.Id, part.Lit == ServerNoticeSpot.Line ? lit : rest);

        var at = new Vector2((float)(leave.X + leave.W / 2), (float)(panel.H / 2));
        var color = part.Lit == ServerNoticeSpot.Leave ? lit : cross;
        RenderingServer.CanvasItemAddLine(light.Id, at + new Vector2(-CrossHalf, -CrossHalf), at + new Vector2(CrossHalf, CrossHalf), color, CrossWide, true);
        RenderingServer.CanvasItemAddLine(light.Id, at + new Vector2(-CrossHalf, CrossHalf), at + new Vector2(CrossHalf, -CrossHalf), color, CrossWide, true);
    }

    /// <summary>The title, or as much of its beginning as there is room for, as the field takes it.</summary>
    string Cut(string s, float room)
    {
        if (TextWidth(field, s) <= room) return Plain(s);
        int fits = 0, over = s.Length;
        while (over - fits > 1)
        {
            int n = (fits + over) / 2;
            if (TextWidth(field, Start(n)) <= room) fits = n; else over = n;
        }
        return Plain(Start(fits));

        string Start(int n) => s[..(n > 0 && char.IsHighSurrogate(s[n - 1]) ? n - 1 : n)].TrimEnd() + "\u2026";
    }
}
