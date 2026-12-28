using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui.Native;

/// <summary>The pet window drawn by the engine (<see cref="PetSystemWindow"/>) from the pictures of the game's own movie, which
/// another player's pet uses as well.</summary>
public sealed partial class PetSystemCanvas : PlacedCanvas
{
    public const string Movie = "uipetsystemdialog";
    const string Dialog = "uipetsystemdialog_dialog", Bar = "export_scroll_gold", TabButton = "export_btn_tab";
    const double TabWide = 72;
    static readonly StringName NodeName = "PetSystemCanvas";
    static readonly Func<string, string, bool> bare = static (n, _) => n == null, words = static (n, _) => n is null or TextField;

    readonly PetSystemWindow win;
    readonly PetSystemView view;
    readonly Func<Texture2D> petPicture;

    /// <param name="petPicture">The picture of the pet beside the page, null while there is none.</param>
    public PetSystemCanvas(PetSystemWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Func<Texture2D> petPicture, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        this.petPicture = petPicture;
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        AskCommon(p, Bar, PetSystemWindow.BarWide, PetSystemWindow.ListBarHeight - 2 * PetSystemWindow.Arrow, PetSystemWindow.BagBarHeight - 2 * PetSystemWindow.Arrow);
        AskStretched(p, TabButton, PetSystemWindow.TabWidth / TabWide, part: words);
        AskSlots(p);
        AskInfo(p);
        AskAlbum(p);
        AskCards(p);
        AskRemake(p);
    }

    protected override string BarOf(int list) => list >= PetSystemWindow.CardList ? DarkBar : Bar;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        switch (win.Page)
        {
            case PetCollectPage.Frame: DrawAlbum(back); break;
            case PetComposePage.Frame or PetEvolutionPage.Frame: DrawCards(back); break;
            case PetRemakeOptionPage.Frame: DrawRemake(back); break;
            default: DrawInfo(back, front); break;
        }
        DrawChoices();
        DrawPicture(back, Part(pics, Dialog), Vector2.Zero);
        DrawText(back, Named(pics.Get("export_label_title"), TextField), assets.Str(view.Title), pics.PlaceOf(Dialog, "m_title") ?? At(78, 19));
    }

    protected override Face? FaceOf(in Place p) => (PetSpot)p.Part switch
    {
        PetSpot.Close => new(Exit),
        PetSpot.Tab => new(TabButton, view.Tabs[p.Index].Label) { Wide = TabWide, Part = words, Selected = p.Index == view.Tab },
        PetSpot.Group => AlbumFace(p),
        PetSpot.Slot or PetSpot.Cell or PetSpot.Card or PetSpot.Food or PetSpot.Put or PetSpot.Target or PetSpot.Result or PetSpot.Price => SlotFace(p),
        PetSpot.Submit or PetSpot.Lock or PetSpot.Choice => win.Page == PetRemakeOptionPage.Frame ? RemakeFace(p) : CardFace(p),
        _ => InfoFace(p),
    };

    protected override void DrawRow(int list, int index, RowView v)
    {
        switch (win.Page)
        {
            case PetCollectPage.Frame: AlbumRow(list, index, v); break;
            case PetComposePage.Frame or PetEvolutionPage.Frame: CardRow(list, index, v); break;
            case PetRemakeOptionPage.Frame: RemakeRow(list, index, v); break;
            default: InfoRow(list, index, v); break;
        }
    }

    /// <summary>The bar of the album's groups is not there: they all fit.</summary>
    protected override bool BarStays(int list) => win.Page != PetCollectPage.Frame || list != 0;

    // ---- the item slots

    protected override bool IsDragged(ItemInfoSlot item) => win.DraggedSlot is { } dragged && item.Name == dragged;
    protected override BagSlotLook DraggedLook => win.DraggedSlot is { } dragged ? LookIn(dragged) : null;

    void RowCells(RowView v, IReadOnlyList<PetCell> cells, int row, int inRow, bool bare = false)
    {
        for (int i = 0; i < inRow && row * inRow + i < cells.Count; i++)
        {
            var c = cells[row * inRow + i];
            var at = At(i * PetSystemWindow.CellStep, 0);
            RowSlot(v, at, PetSystemWindow.SlotSize, view, c.Slot, bare);
            if (c.Remain > 0) DrawClock(v.Over, at, clock, c.Remain, c.Total);
        }
    }
    readonly BagSlotLook clock = new();

    // ---- the pet

    /// <summary>The place of the pet with its grade, the pet and the hints of the mouse over it.</summary>
    void DrawPetGround(DrawLayer l)
    {
        var at = At(PetSystemWindow.PetX, PetSystemWindow.PetY);
        Whole(l, Back(pics, view.AvatarGrade), at);
        DrawPet(l);
        DrawPicture(l, pics.Part(Preview, "hints", petHints, 0, Transform2D.Identity), at);
    }

    void DrawPet(DrawLayer l)
    {
        if (view.Avatar == null || petPicture() is not { } tex) return;
        l.Pages.Add(tex);
        RenderingServer.CanvasItemAddTextureRect(l.Id, new Rect2(At(PetSystemWindow.PetX, PetSystemWindow.PetY), At(PetSystemWindow.PetWidth, PetSystemWindow.PetHeight)), tex.GetRid(), false, Colors.White);
    }
}
