using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The window of the intimacy's history drawn by the engine (<see cref="WeddingHistoryWindow"/>) from the pictures of the game's own movie.</summary>
public sealed partial class WeddingHistoryCanvas : PlacedCanvas
{
    public const string Movie = "uiweddingaffinitydialog";
    const string Dialog = "UIWeddingAffinityDialog", Info = Dialog + "/m_info", Log = Dialog + "/m_history", Tab = "export_btn_tab", Slider = "groupmessenger_thumb";
    const double PlainTab = 72;
    const float LineRoom = 30;
    /// <summary>The fields have no names of their own: they are known by their depth.</summary>
    const int TitleDepth = 23, WaysDepth = 6, FirstDepth = 7, FootDepth = 8, HeadingDepth = 9;
    static readonly Vector2 titleAt = new(98, 15), infoAt = new(16, 109), logAt = new(34, 101);
    static readonly (int Depth, string Text, Vector2 At)[] texts =
    [
        (HeadingDepth, WeddingHistoryView.Heading, new(168, 111)), (FirstDepth, WeddingHistoryView.First, new(58, 153)),
        (WaysDepth, WeddingHistoryView.Ways, new(58, 212)), (FootDepth, WeddingHistoryView.Foot, new(38, 464)),
    ];
    static readonly StringName NodeName = "WeddingHistoryCanvas";
    static readonly Func<string, string, bool> unnamed = static (n, _) => n == null;
    static readonly Func<string, string, bool> tabParts = static (n, _) => n is null or TextField;

    readonly WeddingHistoryWindow win;
    readonly WeddingHistoryView view;
    Part thumb;
    PictureText line;

    public WeddingHistoryCanvas(WeddingHistoryWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, view) = (host.Window, host.Window.View);
        Name = NodeName;
    }

    static NativePicture Bare(NativePictures p, string symbol) => p.Part(symbol, "ground", unnamed, 0, Transform2D.Identity);

    public static void Ask(NativePictures p)
    {
        AskPlain(p, null, 0);
        AskStretched(p, Tab, WeddingHistoryWindow.TabWidth / PlainTab, part: tabParts);
        Frame(p, Dialog); Bare(p, Info); Bare(p, Log); Only(p, Log, TextField);
        p.FieldAt(Dialog, TitleDepth, 0);
        foreach (var t in texts) p.FieldAt(Info, t.Depth, 0);
        Rests(p, Slider);
    }

    protected override void Make()
    {
        base.Make();
        thumb = NewPart(Slider, 0, p => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), Vector2.Zero));
        var field = Named(Only(pics, Log, TextField), TextField);
        line = field with { Rect = new Rect2(field.Rect.Position, new Vector2(field.Rect.Size.X, LineRoom)) };
    }

    protected override string BarOf(int list) => null;
    protected override bool HasLight => false;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        DrawText(front, pics.FieldAt(Dialog, TitleDepth, 0), assets.Str(WeddingHistoryView.Title), titleAt);
        if (view.Tab == 1) { DrawPicture(back, Bare(pics, Log), logAt); return; }
        DrawPicture(back, Bare(pics, Info), infoAt);
        foreach (var t in texts) DrawRich(front, pics.FieldAt(Info, t.Depth, 0), assets.Str(t.Text), t.At, shrinks: true);
    }

    protected override void DrawRow(int list, int index, RowView v) =>
        DrawText(v.Over, line, view.Lines[index], new Vector2(0, (float)(logAt.Y - WeddingHistoryWindow.LinesY)));

    protected override void FillMore(PlacedMarks m)
    {
        var list = win.List;
        if (list.Hidden || list.Bar.Last == 0) { if (thumb.State != null) Hide(thumb); return; }
        Put(thumb.Layer, new Transform2D(0, At(list.Bar.X, list.Bar.ThumbY)));
        string state = list.Bar.Dragging ? "down" : StateOf(new((int)WeddingHistorySpot.Thumb));
        if (thumb.State != state) Show(thumb, state);
    }

    protected override Face? FaceOf(in Place p) => (WeddingHistorySpot)p.Part switch
    {
        WeddingHistorySpot.Close => new(Exit),
        WeddingHistorySpot.Tab => new(Tab, assets.Str(WeddingHistoryView.Tabs[p.Index])) { Wide = PlainTab, Selected = p.Index == view.Tab, Part = tabParts },
        _ => null,
    };
}
