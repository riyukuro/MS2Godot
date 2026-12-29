using Ms2.Avm2.Flash;
using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>
/// What a cut scene shows over the world without its movie (ours): the bars and fades, the line below them, the title and the
/// story of an opening, a speaker's words and picture, the captions and the skip prompt. <see cref="CutSceneCinematicController"/>
/// says what, a canvas draws it. What replaces what, and all times, are measured on the running movie of both data sets, frame by
/// frame. Nothing runs while all of it stands.
/// </summary>
/// <remarks>Ours: the captions stand at every window size where the movie has them at 1920 x 1080 (it mixes pixels and units, so
/// that they moved with the resolution), and the skip prompt is as far from the right edge on every screen.</remarks>
public sealed class NativeCutScene : NativeHudPart
{
    /// <summary>The movie's own space.</summary>
    public const double StageW = 1920, StageH = 1200;

    /// <summary>What covers the picture. <see cref="Light"/> has only the shade below, and only the Korean files know it.</summary>
    public enum Ground { None, Bars, Fade, CutH, CutV, Opening, Intro, Light }

    /// <summary>The frames the movie's clips stand at, from 0: in, and the last one of the way out where it has one.</summary>
    const int DirectStands = 26, DirectLeaves = 27, DirectGone = 35, SpeakerStands = 26, SpeakerLeaves = 27, SpeakerGone = 34, NameStands = 24,
        PromptStands = 19, PromptLeaves = 20, PromptGone = 37, CaptionStands = 51, CaptionLeaves = 53, CaptionGone = 82, OpeningStands = 79, OpeningLeaves = 80, OpeningGone = 120;
    static int StandsAt(Ground g) => g switch { Ground.Bars or Ground.Light => 25, Ground.Fade => 11, Ground.CutH or Ground.CutV => 29, Ground.Opening => OpeningStands, Ground.Intro => 601, _ => 0 };

    readonly Func<uint> now;
    NoticeClock clock;

    protected override int TooltipId => -38;

    public NativeCutScene(UiHost host, AsDisplayObject clip, Func<uint> now) : base(host, clip) => (this.now, clock) = (now, new(now()));

    public static NativePartHost NewHost(CutSceneCinematicController c)
    {
        var host = new NativePartHost(c, StageW, StageH);
        host.SetArea(new RectD(0, 0, StageW, StageH));
        return host;
    }

    // ---- where it stands

    /// <summary>The window in the movie's space.</summary>
    public RectD Room { get; private set; } = new(0, 0, StageW, StageH);
    /// <summary>How large a unit of the movie is in the window.</summary>
    public double Scale { get; private set; } = 1;

    /// <summary>The movie's space in a window: over its whole width on a screen from 16:10 to 2:1, the lower edge at the window's, over
    /// its whole height on the others.</summary>
    public static (double X, double Y, double Scale) Fit(double w, double h)
    {
        double scale = w > h * 1.6 && w < h * 2 ? w / StageW : h / StageH;
        // it reaches a unit over the window's far edge
        return ((w - StageW * scale) / 2, h - StageH * scale, scale * (1 + 1 / StageW));
    }

    static bool Same(in RectD a, in RectD b) => a.X == b.X && a.Y == b.Y && a.W == b.W && a.H == b.H;

    /// <summary>Places the pane in a window of that size with that corner on the stage.</summary>
    internal void Stand(AsDisplayObject clip, double left, double top, double w, double h)
    {
        var (x, y, scale) = Fit(w, h);
        (clip.x, clip.y, clip.scaleX, clip.scaleY) = (left + x, top + y, scale, scale);
        var room = new RectD(-x / scale, -y / scale, w / scale, h / scale);
        if (Same(Room, room) && Scale == scale) return;
        (Room, Scale) = (room, scale);
        MarkAll();
    }

    RectD? safe;
    double phoneSize = 1;
    /// <summary>What a phone's screen leaves for words and the prompt, in the movie's space; null: no phone.</summary>
    public RectD? PhoneRoom => safe;
    /// <summary>The height of the prompt's letters, and of what a finger meets of it, at the movie's size.</summary>
    public const double PromptLetter = 20, PromptPress = 135;
    /// <summary>How much larger the prompt is on a phone.</summary>
    public double PhoneSize => phoneSize;
    double leastCaption, leastLetter;
    /// <summary>The smallest letters a phone shows, in the movie's units; 0: no phone.</summary>
    public double LeastLetter => leastLetter;
    public double SizeOf(Caption c) => Math.Max(c.Scale, leastCaption);

    /// <summary><paramref name="size"/>: how much larger than the movie's a finger and the eye need the prompt;
    /// <paramref name="caption"/>: the least size of a caption, whose second line has the prompt's letters;
    /// <paramref name="letter"/>: the height of the smallest letters.</summary>
    public void SetPhone(RectD? room, double size, double caption = 0, double letter = 0)
    {
        if (phoneSize == size && leastCaption == caption && leastLetter == letter && safe.HasValue == room.HasValue && Same(safe.GetValueOrDefault(), room.GetValueOrDefault())) return;
        (safe, phoneSize, leastCaption, leastLetter) = (room, size, caption, letter);
        MarkAll();
    }

