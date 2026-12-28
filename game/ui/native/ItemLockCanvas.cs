using Godot;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui.Native;

/// <summary>The item lock window drawn by the engine (<see cref="ItemLockWindow"/>) from the pictures of the game's own movie.</summary>
public sealed partial class ItemLockCanvas : PlacedCanvas
{
    public const string Movie = "uiitemlockdialog";
    const string Dialog = "UIItemLockDialog", TabButton = "export_btn_tab", Submit = "export_btn_type_b_186";
    const double TabWide = 72;
    static readonly StringName NodeName = "ItemLockCanvas";
    static readonly Func<string, string, bool> words = static (n, _) => n is null or TextField;

    readonly ItemLockWindow win;
    readonly ItemLockView view;

    public ItemLockCanvas(ItemLockWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    protected override bool HasLight => false;

    public static void Ask(NativePictures p)
    {
        AskPlain(p, null, 0);
        AskStretched(p, TabButton, ItemLockWindow.TabWidth / TabWide, part: words);
        AskSlots(p);
        Frame(p, Dialog);
        Rests(p, Submit);
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        DrawText(back, Named(Frame(pics, Dialog), null), assets.Str("$s_itemlock_title"), Vector2.Zero);
        DrawText(back, Named(pics.Get("UIItemLockDialog_Desc", 0), TextField), assets.Str(view.About), pics.PlaceOf(Dialog, "m_desc") ?? At(13, 95));
        for (int i = 0; i < ItemLockBook.Slots; i++)
        {
            var (x, y) = ItemLockWindow.SlotAt(i);
            GroundSlot(At(x, y), ItemLockWindow.SlotSize, view, view.Slots[i]);
        }
    }

    protected override Face? FaceOf(in Place p) => (LockSpot)p.Part switch
    {
        LockSpot.Close => new(Exit),
        LockSpot.Tab => new(TabButton, ItemLockView.TabLabel(p.Index)) { Wide = TabWide, Part = words, Selected = p.Index == view.Tab },
        LockSpot.Submit => new(Submit, view.Button),
        LockSpot.Slot => SlotFace(p),
        _ => null,
    };

    protected override bool IsDragged(ItemInfoSlot item) => win.DraggedSlot is { } dragged && item.Name == dragged;
    protected override BagSlotLook DraggedLook => win.DraggedSlot is { } dragged ? LookIn(dragged) : null;
}
