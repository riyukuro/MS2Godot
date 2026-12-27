using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The level-up guide drawn natively: the picture of <see cref="LevelUpGuideWindow"/>.</summary>
public sealed partial class LevelUpGuideCanvas : PlacedCanvas
{
    public const string Movie = "uilevelupguidedialog";
    const string Dialog = "UILevelUpGuideDialog", Cell = "UILevelUpGuideDialog_contents_renderer", EventBox = "UILevelUpGuideDialog_boost", Bar = "UILevelUpGuideDialog_scrollbar",
        Before = "export_btn_page_prev", After = "export_btn_page_next", Check = "export_checkbox", Range = "m_contentsLevel", Light = "m_effect";
    /// <summary>The frames of a picture's sign: of a boss and of a dungeon.</summary>
    const int Boss = 18, Dungeon = 9;
    /// <summary>What lies over a picture begins at this depth.</summary>
    const int Shade = 8;
    const float Spare = 0.4f;
    static readonly StringName NodeName = "LevelUpGuideCanvas";
    static readonly PathArt way = new("UILevelUpGuideDialog_guideEntity", "UILevelUpGuideDialog_guideBar", LevelUpPackageWindow.Way) { First = "$s_levelup_guide_1lv" };

    readonly LevelUpGuideWindow win;
    readonly LevelUpGuideView view;

    public LevelUpGuideCanvas(LevelUpGuideWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    static string Sign(NativePictures p) => p.ClassOf(Cell, "m_icon") ?? "";
    static NativePicture Whole(NativePictures p, string symbol) => p.Part(symbol, "ground", static (n, _) => n == null, 0, Transform2D.Identity);

    static NativePicture CellOf(NativePictures p) => p.Part(Cell, "ground", static (n, _) => n == null, 0, Transform2D.Identity, to: Shade - 1);
    /// <summary>The dark spot on a picture under its sign.</summary>
    static NativePicture ShadeOf(NativePictures p) => p.Part(Cell, "shade", static (n, _) => n == null, 0, Transform2D.Identity, from: Shade, to: Shade);

    public static void Ask(NativePictures p)
    {
        AskTitleLight(p);
        p.Get("export_label_title");
        Rests(p, Exit); Rests(p, Before); Rests(p, After); Rests(p, Check);
        Rests(p, Bar + "/upArrow"); Rests(p, Bar + "/downArrow"); Rests(p, Bar + "/thumb");
        Frame(p, Dialog); Whole(p, EventBox);
        Only(p, Dialog, Range); Only(p, Dialog, TextField);
        CellOf(p); ShadeOf(p); Only(p, Cell, TextField); Only(p, Cell, Light);
        foreach (int f in new[] { 0, Dungeon, Boss }) p.Get(Sign(p), f);
        AskPath(p, way);
    }

    protected override string BarOf(int list) => Bar;
    protected override bool BarStays(int list) => list == 1;
    protected override bool InBox(int list) => list == 2;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawAll(back, Frame(pics, Dialog), Vector2.Zero);
        DrawText(back, Named(pics.Get("export_label_title"), TextField), assets.Str("$s_levelup_guide_title"), pics.PlaceOf(Dialog, "m_title") ?? At(78, 19));
        foreach (var t in Only(pics, Dialog, TextField).Texts) DrawText(back, t, assets.Str(t.Initial), At(1.8, 0));
        DrawText(front, Named(Only(pics, Dialog, Range), Range), view.Title, Vector2.Zero);
    }

    void DrawAll(DrawLayer l, NativePicture ground, Vector2 at)
    {
        DrawPicture(l, ground, at);
        foreach (var t in ground.Texts) if (t.Initial is ['$', ..]) DrawText(l, t, assets.Str(t.Initial), at);
    }

    protected override void DrawBox(DrawLayer back, DrawLayer front) => DrawAll(back, Whole(pics, EventBox), At(win.Corner.X, win.Corner.Y));

    protected override Face? FaceOf(in Place p) => (GuideSpot)p.Part switch
    {
        GuideSpot.Close or GuideSpot.BoxClose => new(Exit),
        GuideSpot.Before or GuideSpot.BoxBefore => new(Before),
        GuideSpot.After or GuideSpot.BoxAfter => new(After),
        GuideSpot.Take or GuideSpot.BoxTake => TakeFace(way),
        GuideSpot.Goal => GoalFace(way, view.Path, p.Index, view.IsChosen(p.Index)),
        GuideSpot.BoxGoal => GoalFace(way, view.Event, p.Index, p.Index == view.Event.Here) with { State = p.Index == view.Event.Here ? "selected_up" : "up" },
        GuideSpot.PathItem or GuideSpot.BoxItem => SlotFace(p),
        GuideSpot.Kind => new(Check) { Selected = view.Shows(p.Index) },
        _ => null,
    };

    protected override void DrawRow(int list, int index, RowView v)
    {
        if (list == 0) { DrawPathRow(way, view.Path, index, v, view, false); return; }
        if (list == 2) { DrawPathRow(way, view.Event, index, v, view, false, way.First, view.Event.Here < 0); return; }
        for (int n = 0; n < LevelUpGuideWindow.Columns && index * LevelUpGuideWindow.Columns + n is var i && i < view.Contents.Count; n++)
        {
            var c = view.Contents[i];
            var at = At(n * LevelUpGuideWindow.CellStep, LevelUpGuideWindow.PictureY - 1);
            DrawPicture(v.Under, CellOf(pics), at);
            // the wide picture of a dungeon is cut, that of a raid pressed into its box
            RowIcon(v, Box(at.X + LevelUpGuideWindow.PictureX, at.Y + 1, LevelUpGuideWindow.PictureSize, LevelUpGuideWindow.PictureSize), c.Image, cut: c.Kind == 2 ? 0.01f : null);
            DrawPicture(v.Over, ShadeOf(pics), at);
            DrawPicture(v.Over, pics.Get(Sign(pics), c.Kind switch { 1 => Boss, 2 => Dungeon, _ => 0 }), at + (pics.PlaceOf(Cell, "m_icon") ?? At(14, 1)));
            // a line that fills its field to the last bit breaks, as in the movie: the list's edge would cut its first letter
            var label = Named(Only(pics, Cell, TextField), TextField);
            DrawWrapped(v.Over, label with { Rect = label.Rect.GrowIndividual(-Spare, 0, -Spare, 0) }, c.Label, at + At(0, 0.6));
            // the picture the mouse is on has a frame of light
            if (win.Under == i) DrawPicture(v.Add, Only(pics, Cell, Light), at, true);
        }
    }
}
