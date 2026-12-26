using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="BossRewardWindow"/> with the pictures of the client's own window.</summary>
public sealed partial class BossRewardCanvas : PlacedCanvas
{
    public const string Movie = "uibossrewardpreviewdialog";
    const string Dialog = "UIBossRewardPreviewDialog", Preview = "UIDungeonRoomRewardPreview", Portrait = "UIBossRewardPreviewIcon", Info = "export_btn_info";
    const int Cells = 18;
    static readonly StringName NodeName = "BossRewardCanvas";
    readonly BossRewardWindow win;
    readonly BossRewardWindowHost host;
    /// <summary>What it draws (for the scripted runs).</summary>
    public BossRewardWindow Window => win;

    public BossRewardCanvas(BossRewardWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (this.host, win) = (host, host.Window);
        Name = NodeName;
        if (pics.PlaceOf(Preview, "m_rewardInfo") is { } at) win.PlaceInfo(PreviewAt.X + at.X, PreviewAt.Y + at.Y);
    }

    /// <summary>Everything the window can show.</summary>
    public static void Ask(NativePictures p)
    {
        Rests(p, Exit);
        Own(p, Dialog); Own(p, Preview); Own(p, Portrait);
        Rests(p, Info);
        AskSlots(p); AskSlotLight(p);
    }

    protected override bool Members(string binding, List<(string Name, object Value)> members) => host.Members(binding, members);
    protected override bool HasLight => false;
    protected override int? LitSlots => OnWindow;
    static Vector2 PreviewAt => At(BossRewardWindow.Preview.X, BossRewardWindow.Preview.Y);

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        Ground(back, Dialog, Vector2.Zero);
        Ground(back, Preview, PreviewAt);
        var at = pics.PlaceOf(Dialog, "m_profile") ?? At(162, 62);
        DrawPicture(back, Own(pics, Portrait), at);
        // The movie leaves two units of the frame free on every side.
        DrawImage(back, win.Model.Portrait, at + new Vector2(2, 2), 94, 95);
        One(back, Dialog, "m_title", win.Model.Title, Vector2.Zero);
        for (int i = 0; i < Cells; i++)
        {
            var box = BossRewardWindow.SlotBox(i);
            NamedSlot(null, At(box.X, box.Y), i < win.SlotCount ? win.Model.Slots[i] : null, new((int)BossRewardPart.Slot, i));
        }
    }

    protected override Face? FaceOf(in Place p) => (BossRewardPart)p.Part switch
    {
        BossRewardPart.Close => new(Exit),
        BossRewardPart.Info => new(Info),
        _ => null,
    };
}
