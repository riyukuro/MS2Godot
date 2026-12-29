using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

public enum SceneExitSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Exit }

/// <summary>What the button that leaves a salon says, whoever draws it.</summary>
public sealed class SceneExitView : WindowView
{
    /// <summary>So long it stays down after a press and takes no other, as the movie's button.</summary>
    const double Held = 0.5;
    double held;
    public bool IsHeld => held > 0;
    public void Press()
    {
        if (IsHeld) return;
        held = Held;
        Tell("OnExit");
    }
    /// <summary>Lets time pass; whether it comes up now.</summary>
    internal bool Run(double dt) => IsHeld && (held -= dt) <= 0;
}

/// <summary>A phone's screen for the button: how much larger it is than on a PC, and how far it stays from the edges, in pixels.</summary>
public readonly record struct SceneExitRoom(PhoneScreen Screen, double Scale, double Right, double Bottom)
{
    /// <summary>As high as the buttons at the foot of a page.</summary>
    public static SceneExitRoom Of(PhoneMetrics m) => new(m.Screen, Math.Max(1, m.Foot / SceneExitWindow.High), m.Screen.Width - m.SafeRight + m.Gap, m.Screen.Height - m.SafeBottom + m.Gap);
}

/// <summary>The button in the lower right corner that leaves a salon (UISceneGameBeautyShop): the lobby's corner button with its door.</summary>
public sealed class SceneExitWindow : PlacedWindow
{
    public const double Wide = 82, High = 84;
    /// <summary>How far the original's stands from the right and the lower edge of the stage.</summary>
    public const double FromRight = 18, FromBottom = 12;

    static readonly PressSounds sounds = PressSounds.Of((SceneExitSpot.None, "nothing"), (SceneExitSpot.Body, "the button fills it"), (SceneExitSpot.Bar, "it has no bar"));

    public readonly SceneExitView View;
    public readonly SceneExitRoom? Room;

    public SceneExitWindow(SceneExitView view, SceneExitRoom? room = null) { (View, Room) = (view, room); view.CentredSize = (Width, Height); }

    public double Scale => Room?.Scale ?? 1;
    public override double Width => Wide * Scale;
    public override double Height => High * Scale;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    /// <summary>Its left upper corner on a stage.</summary>
    public (double X, double Y) On(double stageW, double stageH) => Room is { } r
        ? (stageW - r.Right - Width, stageH - r.Bottom - Height)
        : (stageW - FromRight - Width, stageH - FromBottom - Height);

    protected override void Lay(PlaceList into) => into.Add((int)SceneExitSpot.Exit, 0, 0, 0, Width, Height);
    protected override void Click(PlaceHit hit, bool shift) { if ((SceneExitSpot)hit.Part == SceneExitSpot.Exit) View.Press(); }
    public override (int Part, int Index) PadFirst => ((int)SceneExitSpot.Exit, 0);
    protected override bool Runs => View.IsHeld;
    protected override void Run(double dt) { if (View.Run(dt)) Mark(PlacedMarks.States); }
}

/// <summary>The button on the stage of the scenes. What it reports reaches <see cref="SceneGameBeautyShopController"/> as the movie's callback does.</summary>
public sealed class SceneExitHost : PlacedWindowHost
{
    public readonly SceneExitWindow Window;

    public SceneExitHost(SceneGameBeautyShopController controller, SceneExitRoom? room = null) : this(controller, new SceneExitWindow(new SceneExitView(), room)) { }

    SceneExitHost(SceneGameBeautyShopController controller, SceneExitWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window) controller.Native = null; });
        controller.Native = window;
    }
}