    bool anew;
    public override void MarkAll() { anew = true; Mark(); }

    /// <summary>All texts are to be written again (once).</summary>
    public bool TakeAnew() { bool was = anew; anew = false; return was; }

    // ---- what shows

    public Ground Behind { get; private set; }
    public int BehindFrame { get; private set; }
    /// <summary>The words of an opening or an intro, and whether they are the large title.</summary>
    public string Story { get; private set; } = "";
    public bool IsTitle { get; private set; }

    /// <summary>The line in the lower bar.</summary>
    public string Direct { get; private set; } = "";
    public int DirectFrame { get; private set; } = DirectGone;
    string directNext;

    public string Speaker { get; private set; } = "";
    public string Script { get; private set; } = "";
    public int NameFrame { get; private set; } = NameStands;
    /// <summary>The speaker's picture, and which side it stands on.</summary>
    public string Picture { get; private set; } = "";
    public double PictureX { get; private set; }
    public int PictureFrame { get; private set; } = SpeakerGone;

    public bool PromptOn { get; private set; }
    public bool PromptVisible { get; private set; } = true;
    public int PromptFrame { get; private set; } = PromptGone;
    public string Key { get; private set; } = "";
    /// <summary>The prompt shows the key; not to a finger, which has none to press: its words are the button.</summary>
    public bool KeyShown { get; private set; } = true;
    public void ShowKey(bool on)
    {
        if (KeyShown == on) return;
        KeyShown = on;
        Mark();
    }
    public string Label { get; private set; } = "";

    /// <summary>A caption that shows. The canvas keeps what it drew for it by the object.</summary>
    public sealed class Caption
    {
        public string Type { get; init; }
        public string Text1 { get; init; }
        public string Text2 { get; init; }
        public string Align { get; init; }
        public double OffsetX { get; init; }
        public double OffsetY { get; init; }
        public double Scale { get; init; }
        public int Frame { get; internal set; }
    }

    readonly List<Caption> captions = new();
    /// <summary>The frames until a caption's time is over, which then ends all that are up, as in the movie.</summary>
    readonly List<int> captionTimes = new();
    public IReadOnlyList<Caption> Captions => captions;
    const double CaptionHigh = 86.2, CaptionTop = 170, CaptionBelow = 280;

    /// <summary>Where a caption stands that is <paramref name="wide"/> units wide at its own size.</summary>
    public (double X, double Y) PlaceOf(Caption c, double wide)
    {
        double size = SizeOf(c), w = wide * size, h = CaptionHigh * size, left = Room.X, width = Room.W;
        if (safe is { } s) (left, width) = (Math.Max(left, s.X), Math.Min(Room.X + Room.W, s.X + s.W) - Math.Max(left, s.X));
        double low = Room.H - CaptionBelow - h, x, y;
        x = Ends(c.Align, "Left") ? left : Ends(c.Align, "Right") ? left + width - w : left + (width - w) / 2;
        y = Begins(c.Align, "top") ? CaptionTop : Begins(c.Align, "bottom") ? low : (CaptionTop + low) / 2;
        x += c.OffsetX * Room.W;
        // a phone's cut-out takes nothing of it, as long as it has the room
        if (safe != null) x = Math.Max(left, Math.Min(x, left + width - w));
        return (x, y + c.OffsetY * Room.H);

        static bool Ends(string s, string end) => s != null && s.EndsWith(end, StringComparison.OrdinalIgnoreCase);
        static bool Begins(string s, string start) => s != null && s.StartsWith(start, StringComparison.OrdinalIgnoreCase);
    }

    // ---- what is said

    public void SetCinematic(int id, string text)
    {
        var g = id switch { 3 => Ground.Bars, 4 => Ground.Fade, 5 => Ground.CutH, 6 => Ground.CutV, 7 => Ground.Opening, 8 => Ground.Intro, 9 => Ground.Light, _ => Ground.None };
        if (g != Behind) (Behind, BehindFrame, Story, IsTitle) = (g, 0, "", false);
        HideScript();
        LeaveDirect(text ?? "");
    }

    void LeaveDirect(string next)
    {
        (directNext, DirectFrame) = (next, DirectLeaves);
        Mark();
    }

    public void SetOpening(string text, bool isOpening)
    {
        bool goes = string.IsNullOrEmpty(text);
        // an opening without words lets those before it go
        if (!goes || Behind != Ground.Opening) (Story, IsTitle) = (text ?? "", isOpening);
        (Behind, BehindFrame) = (Ground.Opening, goes ? OpeningLeaves : 0);
        Mark();
    }

    public void SetIntro(string text)
    {
        (Behind, BehindFrame, Story, IsTitle) = (Ground.Intro, 0, text ?? "", false);
        Mark();
    }

