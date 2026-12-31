using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The list of weddings drawn by the engine (<see cref="WeddingHallListWindow"/>) from the pictures of the game's own movie.</summary>
public sealed partial class WeddingHallListCanvas : PlacedCanvas
{
    public const string Movie = "uiweddinghalllistdialog";
    const string Dialog = "UIWeddingHallListDialog", RowSymbol = "UIWeddingHallList_renderer", Yellow = "export_btn_type_d_b", Scroll = "export_scroll", NameField = "m_name", HallField = "m_hall";
    const double PlainButton = 70;
    /// <summary>The fields have no names of their own: they are known by their depth.</summary>
    const int TitleDepth = 63, FootDepth = 6;
    static readonly Vector2 titleAt = new(74, 20), footAt = new(19, 523.9f);
    static readonly (int Depth, Vector2 At)[] heads = [(19, new(48, 62)), (20, new(48, 293))];
    static readonly StringName NodeName = "WeddingHallListCanvas";
    static readonly Func<string, string, bool> unnamed = static (n, _) => n == null;

    readonly WeddingHallListView view;
    PictureText name, hall;

    public WeddingHallListCanvas(WeddingHallListWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        view = host.Window.View;
        Name = NodeName;
    }

    static NativePicture Ground(NativePictures p) => p.Part(RowSymbol, "ground", unnamed, 0, Transform2D.Identity);

    public static void Ask(NativePictures p)
    {
        AskPlain(p, Scroll, WeddingHallListWindow.BarWide, WeddingHallListWindow.BarTrack);
        AskStretched(p, Yellow, WeddingHallListWindow.EnterWide / PlainButton);
        Frame(p, Dialog); Ground(p); Only(p, RowSymbol, NameField); Only(p, RowSymbol, HallField);
        p.FieldAt(Dialog, TitleDepth, 0); p.FieldAt(Dialog, FootDepth, 0);
        foreach (var h in heads) p.FieldAt(Dialog, h.Depth, 0);
    }

    protected override void Make()
    {
        base.Make();
        name = Named(Only(pics, RowSymbol, NameField), NameField);
        hall = Named(Only(pics, RowSymbol, HallField), HallField);
    }

    protected override string BarOf(int list) => Scroll;
    protected override bool HasLight => false;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        DrawText(front, pics.FieldAt(Dialog, TitleDepth, 0), assets.Str(WeddingHallListView.Title), titleAt);
        for (int i = 0; i < heads.Length; i++) DrawText(front, pics.FieldAt(Dialog, heads[i].Depth, 0), assets.Str(WeddingHallListView.Heads[i]), heads[i].At);
        DrawText(front, pics.FieldAt(Dialog, FootDepth, 0), assets.Str(WeddingHallListView.Foot), footAt);
    }

    protected override void DrawRow(int list, int index, RowView v)
    {
        var row = view.Of(list)[index];
        DrawPicture(v.Under, Ground(pics), Vector2.Zero);
        DrawFitted(v.Over, name, row.Name, Vector2.Zero);
        DrawFitted(v.Over, hall, row.Hall, Vector2.Zero);
    }

    protected override Face? FaceOf(in Place p) => (WeddingHallListSpot)p.Part switch
    {
        WeddingHallListSpot.Close => new(Exit),
        WeddingHallListSpot.Enter => new(Yellow, assets.Str(WeddingHallListView.EnterLabel)) { Wide = PlainButton },
        _ => null,
    };
}
