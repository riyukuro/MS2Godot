using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The appraise of a treasure map drawn natively: the picture of <see cref="ItemTreasureMapWindow"/>.</summary>
public sealed partial class ItemTreasureMapCanvas : PlacedCanvas
{
    public const string Movie = "uiitemtreasuremapdialog";
    const string Dialog = "UIItemTreasureMapDialog", Bag = "UIItemTreasureMap_Right", Board = "UIItemTreasureMap_left", Light = "UIItemTreasureMap_SelectSlot", Stamp = "UIItemTreasureMapDialog_fla.socket_success_eff_8",
        Bar = "export_scroll_dark", Button = "export_btn_type_b_168_54", Title = "m_desc1", Price = "m_desc2", Note = "m_desc";
    /// <summary>The board's frame that brings the stamp's light in.</summary>
    const int StampFrom = 13;
    static readonly StringName NodeName = "ItemTreasureMapCanvas";
    static readonly Vector2 origin = At(ItemTreasureMapWindow.OriginX, ItemTreasureMapWindow.OriginY), bagAt = At(ItemTreasureMapWindow.ListX, ItemTreasureMapWindow.ListY - 34),
        boardAt = At(ItemTreasureMapWindow.BoardX, ItemTreasureMapWindow.BoardY), slotAt = At(ItemTreasureMapWindow.SlotX, ItemTreasureMapWindow.SlotY);

    readonly ItemTreasureMapWindow win;
    readonly ItemTreasureMapView view;
    NoticeFilm stamp;
    DrawLayer slotsIn, light, stampLayer;
    int shownStamp = -2;

    public ItemTreasureMapCanvas(ItemTreasureMapWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, view) = (host.Window, host.Window.View);
        Name = NodeName;
    }

    protected override bool HasLight => false;

    public static void Ask(NativePictures p)
    {
        AskPlain(p, Bar, EmoteWindow.BarWide, ItemTreasureMapWindow.ListHigh - 2 * EmoteWindow.Arrow);
        AskSlots(p);
        Frame(p, Dialog); Frame(p, Bag);
        Only(p, Board, Title); Only(p, Board, Price); Only(p, Board, Note);
        Rests(p, Button);
        p.Sweep(Light, stencils: true);
        NoticeFilm.Ask(p, Stamp);
        p.TransformAt(Board, "m_eff1", StampFrom);
    }

    protected override string BarOf(int list) => Bar;
    protected override bool BarStays(int list) => true;

    /// <summary>The map on the board stands on its slot's ground, below the light that goes round it. The light runs on the renderer's own
    /// clock: it costs nothing from frame to frame.</summary>
    protected override DrawLayer SlotsIn => slotsIn ?? MakeLight();

    DrawLayer MakeLight()
    {
        var sweep = pics.Sweep(Light, stencils: true);
        DrawLayer ground = At(NewLayer());
        slotsIn = NewLayer();
        light = At(NewLayer());
        foreach (var part in sweep.Parts)
        {
            if (part.Name is null or "m_slot") { NativeSweep.DrawPart(ground, part, 0, part.At(0)); continue; }
            var to = light;
            if (part.Stencil != null) Cut(to = NewLayer(light), part.Stencil);
            sweep.Draw(NewLayer(to, part.Add), only: part);
        }
        return slotsIn;

        // the mask is a rectangle. A group cut by its shape would lay its own black over the map, a plain rectangle lets the light add to it
        static void Cut(DrawLayer l, Vector2[] shape)
        {
            var box = new Rect2(shape[0], Vector2.Zero);
            foreach (var corner in shape) box = box.Expand(corner);
            RenderingServer.CanvasItemSetCustomRect(l.Id, true, box);
            RenderingServer.CanvasItemSetClip(l.Id, true);
        }
        static DrawLayer At(DrawLayer l) { RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, slotAt)); return l; }
    }

    protected override void Make()
    {
        base.Make();
        stampLayer = NewLayer();
        RenderingServer.CanvasItemSetTransform(stampLayer.Id, new Transform2D(0, boardAt) * (pics.TransformAt(Board, "m_eff1", StampFrom) ?? Transform2D.Identity));
        stamp = new NoticeFilm(this, pics, stampLayer, Stamp);
        ShowFrame();
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), origin);
        var bag = Frame(pics, Bag);
        DrawPicture(back, bag, bagAt);
        foreach (var t in bag.Texts) DrawText(back, t, Words(t.Initial), bagAt);
        Say(Title, view.Title); Say(Price, view.Price); Say(Note, view.Note);
        GroundSlot(slotAt + At(ItemTreasureMapWindow.SlotIn, ItemTreasureMapWindow.SlotIn), ItemTreasureMapWindow.Tile, view, view.Shown, bare: true, hit: new((int)TreasureMapSpot.Shown, 0));
        RenderingServer.CanvasItemSetVisible(light.Id, view.Lit);

        void Say(string field, string html) { if (html.Length > 0) Lines(back, Named(Only(pics, Board, field), field), html, boardAt); }
    }

    protected override void DrawRow(int list, int row, RowView v)
    {
        for (int c = 0, i = row * ItemTreasureMapWindow.Columns; c < ItemTreasureMapWindow.Columns && i < view.Items.Count; c++, i++)
            RowSlot(v, At(c * ItemTreasureMapWindow.Step, 0), ItemTreasureMapWindow.Tile, view, view.Items[i], bare: true);
    }

    protected override Face? FaceOf(in Place p) => (TreasureMapSpot)p.Part switch
    {
        TreasureMapSpot.Submit => new(Button, view.Label),
        TreasureMapSpot.Item or TreasureMapSpot.Shown => SlotFace(p),
        _ => null,
    };

    protected override bool Moves => base.Moves || shownStamp != win.StampFrame;
    protected override void Move(double delta)
    {
        base.Move(delta);
        ShowFrame();
    }

    void ShowFrame()
    {
        if (shownStamp == win.StampFrame) return;
        shownStamp = win.StampFrame;
        RenderingServer.CanvasItemSetVisible(stampLayer.Id, shownStamp >= 0);
        if (shownStamp >= 0) stamp.Show(shownStamp);
    }
}