    public void SetScript(string name, string text, string picture, int align)
    {
        name ??= "";
        if (name != Speaker) (Speaker, NameFrame) = (name, 0);
        Script = text ?? "";
        // any other side: where the last one stood
        PictureX = align switch { 0 => 550, 1 => 0, 2 => 1100, _ => PictureX };
        if (string.IsNullOrEmpty(picture)) LeavePicture();
        else if (picture != Picture || PictureFrame >= SpeakerLeaves) (Picture, PictureFrame) = (picture, 0);
        LeaveDirect("");
    }

    void LeavePicture() { if (PictureFrame < SpeakerLeaves) PictureFrame = SpeakerLeaves; }

    public void HideScript()
    {
        (Speaker, Script) = ("", "");
        LeavePicture();
        Mark();
    }

    /// <summary>The line and the words go; what covers the picture stays until something else takes its place or the scene is left.</summary>
    public void Close()
    {
        HideScript();
        LeaveDirect("");
    }

    public void SetSkip(bool on, string key, string label, bool visible)
    {
        if (visible) PromptVisible = true;
        if (on) (Key, Label) = (key ?? "", label ?? "");
        if (on != PromptOn) (PromptOn, PromptFrame) = (on, on ? 0 : PromptLeaves);
        HitsChanged();
        Mark();
    }

    public void SetSkipVisible(bool visible)
    {
        PromptVisible = visible;
        HitsChanged();
        Mark();
    }

    public void SetCaption(CinematicPacket.Caption c, string text1, string text2)
    {
        if (c.Duration > 0) captionTimes.Add(Math.Max(1, (int)Math.Ceiling(c.Duration / NoticeClock.FrameMs - 1e-6)));
        captions.Add(new Caption
        {
            Type = c.Type, Text1 = text1 ?? "", Text2 = text2 ?? "", Align = c.Align, OffsetX = c.OffsetX, OffsetY = c.OffsetY, Scale = c.Scale <= 0 ? 1 : c.Scale,
        });
        Mark();
    }

    // ---- time

    /// <summary>Something of it moves.</summary>
    public bool Running
    {
        get
        {
            if (BehindFrame < EndOf(Behind, BehindFrame) || Moves(DirectFrame, DirectStands, DirectGone) || Moves(PictureFrame, SpeakerStands, SpeakerGone) || NameFrame < NameStands || Moves(PromptFrame, PromptStands, PromptGone)) return true;
            if (captionTimes.Count > 0) return true;
            foreach (var c in captions) if (c.Frame != CaptionStands) return true;
            return false;
        }
    }

    static bool Moves(int frame, int stands, int gone) => frame != stands && frame != gone;
    static int EndOf(Ground g, int frame) => g == Ground.Opening && frame > OpeningStands ? OpeningGone : StandsAt(g);

    /// <summary>A frame of the display.</summary>
    public void Step()
    {
        if (!Running) { clock.Rest(now()); return; }
        for (int n = clock.Frames(now()); n > 0; n--) Turn();
    }

    internal void Turn()
    {
        if (BehindFrame < EndOf(Behind, BehindFrame)) { BehindFrame++; Mark(); }
        if (Moves(DirectFrame, DirectStands, DirectGone))
        {
            if (++DirectFrame == DirectGone)
            {
                (Direct, directNext) = (directNext ?? "", null);
                if (Direct.Length > 0) DirectFrame = 0;
            }
            Mark();
        }
        if (Moves(PictureFrame, SpeakerStands, SpeakerGone)) { PictureFrame++; Mark(); }
        if (NameFrame < NameStands) { NameFrame++; Mark(); }
        if (Moves(PromptFrame, PromptStands, PromptGone)) { PromptFrame++; Mark(); }
        bool over = false;
        for (int i = captionTimes.Count - 1; i >= 0; i--)
        {
            if (--captionTimes[i] > 0) continue;
            captionTimes.RemoveAt(i);
            over = true;
        }
        for (int i = captions.Count - 1; i >= 0; i--)
        {
            var c = captions[i];
            if (over) c.Frame = CaptionLeaves;
            else if (c.Frame == CaptionStands) continue;
            else if (++c.Frame == CaptionGone) captions.RemoveAt(i);
            Mark();
        }
    }

    // ---- the mouse: only the prompt takes it

    static readonly object Prompt = new();
    RectD prompt;

    /// <summary>The prompt can be pressed.</summary>
    public bool Asks => PromptOn && PromptVisible;
    /// <summary>What the prompt takes, as wide as its words are; the canvas knows that.</summary>
    public RectD PromptBox
    {
        get => prompt;
        set
        {
            if (Same(prompt, value)) return;
            prompt = value;
            HitsChanged();
        }
    }
    /// <summary>The prompt was pressed.</summary>
    internal Action Skip = static () => { };

    protected override void AddHits(AsGraphics g) { if (Asks) g.drawRect(prompt.X, prompt.Y, prompt.W, prompt.H); }
    public override object At(double x, double y) => Asks && x >= prompt.X && y >= prompt.Y && x < prompt.X + prompt.W && y < prompt.Y + prompt.H ? Prompt : null;
    public override void Press(object hit) { if (hit == Prompt) Skip(); }
    public override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => hit == Prompt ? prompt : default;
}
