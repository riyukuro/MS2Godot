using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The guest list of the wedding invitation drawn by the engine (<see cref="WeddingGuestWindow"/>) from the pictures of the game's
/// own movie.</summary>
public sealed partial class WeddingGuestCanvas : PlacedCanvas
{
    public const string Movie = "uiweddingguestdialog";
    const string Dialog = "UIWeddingGuestDialog", PeoplePage = Dialog + "_PageFriend", StrangersPage = Dialog + "_PageStranger", PersonRow = Dialog + "_renderer", StrangerRow = Dialog + "_stranger_renderer",
        Tab = "export_btn_tab", GuestBox = "export_checkbox", NameEntry = "export_input_text_common", Gray = "export_btn_type_d_a", Yellow = "export_btn_type_b_156", Scroll = "export_scroll",
        NameField = "m_name", LineField = "m_extra";
    const double TabWide = 72, GrayWide = 70, YellowWide = 156;
    /// <summary>The fields have no names of their own: they are known by their depth.</summary>
    const int TitleDepth = 8, CountDepth = 6, PeopleDepth = 5, StrangersDepth = 4;
    static readonly Vector2 titleAt = new(48, 15), countAt = new(25, 519), page = new((float)WeddingGuestWindow.PageX, (float)WeddingGuestWindow.PageY), allAt = page + new Vector2(35.25f, 12), headAt = page + new Vector2(11.25f, 12);
    static readonly Rect2 face = new(60, 6, 40, 40);
    static readonly StringName NodeName = "WeddingGuestCanvas";
    static readonly Func<string, string, bool> unnamed = static (n, _) => n == null, tabParts = static (n, _) => n is null or TextField;

    readonly WeddingGuestView view;
    PictureText name, line, stranger;

    public WeddingGuestCanvas(WeddingGuestWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        view = host.Window.View;
        Name = NodeName;
    }

    static NativePicture Bare(NativePictures p, string symbol) => p.Part(symbol, "ground", unnamed, 0, Transform2D.Identity);

    public static void Ask(NativePictures p)
    {
        AskPlain(p, Scroll, WeddingGuestWindow.BarWide, WeddingGuestWindow.PeopleTrack, WeddingGuestWindow.StrangersTrack);
        AskStretched(p, Tab, WeddingGuestWindow.TabWidth / TabWide, part: tabParts);
        AskStretched(p, Gray, WeddingGuestWindow.FindWide / GrayWide);
        AskStretched(p, NameEntry, WeddingGuestWindow.NameWide / EntryWide);
        Rests(p, GuestBox); Rests(p, Yellow);
        Frame(p, Dialog);
        foreach (string s in new[] { PeoplePage, StrangersPage, PersonRow, StrangerRow }) Bare(p, s);
        Only(p, PersonRow, NameField); Only(p, PersonRow, LineField); Only(p, StrangerRow, NameField);
        p.FieldAt(Dialog, TitleDepth, 0); p.FieldAt(Dialog, CountDepth, 0); p.FieldAt(PeoplePage, PeopleDepth, 0); p.FieldAt(StrangersPage, StrangersDepth, 0);
    }

    protected override void Make()
    {
        base.Make();
        name = Named(Only(pics, PersonRow, NameField), NameField);
        line = Named(Only(pics, PersonRow, LineField), LineField);
        stranger = Named(Only(pics, StrangerRow, NameField), NameField);
    }

    protected override string BarOf(int list) => Scroll;
    protected override bool HasLight => false;
    protected override string EntrySymbol => NameEntry;
    protected override bool EntryLights => false;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        bool strangers = view.Tab == WeddingGuestView.Stranger;
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        DrawPicture(back, Bare(pics, strangers ? StrangersPage : PeoplePage), page);
        DrawText(front, pics.FieldAt(Dialog, TitleDepth, 0), assets.Str(WeddingGuestView.Title), titleAt);
        DrawText(front, pics.FieldAt(Dialog, CountDepth, 0), view.Counter, countAt);
        if (strangers) DrawText(front, pics.FieldAt(StrangersPage, StrangersDepth, 0), assets.Str(WeddingGuestView.StrangerHead), headAt);
        else DrawText(front, pics.FieldAt(PeoplePage, PeopleDepth, 0), assets.Str(WeddingGuestView.SelectAll), allAt);
    }

    protected override void DrawRow(int list, int index, RowView v)
    {
        var row = view.Rows[index];
        if (list == 1)
        {
            DrawPicture(v.Under, Bare(pics, StrangerRow), Vector2.Zero);
            DrawFitted(v.Over, stranger, row.Shown, Vector2.Zero);
            return;
        }
        DrawPicture(v.Under, Bare(pics, PersonRow), Vector2.Zero);
        RowIcon(v, face, row.Picture);
        DrawFitted(v.Over, name, row.Shown, Vector2.Zero);
        DrawFitted(v.Over, line, row.Extra, Vector2.Zero);
    }

    protected override Face? FaceOf(in Place p) => (WeddingGuestSpot)p.Part switch
    {
        WeddingGuestSpot.Close => new(Exit),
        WeddingGuestSpot.Tab => new(Tab, view.Labels[p.Index]) { Wide = TabWide, Selected = p.Index == view.Tab, Part = tabParts },
        WeddingGuestSpot.All => new(GuestBox) { Selected = view.AllOn() },
        WeddingGuestSpot.Pick => new(GuestBox) { Selected = view.IsPicked(view.Rows[p.Index].Guest.Name) },
        WeddingGuestSpot.Find => new(Gray, assets.Str(WeddingGuestView.FindLabel)) { Wide = GrayWide },
        WeddingGuestSpot.Add => new(Yellow, assets.Str(WeddingGuestView.AddLabel)) { Wide = YellowWide },
        _ => null,
    };
}
