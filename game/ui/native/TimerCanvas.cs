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

    const string ClockName = "m_timer";
    const int GroundDepth = 2, HingeDepth = 67, ColonDepth = 71, RedFrame = 10;
    static readonly StringName NodeName = "Timer";

    readonly NativeTimer part;
    readonly Look look;
    FlipDigits digits;
    DrawLayer window, ground;
    (Transform2D Xf, Color Mul)[] ways;
    LayerTrack more, less;
    Transform2D rest;
    int frame = -1;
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
        FlipDigits.Ask(p, look.Clock, look.Digit, rest, NativeTimer.Digits);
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

    /// <summary>The clock's face is a picture of fixed size: its letters stay as large as it is made for.</summary>
    protected override PaintStyle StyleOf(PictureText t) => t.Style;

    protected override void Make()
    {
        rest = RestOf(pics, look);
        ways = ClockOf(pics, look);
        window = NewLayer();
        ground = NewLayer(window);
        digits = new(this, pics, look.Clock, look.Digit, rest, NativeTimer.Digits, window);
        var over = NewLayer(window);
        var top = OverOf(pics, look, rest);
        DrawPicture(over, top, Vector2.Zero);
        foreach (var t in top.Texts) DrawText(over, t, t.Initial, Vector2.Zero);
        if (look != Room) return;
        more = FlipDigits.MovingIn(this, pics, window, look.More, rest * (pics.TransformOf(look.Clock, "time_increase_effect") ?? Transform2D.Identity), true)[0];
        less = FlipDigits.MovingIn(this, pics, window, look.Less, rest * (pics.TransformOf(look.Clock, "time_decrease_effect") ?? Transform2D.Identity), true)[0];
    }

    protected override bool Moves => base.Moves || part.Moving;

    protected override void Move(double delta)
    {
        base.Move(delta);
        if (!part.Moving) return;
        if (part.Advance(delta)) digits.Letters(part.Clock);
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
        digits.Letters(part.Clock);
        Pose();
        part.Drawn();
    }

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
        digits.Pose(part.Clock);
        if (more == null) return;
        // a light that does not play is hidden from the start: both are drawn when the clock is made
        more.Show(part.Added ? part.Effect : -1);
        less.Show(part.Added ? -1 : part.Effect);
    }
}
