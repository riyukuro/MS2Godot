using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="PreviewWindow"/> with the pictures of its movie. The figure is the client's own picture of it, which the
/// owner makes when it is asked for (<paramref name="image"/>).</summary>
sealed partial class PreviewCanvas : RewardCanvas
{
    static readonly StringName NodeName = "PreviewCanvas";
    public const string Movie = "uiitempreviewdialog";
    const string Dialog = "UIItemPreviewDialog", Exit = Dialog + "/m_close", Title = "export_label_title", Color = "export_renderer_color", Poses = "export_avatar_control_pose",
        Pose = "export_btn_avatar_pose", PoseIcon = Poses + "_0", Turn = "export_btn_mouse_rclick_move", Wheel = "export_btn_mouse_wheel";

    /// <summary>The size of the picture is that of the movie's place for it.</summary>
    static readonly string Avatar = FormattableString.Invariant($"img://{{0}}:avatar/{PreviewWindow.FigureWide}/{PreviewWindow.FigureHigh}");

    readonly PreviewWindow win;
    readonly string avatar;
    readonly Part[] poses = new Part[PreviewBoard.PoseCount];
    readonly List<Part> skins = new();
    DrawLayer figure, words, poseBack, skinLayer;
    bool shown;

    public PreviewCanvas(PreviewWindowHost host, object owner, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, avatar) = (host.Window, string.Format(Avatar, owner));
        Name = NodeName;
    }

    static readonly Func<string, string, bool> Unnamed = static (n, c) => n == null && c != Efc;
    /// <summary>The depth of the figure: the window lies under it, the ground of the two mouse pictures over it.</summary>
    const int FigureDepth = 7;
    static NativePicture BackOf(NativePictures pics) => pics.Part(Dialog, "back", Unnamed, 0, Transform2D.Identity, to: FigureDepth);
    static NativePicture HintsOf(NativePictures pics) => pics.Part(Dialog, "hints", Unnamed, 0, Transform2D.Identity, from: FigureDepth + 1);
    static NativePicture PoseGround(NativePictures pics) => pics.Part(Poses, "back", static (n, _) => n == null, 0, Transform2D.Identity);
    static NativePicture Swatch(NativePictures pics) => Only(pics, Color, "m_colorBG");
    /// <summary>What stands over the colour: its frame and the hook of the picked one.</summary>
    static NativePicture SwatchMark(NativePictures pics, int frame) => pics.Part(Color, "mark", static (n, _) => n == null, frame, Transform2D.Identity);

    /// <summary>Names every picture the window draws, so that they are read ahead off the main thread.</summary>
    public static void Ask(NativePictures pics)
    {
        BackOf(pics);
        HintsOf(pics);
        PoseGround(pics);
        Swatch(pics);
        EmptyOf(pics);
        Only(pics, Dialog, "m_message");
        foreach (string s in new[] { Title, Turn, Wheel }) pics.Get(s, 0);
        for (int i = 1; i <= PreviewBoard.PoseCount; i++) pics.Get(PoseIcon + i, 0);
        Rests(pics, Exit);
        Rests(pics, Pose);
        Rests(pics, Color, frame => SwatchMark(pics, frame));
        AskTitleLight(pics);
        AskCommon(pics);
    }

    protected override void Make()
    {
        var back = NewLayer();
        DrawPicture(back, BackOf(pics), Vector2.Zero);
        DrawTitleLight(back, NewLayer(true));
        var front = NewLayer();
        DrawRich(front, Field(pics.Get(Title, 0)), assets.Str(PreviewBoard.Title), pics.PlaceOf(Dialog, "m_title") ?? At(78, 19), shrinks: true);
        figure = NewLayer();
        words = NewLayer();
        var hints = NewLayer();
        DrawPicture(hints, HintsOf(pics), Vector2.Zero);
        DrawPicture(hints, pics.Get(Turn, 0), At(PreviewWindow.TurnHint));
        DrawPicture(hints, pics.Get(Wheel, 0), At(PreviewWindow.WheelHint));
        DrawPicture(hints, EmptyOf(pics), At(win.BoxOf(new(RewardPart.Slot))));
        skinLayer = NewLayer();
        poseBack = NewLayer();
        for (int i = 0; i < poses.Length; i++) poses[i] = NewPart(Pose, i, DrawPose);
        NewSlot(new(RewardPart.Slot));
        NewButton(Exit, new(RewardPart.Close));
        MakeGlow();
    }

    protected override void Fill()
    {
        var d = win.TakeDirty();
        if ((d & RewardDirty.Texts) != 0) { DrawFigure(); DrawWords(); }
        if ((d & RewardDirty.Slots) != 0) DrawSlots();
        if ((d & (RewardDirty.Slots | RewardDirty.Light)) != 0) { DrawSkins(); DrawGlow(); }
        if ((d & (RewardDirty.Texts | RewardDirty.Buttons)) != 0) { DrawButtons(); DrawPoses(); }
    }

    // the picture stays the same one while the figure in it moves
    void DrawFigure()
    {
        if (shown == win.Board.Figure) return;
        figure.Clear();
        shown = win.Board.Figure && image(avatar) is not null;
        if (!shown || image(avatar) is not { } picture) return;
        figure.Pages.Add(picture);
        RenderingServer.CanvasItemAddTextureRect(figure.Id, new Rect2(At(PreviewWindow.FigureX, PreviewWindow.FigureY), picture.GetSize()), picture.GetRid());
    }

    void DrawWords()
    {
        words.Clear();
        if (win.Board.Message.Length > 0) DrawRich(words, Field(Only(pics, Dialog, "m_message")), Escaped(win.Board.Message), Vector2.Zero, bottom: true);
    }

    void DrawSkins()
    {
        while (skins.Count < win.Board.Skins.Count) skins.Add(NewPart(Color, skins.Count, DrawSkin, NewLayer(skinLayer)));
        for (int i = 0; i < skins.Count; i++)
        {
            if (i >= win.Board.Skins.Count) { Hide(skins[i]); continue; }
            string state = PickedState(new(RewardPart.Tile, i), i == win.Board.Skin);
            if (skins[i].State != state) Show(skins[i], state);
        }
    }

    string PickedState(RewardHit hit, bool picked) => !picked ? StateOf(hit) : StateOf(hit) switch { "over" => "selected_over", "down" => "selected_down", _ => "selected_up" };

    void DrawSkin(Part p)
    {
        if (p.Index >= win.Board.Skins.Count) return;
        var at = At(win.BoxOf(new(RewardPart.Tile, p.Index)));
        uint c = win.Board.Skins[p.Index].Shown;
        Swatch(pics).Draw(p.Layer.Id, at, Godot.Color.Color8((byte)(c >> 16), (byte)(c >> 8), (byte)c));
        DrawPicture(p.Layer, SwatchMark(pics, p.Frame), at);
    }

    void DrawPoses()
    {
        poseBack.Clear();
        if (!win.Board.Poses) { foreach (var p in poses) Hide(p); return; }
        DrawPicture(poseBack, PoseGround(pics), pics.PlaceOf(Dialog, "m_actionList") ?? At(171, 626));
        for (int i = 0; i < poses.Length; i++)
        {
            string state = PickedState(new(RewardPart.Button, i), i == win.Board.Pose);
            if (poses[i].State != state) Show(poses[i], state);
        }
    }

    void DrawPose(Part p)
    {
        var at = At(win.BoxOf(new(RewardPart.Button, p.Index)));
        DrawPicture(p.Layer, pics.Get(PoseIcon + (p.Index + 1), 0), at);
        DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), at);
    }
}
