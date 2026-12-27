using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The chat's emoticons drawn natively: the picture of <see cref="EmoticonWindow"/>.</summary>
public sealed partial class EmoticonCanvas : PlacedCanvas
{
    public const string Movie = "uichatemoticondialog";
    const string Dialog = "chat_emoticon_dialog_body", Bar = "export_scroll", TabBar = "chat_emoticon_scroll_tab", TabTile = "chat_emoticon_tab_renderer", Tile = "chat_emoticon_renderer",
        EmptyPage = Dialog + "/m_shopLinkPage", New = "export_icon_new";
    static readonly StringName NodeName = "EmoticonCanvas";

    readonly EmoticonWindow win;
    readonly EmoticonView view;

    public EmoticonCanvas(EmoticonWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, view) = (host.Window, host.Window.View);
        Name = NodeName;
    }

    static readonly Func<string, string, bool> bare = static (n, _) => n == null;
    static NativePicture EmptyOf(NativePictures p) => p.Part(EmptyPage, "picture", bare, 0, Transform2D.Identity);
    static NativePicture OutOf(NativePictures p) => p.Part(Tile, "out", static (n, _) => n == "m_disable", p.State(Tile, "disabled").End, Transform2D.Identity);

    protected override bool HasLight => false;

    public static void Ask(NativePictures p)
    {
        AskPlain(p, Bar, EmoteWindow.BarWide, EmoticonWindow.BarHigh - 2 * EmoteWindow.Arrow);
        Frame(p, Dialog);
        p.Fitted(TabBar, "track", 0, At(EmoticonWindow.TabBarWide, EmoticonWindow.TabsHigh));
        Rests(p, TabBar + "/thumb");
        foreach (string s in new[] { "up", "over", "down", "selected_up", "selected_over", "selected_down" }) p.Part(TabTile, "face", bare, p.State(TabTile, s).End, Transform2D.Identity);
        foreach (string s in new[] { "over", "down" }) p.Part(Tile, "face", bare, p.State(Tile, s).End, Transform2D.Identity);
        OutOf(p);
        EmptyOf(p);
        p.Get(EmptyPage);
        p.Get(New);
        for (int i = 0; i < 5; i++) Only(p, Dialog, "m_tabLine" + i);
    }

    protected override string BarOf(int list) => list == 0 ? Bar : TabBar;
    protected override bool BarStays(int list) => list == 0;
    protected override bool IconsOnButtons(int list) => list == 1;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        DrawText(back, Named(pics.Get("export_label_title"), TextField), assets.Str("$s_chat_emoticon_title"), At(78, 19));
        for (int i = 0; i < 5; i++) DrawPicture(front, Only(pics, Dialog, "m_tabLine" + i), Vector2.Zero);
        if (!win.Empty) return;
        DrawPicture(back, EmptyOf(pics), At(EmoticonWindow.EmptyX, EmoticonWindow.EmptyY));
        DrawText(back, Named(pics.Get(EmptyPage), "m_text"), assets.Str("$s_chat_emoticon_empty_message"), At(EmoticonWindow.EmptyX, EmoticonWindow.EmptyY));
    }

    protected override void DrawRow(int list, int row, RowView v)
    {
        if (list == 1)
        {
            var t = view.Tabs[row];
            RowIcon(v, Box(14.35, 5.3, 40, 40), t.Icon);
            if (t.IsNew) DrawPicture(v.Over, pics.Get(New), At(31.85, 1.35));
            return;
        }
        for (int c = 0, i = row * EmoticonWindow.Columns; c < EmoticonWindow.Columns && i < view.Emoticons.Count; c++, i++)
        {
            var e = view.Emoticons[i];
            var at = At(c * EmoticonWindow.Step, 0);
            RowIcon(v, new Rect2(at + At(6, 6), new Vector2(56, 56)), e.Icon);
            if (!e.Enabled) DrawPicture(v.Over, OutOf(pics), at);
            if (e.IsNew) DrawPicture(v.Over, pics.Get(New), at + At(30.85, 0.35));
        }
    }

    protected override Face? FaceOf(in Place p) => (EmoticonSpot)p.Part switch
    {
        EmoticonSpot.Close => new(Exit),
        EmoticonSpot.Tab => new(TabTile) { Part = bare, Selected = p.Index == view.TabIndex },
        EmoticonSpot.Emoticon when view.Emoticons[p.Index].Enabled => new(Tile) { Part = bare },
        _ => null,
    };
}
