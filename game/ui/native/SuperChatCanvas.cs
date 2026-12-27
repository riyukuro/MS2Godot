using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The items for the world chat drawn natively: the picture of <see cref="SuperChatWindow"/>.</summary>
public sealed partial class SuperChatCanvas : PlacedCanvas
{
    public const string Movie = "uiselectsuperworldchatdialog";
    /// <summary>The free ground above and below the note.</summary>
    const float NoteMore = 26;
    const string Dialog = "UISelectSuperWorldChatDialog", Tile = "UISelectSuperWorldChatDialog_ItemRenderer", Bar = "export_scroll_dark", Accept = "export_btn_type_b_186", Note = "m_selectNotice";
    static readonly StringName NodeName = "SuperChatCanvas";

    readonly SuperChatWindow win;
    readonly SuperChatView view;

    public SuperChatCanvas(SuperChatWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, view) = (host.Window, host.Window.View);
        Name = NodeName;
    }

    static readonly Func<string, string, bool> marks = static (n, _) => n != "m_icon";

    protected override bool HasLight => false;

    public static void Ask(NativePictures p)
    {
        AskPlain(p, Bar, EmoteWindow.BarWide, SuperChatWindow.ListHigh - 2 * EmoteWindow.Arrow);
        AskSlots(p);
        Frame(p, Dialog);
        foreach (string s in new[] { "up", "over", "down", "selected_up", "selected_over", "selected_down" }) p.Part(Tile, "face", marks, p.State(Tile, s).End, Transform2D.Identity);
        Only(p, Dialog, Note);
        Rests(p, Accept);
    }

    protected override string BarOf(int list) => Bar;
    protected override bool BarStays(int list) => true;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var frame = Frame(pics, Dialog);
        DrawPicture(back, frame, Vector2.Zero);
        foreach (var t in frame.Texts) if (string.IsNullOrEmpty(t.Name)) DrawText(back, t, assets.Str("$s_selectsuperworldchat_title"), Vector2.Zero);
        // the note has one line of room in the movie, on a ground with place for more
        DrawWhole(back, Named(Only(pics, Dialog, Note), Note), assets.Str("$s_selectsuperworldchat_use_coupon"), Vector2.Zero, more: NoteMore);
    }

    protected override void DrawRow(int list, int row, RowView v)
    {
        for (int c = 0, i = row * SuperChatWindow.Columns; c < SuperChatWindow.Columns; c++, i++)
            RowSlot(v, At(c * SuperChatWindow.Step, 0), SuperChatWindow.Tile, view, i < view.Items.Count ? view.Items[i] : null);
    }

    protected override Face? FaceOf(in Place p) => (SuperChatSpot)p.Part switch
    {
        SuperChatSpot.Close => new(Exit),
        SuperChatSpot.Accept => new(Accept, "$s_selectsuperworldchat_select_button"),
        SuperChatSpot.Item => new(Tile) { Part = marks, Selected = p.Index == view.Chosen },
        _ => null,
    };
}
