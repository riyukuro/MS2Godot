using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The clock of the room timer and of the trigger timer, drawn from <see cref="NativeTimer"/>. Everything is drawn once at the place
/// where the window rests; a turning digit moves the line between its new and its old letter, and the window's way in and its beat
/// move the whole. The pictures, their places and how they move come from the player's own movie file.
/// </summary>
public sealed partial class TimerCanvas : GuildCanvasBase
{
    /// <summary>One timer's movie and its three clips: the window, its clock and a digit.</summary>
    public sealed record Look(string Movie, string Window, string Clock, string Digit)
    {
        public readonly string More = Clock + "/time_increase_effect", Less = Clock + "/time_decrease_effect";
    }

    public static readonly Look Room = new("uitimerdialog", "timer_dialog_popup", "timer_motionTimer", "UITimerDialog_fla.timer_3");
    public static readonly Look Trigger = new("uitriggertimerdialog", "trigger_timer_dialog", "trigger_timer_motionTimer", "UITriggerTimerDialog_fla.timer_3");

    const string ClockName = "m_timer", NewName = "num2", Letter = "textField";
    const int GroundDepth = 2, HingeDepth = 67, ColonDepth = 71, RedFrame = 10;
    /// <summary>The line over which the new letter shows and under which the old one, by the frame of the turn (the movie's masks).</summary>
    static readonly float[] Lines = { Low, 2, 2.6f, 4.35f, 7.25f, 11.35f, 16.6f, 23, 23, 23.6f, 25.35f, 28.25f, 32.35f, 37.6f, Low };
    const float Left = -3, Wide = 35, High = 42, Low = 44;
    static readonly StringName NodeName = "Timer";

    sealed class Turn
    {
        public DrawLayer New, Old;
        public PictureText Text;
        public Transform2D Place;
        public LayerTrack[] Parts;
        public int Frame = -1;
    }

    readonly NativeTimer part;
    readonly Look look;
    readonly Turn[] turns = new Turn[NativeTimer.Digits];
    DrawLayer window, ground;
    (Transform2D Xf, Color Mul)[] ways;
    LayerTrack more, less;
    Transform2D rest;
    int frame = -1, light = -1;
    bool? red;

