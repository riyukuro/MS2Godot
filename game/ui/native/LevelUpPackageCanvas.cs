using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The level up package drawn natively: the picture of <see cref="LevelUpPackageWindow"/>.</summary>
public sealed partial class LevelUpPackageCanvas : PlacedCanvas
{
    public const string Movie = "uileveluppackagedialog";
    const string Dialog = "UILevelUpPackageDialog", Before = "export_btn_page_prev", After = "export_btn_page_next", BoxTitle = "m_rewardText", BoxGround = "ikNode_1";
    static readonly StringName NodeName = "LevelUpPackageCanvas";
    static readonly PathArt way = new("UILevelUpPackageDialog_guideEntity", "UILevelUpPackageDialog_guideBar", LevelUpPackageWindow.Way) { TakeLabel = "$s_levelup_guide_receive_complete", First = "$s_levelup_guide_1lv" };

    readonly LevelUpPackageWindow win;
    readonly LevelUpPackageView view;

    public LevelUpPackageCanvas(LevelUpPackageWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        Frame(p, Dialog);
        Only(p, Dialog, BoxTitle); Only(p, Dialog, BoxGround);
        Rests(p, Exit); Rests(p, Before); Rests(p, After);
        AskPath(p, way);
    }

    protected override bool HasLight => false;
    protected override bool BarStays(int list) => false;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var frame = Frame(pics, Dialog);
        DrawPicture(back, frame, Vector2.Zero);
        DrawPicture(back, Only(pics, Dialog, BoxGround), Vector2.Zero);
        foreach (var t in frame.Texts) if (t.Initial is ['$', ..]) DrawText(back, t, assets.Str(t.Initial), Vector2.Zero);
        if (view.BoxTitle.Length > 0) DrawText(front, Named(Only(pics, Dialog, BoxTitle), BoxTitle), view.BoxTitle, Vector2.Zero);
        if (view.IsChosen(-1)) return;       // the start has no box
        for (int i = 0; i < LevelUpPackageWindow.Slots; i++)
            GroundSlot(At(LevelUpPackageWindow.ItemX + i * LevelUpPackageWindow.ItemStep, LevelUpPackageWindow.ItemY), LevelUpPackageWindow.ItemSize, view, i < view.Items.Count ? view.Items[i] : null);
    }

    protected override Face? FaceOf(in Place p) => (PackageSpot)p.Part switch
    {
        PackageSpot.Close => new(Exit),
        PackageSpot.Before => new(Before),
        PackageSpot.After => new(After),
        PackageSpot.Take => TakeFace(way),
        PackageSpot.Goal => GoalFace(way, view.Path, p.Index, view.IsChosen(p.Index)),
        _ => null,
    };

    protected override void DrawRow(int list, int index, RowView v) => DrawPathRow(way, view.Path, index, v, view, false);
}
