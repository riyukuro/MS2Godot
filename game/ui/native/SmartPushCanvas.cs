using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The strip of offers, drawn from <see cref="NativeSmartPush"/> with the player's own movie file. An offer is drawn once for what it
/// says; then its layers only move and fade: it comes in, a light crosses its button, its bubble bobs, and a running one has a light
/// or turns.
/// </summary>
public sealed partial class SmartPushCanvas : NativeWindowCanvas
{
    public const string Movie = "uismartpush";
    const string Coming = "UISmartPush_movie", Entity = "UISmartPush_entity", Label = "UISmartPush_label", Bubble = Entity + "/m_eventPopup";
    const string ButtonOf = "UISmartPush_btn", Sweep = ButtonOf + "/@4,0", SwitchLight = ButtonOf + "/activeEffect";
    const string Running = "UISmartPush_active", RunningLight = Running + "/@3,0", Turning = SmartPushButton.Turning;
    /// <summary>The unnamed clip in the bubble's clip that bobs, with all that is in it.</summary>
    const string Bobbing = Bubble + "/@1,0";
    const int TextDepth = 3;
    /// <summary>The button as it stands, under the mouse and pressed.</summary>
    static readonly string[] Shapes = [ButtonOf + "/@1,0", ButtonOf + "/@1,10", ButtonOf + "/@1,20"];
    static readonly StringName NodeName = "SmartPushStrip";

    /// <summary>The client's own numbers for a running offer: the picture's half width and height above the button's place, the
    /// turning clip's size and place, and the smaller icon of one that is done.</summary>
    const float RunningHalf = 45, RunningY = -15, TurnScale = .8f, TurnHalf = 24.8f, TurnY = 6, SmallScale = .8f, SmallAt = 21;

    readonly NativeSmartPush part;
    readonly List<Sheet> sheets = [];
    PictureText label, bubble;
    Vector2 labelAt, bubbleAt;
    int iconsRead;
    double waited;

    /// <summary>What one offer is drawn on, as long as it is there; the next new one takes it over.</summary>
    sealed class Sheet
    {
        public SmartPushButton Of;
        public int Version = -1;
        public double X = double.NaN, W = double.NaN, BubbleW = double.NaN;
        public int State = -1;
        public string Late, RunLate;
        public RichText Text, Popup;

        public DrawLayer Root, Under, Words, Button, Icon, Run, RunIcon, Turn, Bubble, BubbleBack, BubbleWords, SwitchLightAt;
        public readonly DrawLayer[] Shapes = new DrawLayer[SmartPushCanvas.Shapes.Length];
        public LayerTrack Come, Bob;
        public SweepSteps Sweep, SwitchLight, RunLight, Turned;
    }

