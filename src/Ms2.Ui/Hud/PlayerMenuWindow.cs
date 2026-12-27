namespace Ms2.Ui.Hud;

/// <summary>What a press on the player menu hits.</summary>
public enum PlayerMenuPart { None, Body, Line }

/// <summary>A line of the player menu: the number it sends and its words.</summary>
public readonly record struct PlayerMenuLine(int Id, string Label);

/// <summary>What stands over the lines: the name alone, or with <paramref name="Profile"/> the picture, the level, the name with
/// the sign of the job, and the trophies.</summary>
public readonly record struct PlayerMenuHead(bool Profile, string Name, string Level = "", string Picture = "", string Trophy = "", int Job = 0);

/// <summary>
/// The menu of another player, of a pet or of a poster (movie "uipopupmenu"), without its drawing. It lies on the stage of the
/// dialogs, whose units its own places are. It opens beside the place it is asked for at, slides in, and goes when a line is picked
/// or a press falls beside it.
/// </summary>
public sealed class PlayerMenuWindow : IDrawnWindow
{
    /// <summary>The movie's measures: the menu's width, the two heads, a line, and what is left under the last one.</summary>
    public const double Width = 199, ProfileHead = 186, NameHead = 37, LineHeight = 29, Foot = 9, LineX = 6, LineWidth = 187;
    /// <summary>The movie's 60 frames a second: frames the menu slides in, slides out, and the light runs over a profile's picture.</summary>
    public const int SlideIn = 14, SlideOut = 8, LightFrames = 29;
    const double FrameTime = 1.0 / 60, LongestStep = 0.05;

    enum Motion { Closed, Opening, Open, Closing }
    Motion motion;
    double time;
    int hover = -1, pressed = -1;

    public Action Changed { get; set; }
    /// <summary>The menu's box is another one: it opened, or it takes no press any more.</summary>
    public Action Resized = () => { };
    /// <summary>A line was picked. The menu is closed by then.</summary>
    public Action<int> Picked = _ => { };

    public bool Dirty => marked || stepped;
    bool marked = true, stepped;
    public IReadOnlyList<PlayerMenuLine> Lines { get; private set; } = [];
    public PlayerMenuHead Head { get; private set; }
    public double X { get; private set; }
    public double Y { get; private set; }
    public double Height => HeightOf(Head.Profile, Lines.Count);
    /// <summary>It can be used: neither gone nor on its way out.</summary>
    public bool Open => motion is Motion.Opening or Motion.Open;
    /// <summary>Something of it shows.</summary>
    public bool Shows => motion != Motion.Closed;
    public bool Leaves => motion == Motion.Closing;
    /// <summary>The frame of the motion that runs, from 0.</summary>
    public int Frame => (int)(time / FrameTime + 1e-6);

    public static double HeightOf(bool profile, int lines) => (profile ? ProfileHead : NameHead) + LineHeight * lines + Foot;

    /// <summary>Where a menu asked for at a point lies: right of it, or left of it when <paramref name="dirX"/> says so or the right
    /// has no room; its first line one unit under the point (<paramref name="dirY"/> 1), or its lines half above and half below it
    /// (2). It stays on the stage.</summary>
    public static (double X, double Y) PlaceFor(double x, double y, double dirX, double dirY, bool profile, int lines, double stageW, double stageH)
    {
        double height = HeightOf(profile, lines), reach = LineHeight * lines + Foot + 1;
        double bottom = dirY == 2 ? Math.Floor(y + reach / 2) : y + reach;
        double left = dirX < 0 || x + Width > stageW ? x - Width : x;
        return (Math.Max(0, left), Math.Max(0, Math.Min(bottom, stageH) - height));
    }

    /// <summary>Opens the menu. A stage too low for the picture over the lines gets the name alone.</summary>
    public void Show(PlayerMenuHead head, IReadOnlyList<PlayerMenuLine> lines, double x, double y, double dirX, double dirY, double stageW, double stageH)
    {
        if (head.Profile && HeightOf(true, lines.Count) > stageH) head = head with { Profile = false };
        (Head, Lines) = (head, lines);
        (X, Y) = PlaceFor(x, y, dirX, dirY, head.Profile, lines.Count, stageW, stageH);
        (hover, pressed) = (-1, -1);
        Start(Motion.Opening);
    }

    /// <summary>The picture came, or another one: null or empty for none.</summary>
    public void SetPicture(string path)
    {
        if (!Open || Head.Picture == path) return;
        Head = Head with { Picture = path };
        MarkAll();
    }

    /// <summary>The menu slides out. It takes no press from now on.</summary>
    public void ClosePopup()
    {
        if (!Open) return;
        (hover, pressed) = (-1, -1);
        Start(Motion.Closing);
    }

    void Start(Motion m)
    {
        (motion, time) = (m, 0);
        Resized();
        MarkAll();
    }

    public bool Counting => motion is Motion.Opening or Motion.Closing;

    public void Advance(double dt)
    {
        if (!Counting) return;
        int before = Frame;
        time += Math.Min(dt, LongestStep);      // the frame that built the menu does not skip its motion
        if (motion == Motion.Closing && Frame > SlideOut) { motion = Motion.Closed; MarkAll(); return; }
        if (motion == Motion.Opening && Frame >= (Head.Profile ? LightFrames : SlideIn)) motion = Motion.Open;
        if (Frame == before && motion != Motion.Open) return;
        stepped = true;
        Changed?.Invoke();
    }

    /// <summary>The state of a line, by the name of the movie's frames.</summary>
    public string StateOf(int line) => line != hover ? "up" : line == pressed ? "down" : "over";

    public int LineAt(double x, double y)
    {
        double down = y - Y - (Head.Profile ? ProfileHead : NameHead);
        if (!Open || x < X + LineX || x >= X + LineX + LineWidth || down < 0) return -1;
        int line = (int)(down / LineHeight);
        return line < Lines.Count ? line : -1;
    }

    public double LineY(int line) => (Head.Profile ? ProfileHead : NameHead) + LineHeight * line;

    void Set(int line, int held)
    {
        if (line == hover && held == pressed) return;
        (hover, pressed) = (line, held);
        MarkAll();
    }

    public bool Pressing => pressed >= 0;
    public void MouseMove(double x, double y) => Set(LineAt(x, y), pressed);
    public void MouseGone() => Set(-1, -1);
    public void PressedOutside() => ClosePopup();
    public void MouseDown(double x, double y) { int line = LineAt(x, y); Set(line, line); }

    public void MouseUp(double x, double y, bool shift)
    {
        int line = LineAt(x, y), held = pressed;
        Set(line, -1);
        if (line < 0 || line != held) return;
        int id = Lines[line].Id;
        ClosePopup();       // before the line acts: what it opens finds the menu gone
        Picked(id);
    }

    public void RightDown(double x, double y) { }
    public void RightUp(double x, double y) { }
    public bool Wheel(double x, double y, int steps) => false;

    static readonly PressSounds PartSounds = PressSounds.Of(
        (PlayerMenuPart.None, "beside the menu"), (PlayerMenuPart.Body, "the head and the rim take no press"));
    public PressSounds Sounds => PartSounds;
    public string PressSound(double x, double y) => PartSounds[(int)(LineAt(x, y) >= 0 ? PlayerMenuPart.Line : PlayerMenuPart.Body)];

    public void Wake() => Changed?.Invoke();
    public void MarkAll() { marked = true; Changed?.Invoke(); }
    public bool TakeDirty()
    {
        bool was = marked;
        marked = stepped = false;
        return was;
    }
}
