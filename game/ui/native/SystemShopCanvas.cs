using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Shop;

namespace Ms2Godot.Ui.Native;

/// <summary>The small window beside someone who fishes or plays, drawn natively: the picture of <see cref="SystemShopWindow"/>.</summary>
public sealed partial class SystemShopCanvas : PlacedCanvas
{
    public const string Movie = "uisystemshopdialog";
    const string Dialog = "UISystemShopDialog", Lure = "m_lureSlot", BaitName = "m_itemName", First = "export_btn_type_d_a", Second = "export_btn_type_d_b";
    const double ButtonOwn = 70, SignOwnY = 105;
    static readonly StringName NodeName = "SystemShopCanvas";

    readonly SystemShopWindow win;
    readonly SystemShopView view;

    public SystemShopCanvas(SystemShopWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, view) = (host.Window, host.Window.View);
        Name = NodeName;
    }

    protected override bool HasLight => false;

    public static void Ask(NativePictures p)
    {
        Frame(p, Dialog); LowFrame(p); Only(p, Dialog, "m_desc");
        AskStretched(p, First, SystemShopWindow.ButtonWide / ButtonOwn);
        AskStretched(p, Second, SystemShopWindow.ButtonWide / ButtonOwn);
        AskSlots(p);
        BaitGround(p);
        Sign(p);
    }

    /// <summary>The ground of a window without a bait.</summary>
    static NativePicture LowFrame(NativePictures p) => p.Part(Dialog, "low frame", static (n, _) => n is null or "m_bg", 0, Scaled(1, SystemShopWindow.LowHigh / SystemShopWindow.High));
    static NativePicture BaitGround(NativePictures p) => Only(p, Dialog, Lure);
    /// <summary>The clock whose arrows turn; the renderer turns them.</summary>
    static NativePicture Sign(NativePictures p) => p.Part(Dialog, "sign", static (name, _) => name == "m_icon", 0, Transform2D.Identity, nested: NativePictures.Plays);

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, win.View.HasBait ? Frame(pics, Dialog) : LowFrame(pics), Vector2.Zero);
        Lines(back, Named(Only(pics, Dialog, "m_desc"), "m_desc"), view.Text, Vector2.Zero, middle: true);
        if (view.Goes) Sign(pics).Play(back.Id, new Vector2(0, (float)(win.SignY - SignOwnY)), pics.Rate, 0);
        if (!view.HasBait) return;
        var bait = BaitGround(pics);
        DrawPicture(back, bait, Vector2.Zero);
        Lines(back, Named(bait, BaitName), Words(SystemShopView.LureLabel), Vector2.Zero, middle: true);
        GroundSlot(At(SystemShopWindow.SlotX, SystemShopWindow.SlotY), SystemShopWindow.SlotSize, view, view.Bait);
    }

    protected override bool IsDragged(ItemInfoSlot item) => win.Dragged;

    protected override Face? FaceOf(in Place p) => (PlayHelpSpot)p.Part switch
    {
        PlayHelpSpot.Button => new(p.Index == SystemShopView.Shop ? First : Second, view.Label(p.Index)) { Wide = ButtonOwn, Most = LineIn(p) },
        PlayHelpSpot.Bait => SlotFace(p),
        _ => null,
    };
}
