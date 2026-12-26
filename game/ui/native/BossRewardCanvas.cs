using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="BossRewardWindow"/> with the pictures of the client's own window.</summary>
public sealed partial class BossRewardCanvas : PlainCanvas
{
    public const string Movie = "uibossrewardpreviewdialog";
    const string Dialog = "UIBossRewardPreviewDialog", Preview = "UIDungeonRoomRewardPreview", Portrait = "UIBossRewardPreviewIcon", Info = "export_btn_info";
    static readonly StringName NodeName = "BossRewardCanvas";
    readonly BossRewardWindow win;
    readonly BossRewardWindowHost host;
    /// <summary>What it draws (for the scripted runs).</summary>
    public BossRewardWindow Window => win;
    DrawLayer back, page, grounds;
    Part info;

    public BossRewardCanvas(BossRewardWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (this.host, win) = (host, host.Window);
        Name = NodeName;
    }

    /// <summary>Everything the window can show.</summary>
    public static void Ask(NativePictures p)
    {
        Own(p, Dialog); Own(p, Preview); Own(p, Portrait);
        Rests(p, Info);
        AskClose(p); AskSlots(p);
    }

    protected override bool Members(string binding, List<(string Name, object Value)> members) => host.Members(binding, members);
    protected override (int, ChatRect) Lit =>
        win.Hover is { Part: (int)BossRewardPart.Slot } h ? (h.Index, BossRewardWindow.SlotBox(h.Index)) : (-1, default);
    static Vector2 PreviewAt => At(BossRewardWindow.Preview.X, BossRewardWindow.Preview.Y);

    protected override void Make()
    {
        (back, page, grounds) = (NewLayer(), NewLayer(), NewLayer());
        if (pics.PlaceOf(Preview, "m_rewardInfo") is { } at) win.PlaceInfo(PreviewAt.X + at.X, PreviewAt.Y + at.Y);
        info = NewPart(Info, 0, p => DrawPicture(p.Layer, pics.Get(Info, p.Frame), At(win.InfoBox.X, win.InfoBox.Y)));
        MakeClose(BossRewardWindow.CloseBox.X, BossRewardWindow.CloseBox.Y);
        MakeSlots(18);
    }

    protected override void Fill()
    {
        var d = win.TakeDirty();
        if (!Filled)
        {
            d = PlainDirty.All;
            Ground(back, Dialog, Vector2.Zero);
            Ground(back, Preview, PreviewAt);
            for (int i = 0; i < 18; i++) DrawPicture(grounds, EmptySlot(pics), At(BossRewardWindow.SlotBox(i).X, BossRewardWindow.SlotBox(i).Y));
        }
        if ((d & PlainDirty.Content) != 0)
        {
            page.Clear();
            var at = pics.PlaceOf(Dialog, "m_profile") ?? At(162, 62);
            DrawPicture(page, Own(pics, Portrait), at);
            // The movie leaves two units of the frame free on every side.
            DrawImage(page, win.Model.Portrait, at + new Vector2(2, 2), 94, 95);
            One(page, Dialog, "m_title", win.Model.Title, Vector2.Zero);
        }
        if ((d & PlainDirty.Rows) != 0)
            for (int i = 0; i < 18; i++) SetSlot(i, i < win.SlotCount ? win.Model.Slots[i] : null, BossRewardWindow.SlotBox(i));
        Show(info, win.StateOf(new((int)BossRewardPart.Info)));
        ShowClose();
        LightSlot();
    }
}
