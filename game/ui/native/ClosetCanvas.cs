using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The wardrobe of saved looks drawn natively: the picture of <see cref="ClosetWindow"/>.</summary>
public sealed partial class ClosetCanvas : PlacedCanvas
{
    public const string Movie = "uiclosetdialog";
    const string Dialog = "UIClosetDialog", Tab = Dialog + "_tab", Plus = Dialog + "_tab_add", Key = Dialog + "_btn_key", Title = "m_title", Kind = Dialog + "/m_symbol", Wide = "export_btn_type_a_156",
        Help = "export_btn_info", SlotGround = "uimyinfodialog:UIMyInfoDialog_slotbg_", NoKind = "empty";
    static readonly string[] kinds = ["_game", "_skin", "_codi"];
    const string AnyKind = "_empty";
    const double TabWide = 72, KeyWide = 90, ItemIn = 3, ItemSize = ClosetWindow.SlotSize - 2 * ItemIn;
    static readonly StringName NodeName = "ClosetCanvas";
    static readonly Vector2 kindAt = At(42, 172), slotIn = At(ItemIn, ItemIn);

    readonly ClosetWindow win;
    readonly ClosetView view;

    public ClosetCanvas(ClosetWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, view) = (host.Window, host.Window.View);
        Name = NodeName;
    }

    static NativePicture KindSign(NativePictures p, int layer) => p.Get(Kind, p.State(Kind, (uint)layer < (uint)kinds.Length ? kinds[layer] : AnyKind).End);
    static NativePicture GroundOf(NativePictures p, string kind) => p.Get(SlotGround + kind);

    protected override bool HasLight => false;

    public static void Ask(NativePictures p)
    {
        AskPlain(p, null, 0);
        Frame(p, Dialog);
        Only(p, Dialog, Title);
        for (int layer = 0; layer <= kinds.Length; layer++) KindSign(p, layer);
        Rests(p, Plus); Rests(p, Help); Rests(p, Wide); Rests(p, ButtonA);
        AskStretched(p, Tab, ClosetWindow.TabWide / TabWide);
        AskStretched(p, Key, ClosetWindow.KeyWide / KeyWide);
        AskStretched(p, DropDown, ClosetWindow.LayerWide / DropDownWide);
        AskStretched(p, ListRow, ClosetWindow.LayerWide / ListRowWide);
        AskStretched(p, ListRow, ClosetWindow.MenuWide / ListRowWide);
        GroundOf(p, NoKind);
        for (int g = 0; g < ClosetView.Count; g++) GroundOf(p, ClosetView.KindOf(g));
        p.Get(ListGround, 0, ListScale(ClosetWindow.MenuWide, 1));
        for (int rows = ClosetView.NoLayer - 1; rows <= ClosetView.NoLayer; rows++) p.Get(ListGround, 0, ListScale(ClosetWindow.LayerWide, rows));
    }
    static Transform2D ListScale(double wide, int rows) => Scaled(wide / ListGroundSize, ClosetWindow.RowsHigh(rows) / ListGroundSize);

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var frame = Frame(pics, Dialog);
        DrawPicture(back, frame, Vector2.Zero);
        if (frame.Texts.Count > 0) DrawTextWithin(back, frame.Texts[0], assets.Str(ClosetView.KeyLabel), Vector2.Zero, frame.Texts[0].Rect.Size.X - 4);
        DrawText(back, Named(Only(pics, Dialog, Title), Title), assets.Str(ClosetView.TitleLabel), Vector2.Zero);
        DrawPicture(back, KindSign(pics, view.Layer), kindAt);
        for (int g = 0; g < ClosetView.Count; g++)
        {
            var (x, y) = ClosetWindow.SlotAt(g);
            var at = At(x, y);
            DrawPicture(back, GroundOf(pics, view[g] == null ? ClosetView.KindOf(g) : NoKind), at);
            GroundSlot(at + slotIn, ItemSize, view, view[g], bare: true, hit: new((int)ClosetSpot.Item, g));
        }
    }

    protected override void DrawBox(DrawLayer back, DrawLayer front)
    {
        if (win.LayersOpen) DrawChoices(back, ClosetWindow.LayerX, ClosetWindow.LayersY, ClosetWindow.LayerWide, ClosetWindow.RowsHigh(view.Layers));
        else if (win.Menu >= 0) DrawChoices(back, ClosetWindow.XOfTab(win.Menu), ClosetWindow.MenuY, ClosetWindow.MenuWide, ClosetWindow.RowsHigh(1));
    }

    protected override Face? FaceOf(in Place p) => (ClosetSpot)p.Part switch
    {
        ClosetSpot.Close => new(Exit),
        ClosetSpot.Tab => new(Tab, view.Tabs[p.Index]) { Wide = TabWide, Selected = p.Index == view.Current },
        ClosetSpot.Add => new(Plus),
        ClosetSpot.Help => new(Help),
        ClosetSpot.Layer => new(DropDown, ClosetView.LayerLabel(view.Layer)) { Wide = DropDownWide, Selected = win.LayersOpen },
        ClosetSpot.Key => new(Key, view.KeyName) { Wide = KeyWide, Selected = view.Asking, Pulses = view.Asking },
        ClosetSpot.Item => SlotFace(p) is { } light ? light with { Wide = 0, High = 0, Off = slotIn } : null,
        ClosetSpot.Clear => new(ButtonA, ClosetView.ClearLabel),
        ClosetSpot.PutOn => new(Wide, ClosetView.PutOnLabel),
        ClosetSpot.Save => new(Wide, ClosetView.SaveLabel),
        ClosetSpot.LayerRow => Choice(p, ClosetView.LayerLabel(p.Index), p.Index == view.Layer),
        ClosetSpot.Rename => Choice(p, ClosetView.RenameLabel),
        _ => null,
    };
}