    public TimerCanvas(NativeTimer part, Look look, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(look.Movie, null, part, assets, art, image, missing)
    {
        (this.part, this.look) = (part, look);
        Name = NodeName;
    }

    public static void Ask(NativePictures p, Look look)
    {
        var rest = RestOf(p, look);
        GroundOf(p, look, rest, false);
        GroundOf(p, look, rest, true);
        OverOf(p, look, rest);
        for (int i = 0; i < NativeTimer.Digits; i++) LetterOf(p, look, DigitAt(p, look, rest, i), i);
        p.Tracks(look.Digit);
        if (look != Room) return;
        p.Tracks(look.More);
        p.Tracks(look.Less);
    }

    static Transform2D RestOf(NativePictures p, Look look) => ClockOf(p, look)[NativeTimer.RestFrame].Xf;
    static (Transform2D Xf, Color Mul)[] ClockOf(NativePictures p, Look look) => p.Tracks(look.Window).Parts.Find(static c => c.Name == ClockName).Frames;
    static NativePicture GroundOf(NativePictures p, Look look, Transform2D at, bool red) =>
        p.Part(look.Clock, "ground", static (name, _) => string.IsNullOrEmpty(name), red ? RedFrame : 0, at, to: GroundDepth);
    static NativePicture OverOf(NativePictures p, Look look, Transform2D at) =>
        p.Part(look.Clock, "over", static (name, _) => string.IsNullOrEmpty(name), 0, at, from: HingeDepth, to: ColonDepth);
    static Transform2D DigitAt(NativePictures p, Look look, Transform2D at, int i) => at * (p.TransformOf(look.Clock, "t" + (i + 1)) ?? Transform2D.Identity);
    static NativePicture LetterOf(NativePictures p, Look look, Transform2D at, int i) =>
        p.Part(look.Digit, "letter" + i, static (name, _) => name is NewName or Letter, 0, at);

    /// <summary>The clock's face is a picture of fixed size: its letters stay as large as it is made for.</summary>
    protected override PaintStyle StyleOf(PictureText t) => t.Style;

    protected override void Make()
    {
        rest = RestOf(pics, look);
        ways = ClockOf(pics, look);
        window = NewLayer();
        ground = NewLayer(window);
        for (int i = 0; i < turns.Length; i++)
        {
            var place = DigitAt(pics, look, rest, i);
            var turn = turns[i] = new() { New = ClipIn(window), Old = ClipIn(window), Place = place, Text = LetterOf(pics, look, place, i).Texts[0] };
            turn.Parts = MovingIn(window, look.Digit, place, false);
        }
        var over = NewLayer(window);
        var top = OverOf(pics, look, rest);
        DrawPicture(over, top, Vector2.Zero);
        foreach (var t in top.Texts) DrawText(over, t, t.Initial, Vector2.Zero);
        if (look != Room) return;
        more = MovingIn(window, look.More, rest * (pics.TransformOf(look.Clock, "time_increase_effect") ?? Transform2D.Identity), true)[0];
        less = MovingIn(window, look.Less, rest * (pics.TransformOf(look.Clock, "time_decrease_effect") ?? Transform2D.Identity), true)[0];
    }

    DrawLayer ClipIn(DrawLayer under)
    {
        var clip = NewLayer(under);
        RenderingServer.CanvasItemSetClip(clip.Id, true);
        return clip;
    }

    /// <summary>The pictures that a clip at <paramref name="place"/> moves over its frames.</summary>
    LayerTrack[] MovingIn(DrawLayer under, string symbol, Transform2D place, bool light)
    {
        var at = NewLayer(under);
        RenderingServer.CanvasItemSetTransform(at.Id, place);
        var found = new List<LayerTrack>();
        foreach (var p in pics.Tracks(symbol).Parts)
        {
            if (p.Name != null || p.Pictures == null) continue;
            var l = NewLayer(at, additive: light);
            DrawPicture(l, p.Pictures[0], Vector2.Zero);
            found.Add(new LayerTrack(l, p));
        }
        return found.ToArray();
    }

    protected override bool Moves => base.Moves || part.Moving;

    protected override void Move(double delta)
    {
        base.Move(delta);
        if (!part.Moving) return;
        if (part.Advance(delta)) Letters();
        Pose();
    }

    protected override void Fill()
    {
        if (red != part.Low)
        {
            red = part.Low;
            ground.Clear();
            DrawPicture(ground, GroundOf(pics, look, rest, part.Low), Vector2.Zero);
        }
        Letters();
        Pose();
        part.Drawn();
    }

    void Letters()
    {
        for (int i = 0; i < turns.Length; i++)
        {
            var t = turns[i];
            t.New.Clear();
            t.Old.Clear();
            DrawText(t.New, t.Text, One(part[i].New), Vector2.Zero);
            if (part[i].Frame > 0) DrawText(t.Old, t.Text, One(part[i].Old), Vector2.Zero);
        }
    }

    static readonly string[] Ciphers = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };
    static string One(char c) => c is >= '0' and <= '9' ? Ciphers[c - '0'] : "";

    /// <summary>Puts what moves where its frame has it; nothing is drawn anew.</summary>
    void Pose()
    {
        if (frame != part.Frame)
        {
            frame = part.Frame;
            var (xf, mul) = ways[frame];
            RenderingServer.CanvasItemSetTransform(window.Id, xf * rest.AffineInverse());
            RenderingServer.CanvasItemSetModulate(window.Id, mul);
        }
        for (int i = 0; i < turns.Length; i++) PoseDigit(turns[i], part[i].Frame);
        if (more == null) return;
        int now = part.Effect < 0 ? -1 : part.Effect;
        if (now < 0 && light < 0) return;
        light = now;
        more.Show(part.Added ? now : -1);
        less.Show(part.Added ? -1 : now);
    }

    static void PoseDigit(Turn t, int now)
    {
        if (t.Frame == now) return;
        t.Frame = now;
        float line = Lines[Math.Min(now, Lines.Length - 1)];
        RenderingServer.CanvasItemSetCustomRect(t.New.Id, true, t.Place * new Rect2(Left, line - High, Wide, High));
        RenderingServer.CanvasItemSetCustomRect(t.Old.Id, true, t.Place * new Rect2(Left, line, Wide, Low - line));
        RenderingServer.CanvasItemSetVisible(t.Old.Id, line < Low);
        foreach (var p in t.Parts) p.Show(now);
    }
}
