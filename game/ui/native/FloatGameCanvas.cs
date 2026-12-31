using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The float game, drawn from <see cref="NativeFloatGame"/>. Everything is drawn once; the float moves, the goal's light and the light around
/// the window fade in the movie's own frames, and the water changes its colour when the float leaves the goal. The pictures, their places and
/// how they move come from the player's own movie file.
/// </summary>
public sealed partial class FloatGameCanvas : GuildCanvasBase
{
    public const string Movie = "uifishingfloatdialog";
    const string Dialog = "UIFishingFloatDialog", Water = "m_bg", Goal = "m_goal", Light = "m_effect", Float = "m_float", Key = "m_key";
    const string GoalClip = Dialog + "/" + Goal, LightClip = Dialog + "/" + Light;
    const int OutFrame = 5;
    static readonly StringName NodeName = "FloatGame";
    /// <summary>The water's window: the float shows in it only.</summary>
    static readonly Rect2 Glass = new(10, 10, 22, 176);

    readonly NativeFloatGame part;
    DrawLayer goal, floats, key;
    readonly DrawLayer[] waters = new DrawLayer[2];
    (Transform2D Xf, Color Mul)[] fades;
    LayerTrack[] lightParts;
    int lightFrames, frame = -1;
    bool? inGoal;

    public FloatGameCanvas(NativeFloatGame part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        WaterOf(p, true);
        WaterOf(p, false);
        Bubbles(p);
        Only(p, Dialog, Float);
        Only(p, Dialog, Key);
        for (int rank = 0; rank <= FloatGame.MostRank; rank++)
        {
            var at = GoalAt(new FloatGame(0, rank));
            GoalOf(p, at, GroundDepth);
            GoalOf(p, at, ShineDepth);
        }
        p.Tracks(GoalClip);
        p.Tracks(LightClip);
    }

    static readonly Func<string, string, bool> all = static (_, _) => true;
    static NativePicture WaterOf(NativePictures p, bool inGoal) => p.Part(Dialog, Water, all, inGoal ? 0 : OutFrame, Transform2D.Identity, within: Water);
    /// <summary>The rising bubbles: the renderer plays them.</summary>
    static NativePicture Bubbles(NativePictures p) => p.Part(Dialog, "bubbles", all, 0, Transform2D.Identity, from: BubbleDepth, to: BubbleDepth, nested: NativePictures.Plays);

    protected override void Make()
    {
        for (int i = 0; i < waters.Length; i++) DrawPicture(waters[i] = NewLayer(), WaterOf(pics, i == 1), Vector2.Zero);
        Bubbles(pics).Play(NewLayer(additive: true).Id, Vector2.Zero, pics.Rate, FrameRateClock.RenderTime, add: true);
        var at = GoalAt(part.Game);
        DrawPicture(NewLayer(), GoalOf(pics, at, GroundDepth), Vector2.Zero);
        var shine = pics.Tracks(GoalClip).Parts.Find(static p => p.Depth == ShineDepth);
        DrawPicture(goal = NewLayer(additive: true), GoalOf(pics, at, ShineDepth), Vector2.Zero, add: true);
        fades = shine.Frames;
        var light = NewLayer();
        RenderingServer.CanvasItemSetTransform(light.Id, pics.TransformOf(Dialog, Light) ?? Transform2D.Identity);
        lightParts = Moving(light, LightClip);
        var glass = NewLayer();
        RenderingServer.CanvasItemSetCustomRect(glass.Id, true, Glass);
        RenderingServer.CanvasItemSetClip(glass.Id, true);
        floats = NewLayer(glass);
        DrawPicture(floats, Only(pics, Dialog, Float), Vector2.Zero);
        key = NewLayer();
    }

    /// <summary>The goal as high as the fish's rank makes it: the file has it at <see cref="GoalOwnY"/>, <see cref="GoalOwn"/> high.</summary>
    static Transform2D GoalAt(FloatGame game)
    {
        float by = (float)(game.GoalHeight / GoalOwn);
        return new Transform2D(Vector2.Right, new Vector2(0, by), new Vector2(0, (float)(game.GoalY - GoalOwnY * by)));
    }
    /// <summary>The goal's ground, or the light over it at its full strength.</summary>
    static NativePicture GoalOf(NativePictures p, Transform2D at, int depth) => p.Part(Dialog, "goal" + depth, all, depth == ShineDepth ? ShineFrame : 0, at, within: Goal, from: depth, to: depth);
    const double GoalOwn = 56, GoalOwnY = 70;
    const int GroundDepth = 1, ShineDepth = 3, ShineFrame = 40, BubbleDepth = 3;

    LayerTrack[] Moving(DrawLayer under, string clip)
    {
        var tracks = pics.Tracks(clip);
        lightFrames = Math.Max(1, tracks.Frames);
        var found = new List<LayerTrack>();
        foreach (var p in tracks.Parts)
        {
            if (p.Pictures == null) continue;
            var l = NewLayer(under, additive: p.Add);
            DrawPicture(l, p.Pictures[0], Vector2.Zero);
            found.Add(new LayerTrack(l, p));
        }
        return found.ToArray();
    }

    /// <summary>A game runs as long as it is shown.</summary>
    protected override bool Moves => true;

    protected override void Move(double delta)
    {
        base.Move(delta);
        Pose();
    }

    protected override void Fill()
    {
        key.Clear();
        if (part.ShowsKey && part.Key.Length > 0)
        {
            var pic = Only(pics, Dialog, Key);
            DrawPicture(key, pic, Vector2.Zero);
            One(key, pic.Texts[0], part.Key, Vector2.Zero);
        }
        Pose();
        part.Drawn();
    }

    /// <summary>Puts everything where the game's frame has it; nothing is drawn anew.</summary>
    void Pose()
    {
        var game = part.Game;
        if (inGoal != game.InGoal)
        {
            inGoal = game.InGoal;
            for (int i = 0; i < waters.Length; i++) RenderingServer.CanvasItemSetVisible(waters[i].Id, i == 1 == game.InGoal);
        }
        if (frame == game.Frames) return;
        frame = game.Frames;
        RenderingServer.CanvasItemSetTransform(floats.Id, new Transform2D(0, new Vector2(0, (float)game.Y)));
        RenderingServer.CanvasItemSetModulate(goal.Id, new Color(1, 1, 1, fades[frame % fades.Length].Mul.A / fades[ShineFrame].Mul.A));
        foreach (var t in lightParts) t.Show(frame % lightFrames);
    }
}