    public SmartPushCanvas(NativeSmartPush part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    /// <summary>All the pictures of the strip.</summary>
    public static void Ask(NativePictures pics)
    {
        pics.Tracks(Coming);
        pics.Tracks(Bubble);
        pics.Stretch(Label + "/bg", (float)NativeSmartPush.LeastLabel, (float)NativeSmartPush.LabelH);
        pics.Stretch(Bobbing + "/bg", 25, (float)NativeSmartPush.BubbleH);
        pics.Get(Bobbing + "/tail", 0);
        pics.FieldAt(Label, TextDepth, 0);
        pics.FieldAt(Bobbing, TextDepth, 0);
        foreach (string shape in Shapes) pics.Get(shape, 0);
        pics.Sweep(Sweep);
        pics.Sweep(SwitchLight);
        pics.Sweep(RunningLight);
        pics.Tracks(Running);
        pics.Sweep(Turning);
    }

    protected override void Make()
    {
        label = pics.FieldAt(Label, TextDepth, 0) ?? throw new InvalidOperationException($"{Movie} has no caption");
        bubble = pics.FieldAt(Bobbing, TextDepth, 0) ?? throw new InvalidOperationException($"{Movie} has no bubble text");
        labelAt = pics.PlaceOf(Label, "textField") ?? default;
        bubbleAt = pics.PlaceOf(Bobbing, "textField") ?? default;
    }

    protected override void Fill()
    {
        part.Letters(StyleOf(label).Size, StyleOf(bubble).Size);
        if (part.TakeAnew())
            foreach (var s in sheets) s.Version = -1;
        var offers = part.Buttons;
        foreach (var s in sheets)
            if (s.Of != null && !Offered(offers, s.Of))
            {
                (s.Of, s.Late, s.RunLate) = (null, null, null);
                Seen(s.Root, false);
            }
        // all texts are laid out first: the width of one moves the others
        for (int i = 0; i < offers.Count; i++)
        {
            var (b, s) = (offers[i], SheetOf(offers[i]));
            if (s.Version == b.Version) continue;
            s.Text = LayOut(label, Plain(b.Text));
            s.Popup = b.HasBubble ? LayOut(bubble, b.Popup) : null;
            part.Holds(b, s.Text.Width, s.Popup?.Width ?? 0);
        }
        for (int i = 0; i < offers.Count; i++) Show(SheetOf(offers[i]), offers[i]);
        part.Drawn();
    }

    static bool Offered(IReadOnlyList<SmartPushButton> offers, SmartPushButton b)
    {
        for (int i = 0; i < offers.Count; i++) if (offers[i] == b) return true;
        return false;
    }

    Sheet SheetOf(SmartPushButton b)
    {
        Sheet free = null;
        foreach (var s in sheets)
        {
            if (s.Of == b) return s;
            if (s.Of == null) free ??= s;
        }
        if (free == null) sheets.Add(free = NewSheet());
        (free.Of, free.Version) = (b, -1);
        Seen(free.Root, true);
        return free;
    }

    Sheet NewSheet()
    {
        var s = new Sheet { Root = NewLayer() };
        s.Come = new LayerTrack(NewLayer(s.Root), Child(Coming, "entity"));
        (s.Under, s.Words) = (NewLayer(s.Come.Layer), NewLayer(s.Come.Layer));
        Put(s.Under, new Transform2D(0, new Vector2(0, (float)NativeSmartPush.LabelY)));
        Put(s.Words, new Transform2D(0, new Vector2(0, (float)NativeSmartPush.LabelY)));

        s.Button = NewLayer(s.Come.Layer);
        for (int i = 0; i < Shapes.Length; i++)
        {
            DrawPicture(s.Shapes[i] = NewLayer(s.Button), pics.Get(Shapes[i], 0), Vector2.Zero);
            Seen(s.Shapes[i], false);
        }
        Put(s.Icon = NewLayer(s.Button), pics.TransformOf(ButtonOf, "icon"));
        s.Sweep = Steps(s.Button, Sweep, pics.Tracks(ButtonOf).Parts.Find(static p => p.Depth == 4).Frames[0].Xf, false, out _);
        s.SwitchLight = Steps(s.Button, SwitchLight, pics.TransformOf(ButtonOf, "activeEffect"), true, out s.SwitchLightAt);

        s.Run = NewLayer(s.Come.Layer);
        s.RunIcon = NewLayer(s.Run);
        s.RunLight = Steps(s.Run, RunningLight, pics.Tracks(Running).Parts.Find(static p => p.Depth == 3).Frames[0].Xf, true, out _);
        s.Turned = Steps(s.Come.Layer, Turning, null, false, out s.Turn);

        s.Bubble = NewLayer(s.Come.Layer);
        s.Bob = new LayerTrack(NewLayer(s.Bubble), pics.Tracks(Bubble).Parts[0]);
        (s.BubbleBack, s.BubbleWords) = (NewLayer(s.Bob.Layer), NewLayer(s.Bob.Layer));
        return s;
    }

    NativeSweep.Part Child(string symbol, string name) =>
        pics.Tracks(symbol).Parts.Find(p => p.Name == name) ?? throw new InvalidOperationException($"{symbol} has no {name}");

    /// <summary>A clip the canvas steps through, on a layer that has the clip's place.</summary>
    SweepSteps Steps(DrawLayer under, string clip, Transform2D? at, bool add, out DrawLayer layer)
    {
        Put(layer = NewLayer(under), at);
        return new SweepSteps(this, layer, pics.Sweep(clip), add, moves: true);
    }

    static void Seen(DrawLayer l, bool shown) => RenderingServer.CanvasItemSetVisible(l.Id, shown);

    /// <summary>An offer in this frame: what it says is written where it is another, the rest is moved.</summary>
    void Show(Sheet s, SmartPushButton b)
    {
        if (s.X != b.X) Put(s.Root, new Transform2D(0, new Vector2((float)(s.X = b.X), 0)));
        if (s.Version != b.Version || s.W != b.W || s.BubbleW != b.BubbleW) Write(s, b);
        s.Come.Show(b.Come);
        if (b.HasButton)
        {
            int state = b.Down ? 2 : b.Over ? 1 : 0;
            if (state != s.State)
            {
                if (s.State >= 0) Seen(s.Shapes[s.State], false);
                Seen(s.Shapes[s.State = state], true);
            }
            s.Sweep.Show(b.Swept % SmartPushButton.SweepFrames is < SmartPushButton.SweepSeen and var f ? f : -1);
            if (b.Glows) s.SwitchLight.Show(b.Lit % SmartPushButton.GlowFrames);
            if (b.HasBubble) s.Bob.Show(b.Bobbed % SmartPushButton.BubbleFrames);
        }
        else if (b.Turns) s.Turned.Show(b.Lit % SmartPushButton.TurnFrames);
        else if (b.Glows) s.RunLight.Show(b.Lit % SmartPushButton.GlowFrames);
    }

    void Write(Sheet s, SmartPushButton b)
    {
        (s.Version, s.W, s.BubbleW) = (b.Version, b.W, b.BubbleW);
        float w = (float)b.W, middle = w / 2;
        s.Under.Clear();
        s.Words.Clear();
        DrawPicture(s.Under, pics.Stretch(Label + "/bg", w, (float)NativeSmartPush.LabelH), pics.PlaceOf(Label, "bg") ?? default);
        Line(s.Words, label, s.Text, labelAt, w);

        Seen(s.Button, b.HasButton);
        Seen(s.Run, b.Glows && !b.Toggle);
        Seen(s.Turn, b.Turns);
        Seen(s.Bubble, b.HasBubble);
        Seen(s.SwitchLightAt, b.HasButton && b.Glows);
        Put(s.Button, new Transform2D(0, new Vector2((float)(b.ButtonX - b.X), 0)));
        Put(s.Run, new Transform2D(0, new Vector2(middle - RunningHalf, RunningY)));
        Put(s.Turn, new Transform2D(0, new Vector2(TurnScale, TurnScale), 0, new Vector2(middle - TurnHalf, TurnY)));
        Put(s.RunIcon, b.SmallIcon ? new Transform2D(0, new Vector2(SmallScale, SmallScale), 0, new Vector2(SmallAt, SmallAt)) : pics.TransformOf(Running, "icon"));
        s.Late = b.HasButton ? DrawIcon(s.Icon, b.Icon) : null;
        s.RunLate = b.Glows && !b.Toggle ? DrawIcon(s.RunIcon, b.ActiveMovie) : null;

        if (!b.HasBubble) return;
        float p = (float)b.BubbleW;
        Put(s.Bubble, new Transform2D(0, new Vector2(middle - p / 2, (float)NativeSmartPush.BubbleY)));
        s.BubbleBack.Clear();
        s.BubbleWords.Clear();
        DrawPicture(s.BubbleBack, pics.Stretch(Bobbing + "/bg", p, (float)NativeSmartPush.BubbleH), Vector2.Zero);
        DrawPicture(s.BubbleBack, pics.Get(Bobbing + "/tail", 0), new Vector2((p - (float)NativeSmartPush.TailW) / 2, (float)NativeSmartPush.TailY));
        Line(s.BubbleWords, bubble, s.Popup, bubbleAt, p - 2 * (bubbleAt.X + bubble.Rect.Position.X));
    }

    /// <summary>A line in the middle of a field as wide as its ground; larger letters stand in the middle of the ground's height.</summary>
    void Line(DrawLayer layer, PictureText t, RichText laid, Vector2 at, float wide)
    {
        var style = StyleOf(t);
        float more = (float)(TextMeasure.LineHeight(style.FontClass, style.Size, 0) - TextMeasure.LineHeight(style.FontClass, t.Style.Size, 0));
        at += t.Rect.Position;
        DrawText(layer, t, laid, new Rect2(at.X, at.Y - more / 2, wide, t.Rect.Size.Y + more));
    }

    /// <summary>An offer's picture in its own size, and its path while it is still being read.</summary>
    string DrawIcon(DrawLayer layer, string path)
    {
        layer.Clear();
        if (path.Length == 0) return null;
        iconsRead = assets.ImagesRead;      // before it is asked for: one that finishes meanwhile is seen in the next frame
        bool ready = assets.ImageReady(As3View.PackImage(path));
        if (!ready || image(path) is not { } tex)
        {
            if (ready) return null;
            Wake();
            return path;
        }
        layer.Pages.Add(tex);
        RenderingServer.CanvasItemAddTextureRect(layer.Id, new Rect2(Vector2.Zero, tex.GetSize()), tex.GetRid());
        return null;
    }

    protected override bool Moves
    {
        get
        {
            foreach (var s in sheets) if (s.Late != null || s.RunLate != null) return true;
            return false;
        }
    }

    protected override void Move(double delta)
    {
        if ((waited += delta) < .5 && iconsRead == assets.ImagesRead) return;
        waited = 0;
        foreach (var s in sheets)
        {
            if (s.Late != null) s.Late = DrawIcon(s.Icon, s.Late);
            if (s.RunLate != null) s.RunLate = DrawIcon(s.RunIcon, s.RunLate);
        }
    }
}
