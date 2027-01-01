using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// The pane a cut scene film is shown in, drawn by the engine: black over the whole stage, the film on it, and in the lower right
/// corner the prompt that leaves it. The controller says which frame of the film shows (<see cref="CutSceneMovieController.StepSwf"/>);
/// the prompt and the way out run here, on the frames measured on the running pane.
/// </summary>
public sealed class NativeCutSceneFilm : NativeHudPart
{
    public const double FilmW = 1280, FilmH = 720;
    const int PromptStands = 19, PromptLeaves = 20, PromptGone = 37;
    /// <summary>The way out: the film goes in so many frames, what is behind it and the prompt lose a third of their light meanwhile.</summary>
    public const int LeaveFrames = 60;

    readonly Func<uint> now;
    NoticeClock clock;

    protected override int TooltipId => -41;

    public NativeCutSceneFilm(UiHost host, AsDisplayObject clip, Func<uint> now) : base(host, clip)
    {
        (this.now, clock) = (now, new(now()));
        Listen("mouseDown", () =>
        {
            began = UnderMouse();
            if (began == Prompt) UiSound.Play(UiSound.ButtonClick);     // a button is heard when it goes down
        });
    }

    /// <summary>The film's pane without its movie; the size it gets is the stage's (<see cref="Stand"/>).</summary>
    public static NativePartHost NewHost(CutSceneMovieController c)
    {
        var host = new NativePartHost(c, FilmW, FilmH);
        host.SetArea(new RectD(0, 0, FilmW, FilmH));
        return host;
    }

    // ---- where it stands

    /// <summary>The stage, which reaches a pixel over each edge of the window.</summary>
    public double Width { get; private set; } = FilmW;
    public double Height { get; private set; } = FilmH;

    /// <summary>The film's place on the stage: over its whole width and in the middle of its height. On a stage too low for that it
    /// keeps its own size, in the middle; on a phone, whose screens are all like that and small, it is as large as the height lets it.</summary>
    public (double X, double Y, double Scale) Place
    {
        get
        {
            double scale = Width / FilmW;
            if (FilmH * scale > Height) scale = safe == null ? 1 : Height / FilmH;
            return ((Width - FilmW * scale) / 2, (Height - FilmH * scale) / 2, scale);
        }
    }

    internal void Stand(double width, double height)
    {
        if (Width == width && Height == height) return;
        (Width, Height) = (width, height);
        MarkAll();
    }

    RectD? safe;
    /// <summary>What a phone's screen leaves for the prompt; null: no phone.</summary>
    public RectD? PhoneRoom => safe;
    /// <summary>The height of the prompt's letters, and of what a finger meets of it, at its own size.</summary>
    public const double PromptLetter = 20, PromptPress = 135;
    /// <summary>How much larger the prompt is on a phone.</summary>
    public double PhoneSize { get; private set; } = 1;

    public void SetPhone(RectD? room, double size)
    {
        if (PhoneSize == size && safe.Equals(room)) return;
        (safe, PhoneSize) = (room, size);
        MarkAll();
    }

    bool anew;
    public override void MarkAll() { anew = true; HitsChanged(); Mark(); }
    /// <summary>All texts are to be written again (once).</summary>
    public bool TakeAnew() { bool was = anew; anew = false; return was; }

    // ---- the film

    /// <summary>The frames of the film whose pictures are there, 0 before.</summary>
    public int FilmFrames { get; private set; }
    /// <summary>The frame that shows, from 0.</summary>
    public int Frame { get; private set; }

    /// <summary>A film begins: black until its pictures are there.</summary>
    internal void Begin()
    {
        (FilmFrames, Frame, left) = (0, 0, -1);
        Mark();
    }

    /// <summary>The film's pictures are there.</summary>
    public void FilmReady(int frames)
    {
        (FilmFrames, Frame) = (frames, 0);
        Mark();
    }

    internal void ShowFrame(int frame)
    {
        if (frame == Frame) return;
        Frame = frame;
        Mark();
    }

    // ---- the way out

    int left = -1;
    public bool Leaving => left >= 0;
    /// <summary>The film is gone.</summary>
    internal bool Gone => left > LeaveFrames;
    public double FilmLight => left <= 0 ? 1 : Math.Max(0, 1 - left / (double)LeaveFrames);
    /// <summary>The light of the ground and of the prompt.</summary>
    public double PaneLight => left <= 0 ? 1 : 1 - Math.Min(left, LeaveFrames) / (3.0 * LeaveFrames);

    internal void Leave() { if (left < 0) left = 0; }

    // ---- the prompt

    /// <summary>The prompt came once. It is a button from then on, also where it stood once it has left: until the server ends the film,
    /// a click there asks again, as it does in the movie.</summary>
    public bool PromptOn { get; private set; }
    public int PromptFrame { get; private set; } = PromptGone;
    bool leaves;
    public string Key { get; private set; } = "";
    public string Label { get; private set; } = "";
    /// <summary>The prompt shows the key; not to a finger, which has none to press: its words are the button.</summary>
    public bool KeyShown { get; private set; } = true;
    public void ShowKey(bool on)
    {
        if (KeyShown == on) return;
        KeyShown = on;
        Mark();
    }

    internal void ShowPrompt(string key, string label)
    {
        (PromptOn, leaves, PromptFrame, Key, Label) = (true, false, 0, key ?? "", label ?? "");
        HitsChanged();
        Mark();
    }

    internal void HidePrompt()
    {
        (PromptOn, leaves, PromptFrame) = (true, true, PromptLeaves);
        HitsChanged();
        Mark();
    }

    // ---- time

    bool PromptMoves => PromptOn && PromptFrame != (leaves ? PromptGone : PromptStands);

    /// <summary>A frame of the display.</summary>
    internal void Step()
    {
        if (!Leaving && !PromptMoves) { clock.Rest(now()); return; }
        for (int n = clock.Frames(now()); n > 0; n--) Turn();
    }

    internal void Turn()
    {
        if (PromptMoves) { PromptFrame++; Mark(); }
        if (Leaving && !Gone) { left++; Mark(); }
    }

    // ---- the mouse: the prompt takes it, and nothing behind the pane gets any

    static readonly object Prompt = new(), Ground = new();
    RectD prompt;

    /// <summary>What the prompt takes, as wide as its words are; the canvas knows that.</summary>
    public RectD PromptBox
    {
        get => prompt;
        set
        {
            if (prompt.Equals(value)) return;
            prompt = value;
            HitsChanged();
        }
    }
    /// <summary>The prompt was pressed.</summary>
    internal Action Skip = static () => { };

    protected override void AddHits(AsGraphics g) => g.drawRect(0, 0, Width, Height);
    public override object At(double x, double y) =>
        PromptOn && x >= prompt.X && y >= prompt.Y && x < prompt.X + prompt.W && y < prompt.Y + prompt.H ? Prompt : x >= 0 && y >= 0 && x < Width && y < Height ? Ground : null;
    public override void Press(object hit)
    {
        if (hit == Prompt) Skip();
    }
    // the prompt is a button of its own: one that was pressed beside it is not clicked
    object began;
    protected override void Clicked(object hit) { if (hit == began) Press(hit); }
    public override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => hit == Prompt ? prompt : default;
}
