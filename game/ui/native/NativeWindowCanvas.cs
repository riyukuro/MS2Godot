using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui;
using Ms2.Ui.Accessibility;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// What the canvases of the natively drawn windows share: one node that owns the window's canvas items (<see cref="DrawLayer"/>),
/// the parts with states and their animations, texts in the movie's own formats, item slots, and when any of it runs. A canvas
/// item is filled again only when the window marks what it shows; nothing runs while nothing changes. The pictures are the
/// player's own movie symbols (<see cref="NativePictures"/>), drawn straight from the atlas pages.
/// </summary>
public abstract partial class NativeWindowCanvas : Node2D, INativeContent
{
    protected const string Up = "export_scroll/upArrow", Down = "export_scroll/downArrow", Thumb = "export_scroll/thumb";
    protected const string SlotOver = "export_slot_over", Efc = "export_dialog_efc", Clock = "export_slot/m_cooldown";
    /// <summary>The frames of a state's animation run at the speed of the window's own movie, also those of the shared symbols in it.</summary>
    protected double Fps { get; }

    /// <summary>A part with states: the animation of its state runs from the state's label to the frame it rests at.</summary>
    protected internal sealed class Part
    {
        public DrawLayer Layer;
        public Action<Part> Draw;
        public string Symbol, State;
        public int Index, First, Rest, Frame;
        public double Time;
        public bool Runs;
        /// <summary>It comes in with its film each time it shows; the others are there at once and play only from state to state.</summary>
        public bool Enters;
        /// <summary>For a button whose press plays to its end (<see cref="PlaysPress"/>), else null.</summary>
        public PressPlay Press;
        /// <summary>Whether the picture <see cref="PlaysOf"/> is such a button's.</summary>
        public bool Plays;
        public string PlaysOf;
        /// <summary>Whose pictures it shows, null for the canvas's own.</summary>
        public NativePictures Of;
    }

    readonly NativeWindowHost shell;
    readonly IDrawn drawn;
    readonly string movie;
    readonly NativeWindowArt art;
    protected readonly TextPainter text;
    internal TextPainter Painter => text;
    readonly List<DrawLayer> layers = new();
    readonly List<Part> running = new();
    readonly Dictionary<PaintStyle, PaintStyle> grown = new();      // the styles at a larger text size option
    readonly Func<HtmlImage, TextNode.ImageBox> box;                // a picture inside a text with markup
    protected internal readonly UiAssets assets;
    protected internal readonly NativePictures pics;
    protected readonly Func<string, Texture2D> image;
    CanvasItemMaterial add;
    int textPercent;
    bool made, closed;
    Action<string> missing;

    /// <summary>The window has been drawn once.</summary>
    protected bool Filled { get; private set; }

    /// <summary><paramref name="missing"/> hears once, after the frame, of a picture the player's UI packs do not have, or of an
    /// exception that ended the drawing (<see cref="Fails"/>); the owner shows the movie's own instead.
    /// <paramref name="host"/> is null for a part of the main display: it lies in a movie's own tree and has no window's stage.</summary>
    protected NativeWindowCanvas(string movie, NativeWindowHost host, IDrawn window, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
    {
        (this.movie, shell, drawn, this.assets, this.art, this.image, this.missing) = (movie, host, window, assets, art, image, missing);
        (pics, text) = (art.Pictures, art.Text);
        Fps = pics.Rate;
        box = im => TextNode.BoxOf(assets, movie, movie, im);
        art.Script ??= GetScript().AsGodotObject();
        art.Opened();
    }

    // ---- what a window's canvas does itself

    /// <summary>Makes the window's layers and parts, in the order they are drawn.</summary>
    protected abstract void Make();
    /// <summary>Draws again what the window marked.</summary>
    protected abstract void Fill();
    /// <summary>An effect of the window's own runs.</summary>
    protected virtual bool Moves => false;
    protected virtual void Move(double delta) { }
    /// <summary>Draws one of the shown slots, and what it shows (<see cref="DrawSlotLook"/>).</summary>
    protected virtual void DrawSlot(int shown) { }
    protected virtual BagSlotLook ShownLook(int shown) => null;
    /// <summary>Slots were drawn: asks for the icons of the rows beside the page (<see cref="Near"/>), which a scroll shows next.</summary>
    protected virtual void AskNear() { }
    /// <summary>The light over the slot under the mouse.</summary>
    protected virtual string SlotLight => SlotOver;
    /// <summary>What an object of the host's display tree shows beside the window and the dragged item.</summary>
    protected virtual Node2D OwnContentOf(AsDisplayObject o) => null;
    /// <summary>The slot whose item is dragged, as it looks.</summary>
    protected virtual BagSlotLook DraggedLook => null;

    // ---- life

    public override void _EnterTree()
    {
        if (made) return;
        made = true;
        if (WaitsForPictures && art.Entered()) { Hold(); return; }
        try { Start(); }
        catch (Exception e) { Fails(e); }
    }

    /// <summary>What shows may come a few frames late when its atlases are only read now: better than one long frame. Not where the
    /// picture under it must not be seen in between.</summary>
    protected virtual bool WaitsForPictures => true;

    const long LongestWait = 3000;      // ms; a disk this slow stops the frame after all
    long heldSince = -1;

    /// <summary>It is not drawn yet: its pictures are still being read (the checks).</summary>
    internal bool Waits => heldSince >= 0;

    /// <summary>Nothing is drawn, and the notice's frames wait, until the readers are done.</summary>
    void Hold()
    {
        heldSince = System.Environment.TickCount64;
        if (drawn is NativeHudPart part) part.PicturesComing = true;
        Modulate = Colors.Transparent;      // of what it drew when it showed last
        SetProcess(true);
    }

    void EndHold()
    {
        if (heldSince < 0) return;
        heldSince = -1;
        if (drawn is NativeHudPart part) part.PicturesComing = false;
        Modulate = Colors.White;
    }

    /// <summary>Whether it still waits. The first drawing comes with the end of the first wait.</summary>
    bool Held()
    {
        if (heldSince < 0) return false;
        if (art.Coming && System.Environment.TickCount64 - heldSince < LongestWait) return true;
        EndHold();
        if (!Filled) Start();
        return false;
    }

    void Start()
    {
        add = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        Make();
        drawn.Changed = Wake;
        SetNotifyTransform(true);
        Follow();
        drawn.MarkAll();
        Flush();
        Filled = true;
        art.Drawn();
        TellMissing();
    }

    /// <summary>Exceptions end the drawing, not the frame's other work: the canvas hides and never runs again, the log has one
    /// error, and the owner hears of it like of a missing picture.</summary>
    void Fails(Exception e)
    {
        GD.PushError($"{movie}: its native drawing ends: {e}");
        Filled = false;
        if (drawn.Changed == Wake) drawn.Changed = null;
        EndHold();
        art.EndReads();
        SetProcess(false);
        Visible = false;
        Tell(e.Message);
    }

    /// <summary>What the window's pictures lack, null for nothing.</summary>
    protected virtual string Lacks => pics.Broken;

    /// <summary>A picture the data lacks was found only when it was drawn: the owner hears of it once, after this frame's work.</summary>
    void TellMissing()
    {
        if (Lacks is { } what) Tell(what);
    }

    void Tell(string what)
    {
        if (missing is not { } tell) return;
        missing = null;
        Callable.From(() => tell(what)).CallDeferred();
    }

    /// <summary>The screen pixels per unit under which the letters are made larger, up to the most the text size option gives, so
    /// that a window drawn smaller than its own size stays readable; 0: they shrink with the window.</summary>
    protected virtual float LeastUnit => 0;
    /// <summary>How much larger than their own size the letters are to be, in percent; an option or a small window asks for it.</summary>
    internal int TextPercent => textPercent;
    /// <summary>The canvas is drawn at another size: its letters are <paramref name="by"/> times larger for <see cref="LeastUnit"/>.</summary>
    protected virtual void LettersGrown(float by) { }

    bool Follow()
    {
        bool changed = text.Follow(this);
        int percent = Settings.TextSize;
        if (LeastUnit > 0)
        {
            int least = Math.Clamp((int)Math.Ceiling(100 * LeastUnit / text.Unit), 100, TextSizePolicy.MaxPercent);
            LettersGrown(least / 100f);
            percent = Math.Max(percent, least);
        }
        if (percent == textPercent) return changed;
        textPercent = percent;
        grown.Clear();
        return true;
    }

    public override void _Notification(int what)
    {
        // drawn again by the engine: also when the screen pixels per unit change without the canvas moving
        if (what == NotificationTransformChanged || what == NotificationDraw) { if (Filled && Follow()) DrawAgain(); }
        else if (what == NotificationVisibilityChanged)
        {
            if (!Filled) return;
            if (!IsVisibleInTree()) { EndHold(); art.Hidden(); return; }
            art.Shown();
            if (WaitsForPictures && heldSince < 0 && art.Coming) Hold();
            Wake();
        }
        else if (what == NotificationPredelete) Free_();
    }

    void Free_()
    {
        if (drawn != null && drawn.Changed == Wake) drawn.Changed = null;
        if (drawn != null && heldSince >= 0 && drawn is NativeHudPart part) part.PicturesComing = false;
        heldSince = -1;
        if (!closed) art?.Closed();
        closed = true;
        foreach (var f in fields) f.Free();
        fields.Clear();
        foreach (var l in layers) l.Free();
        layers.Clear();
        running.Clear();
        add?.Dispose();
        add = null;
        Freed();
    }

    /// <summary>The canvas is freed, and its layers with it.</summary>
    protected virtual void Freed() { }

    protected void Wake() { if (!LetGo) SetProcess(true); }

    /// <summary>The window's dialog was released: nothing of the canvas is on screen any more, and its nodes are freed over the next frames,
    /// in any order. It hears of no change and draws nothing until its own turn comes: the window may already have another canvas.</summary>
    internal bool LetGo { get; private set; }

    internal void Retire()
    {
        LetGo = true;
        Filled = false;
        EndHold();
        if (drawn.Changed == Wake) drawn.Changed = null;
        SetProcess(false);
    }

    /// <summary>The canvas does not run while nothing changes, so the view tells it.</summary>
    public virtual void TextChanged()
    {
        if (!Filled) return;
        grown.Clear();
        Follow();
        DrawAgain();
    }

    /// <summary>All of it, the lines of text entry too: they draw themselves and look at no mark.</summary>
    void DrawAgain()
    {
        foreach (var f in fields) f.Again();
        drawn.MarkAll();
    }

    public override void _Process(double delta)
    {
        try { Run(delta); }
        catch (Exception e) { Fails(e); }
    }

    void Run(double delta)
    {
        if (Held()) return;
        if (Hosted) shell.Advance(delta);
        if (IsVisibleInTree())
        {
            Flush();
            Animate(delta);
            LookForLatePictures(delta);
            LookForReadIcons();
            LookForLooseIcons();
            TellMissing();
        }
        // a hidden window's animations wait: being shown wakes it. What drawing itself found out (how high a text is) is drawn in the next frame
        if (!Hosted && (!IsVisibleInTree() || !drawn.Dirty && (late | soon) == 0 && looseWaits.Count == 0 && running.Count == 0 && glowFrame < 0 && !Moves)) SetProcess(false);
    }

    bool Hosted => shell != null && shell.Running && (!shell.Idles || IsVisibleInTree());

    void Flush()
    {
        if (!drawn.Dirty) return;
        shell?.DrawnAnew();
        slotsDrawn = false;
        try { Fill(); }
        finally { TextPainter.End(); }
        if (slotsDrawn) AskNear();
    }

    // ---- canvas items

    /// <summary>The layer that the layers made from now on lie in, where they name none: for a window whose one part moves as a whole while the rest stays.</summary>
    protected DrawLayer Inside { get; set; }

    /// <summary>A layer over the ones made before it. One <paramref name="inside"/> another moves, fades and is cut with that.</summary>
    protected internal DrawLayer NewLayer(bool additive = false, DrawLayer inside = null)
    {
        var l = new DrawLayer((inside ?? Inside)?.Id ?? GetCanvasItem(), layers.Count, additive ? add : null);
        layers.Add(l);
        return l;
    }

    /// <summary>A layer that moves, shows and fades with <paramref name="under"/>.</summary>
    protected internal DrawLayer NewLayer(DrawLayer under, bool additive = false)
    {
        var l = new DrawLayer(under.Id, layers.Count, additive ? add : null);
        layers.Add(l);
        return l;
    }

    const int PulseFrames = 80;
    /// <summary>The light round the box that has the keys, from its first frame when the box gets them. The renderer plays its frames,
    /// nothing is drawn again for them: what is drawn into the same layers later shows with the last frame only.</summary>
    protected void DrawPulse(DrawLayer l, DrawLayer add, string symbol, Transform2D place, Vector2 at) => DrawPulse(l, add, symbol, place, at, pics.State(symbol, "focused").End);
    /// <summary>The same for a light that another frame of the symbol has as a clip.</summary>
    protected void DrawPulse(DrawLayer l, DrawLayer add, string symbol, Transform2D place, Vector2 at, int frame)
    {
        double since = l.PulseSince(symbol, place, at);
        for (int f = 0; f < PulseFrames; f++)
        {
            var pic = pics.Get(symbol, frame, place, f);
            RenderingServer.CanvasItemAddAnimationSlice(l.Id, PulseFrames / Fps, f / Fps, (f + 1) / Fps, since);
            pic.Draw(l.Id, at, Colors.White);
            if (!pic.HasAdd) continue;
            RenderingServer.CanvasItemAddAnimationSlice(add.Id, PulseFrames / Fps, f / Fps, (f + 1) / Fps, since);
            pic.Draw(add.Id, at, Colors.White, true);
        }
    }

    readonly List<NativeFieldView> fields = new();
    /// <summary>A line of text entry that shows, moves and is cut with <paramref name="inside"/>, a layer of its own.</summary>
    protected NativeFieldView NewField(DrawLayer inside, NativeTextField field)
    {
        var f = new NativeFieldView(this, inside.Id, 0, text, field);
        fields.Add(f);
        return f;
    }

    protected internal Part NewPart(string symbol, int index, Action<Part> draw, DrawLayer layer = null) => new() { Layer = layer ?? NewLayer(), Symbol = symbol, Index = index, Draw = draw };

    // ---- states

    /// <summary>Shows a part in a state: the state's animation from its start when the state is new (from its end when the window
    /// is filled the first time), and the part drawn again in any case. A button whose press plays to its end does so.</summary>
    protected internal void Show(Part p, string state)
    {
        if (p.PlaysOf != p.Symbol) (p.PlaysOf, p.Plays, p.Press) = (p.Symbol, PlaysPress(p), null);     // a row's picture changes with what it shows
        if (p.Plays) ShowPress(p, state); else Begin(p, state);
    }

    const int UsualFilm = 10;       // frames of a button's state

    /// <summary>A button (none that stays chosen) whose picture lets "down" run on into "release", or has a long "down" and no "release".</summary>
    bool PlaysPress(Part p)
    {
        var from = p.Of ?? pics;
        var labels = from.Timeline(p.Symbol).Labels;
        if (!labels.ContainsKey("down")) return false;
        foreach (string label in labels.Keys) if (label.StartsWith("selected_", StringComparison.Ordinal)) return false;
        var down = from.State(p.Symbol, "down");
        return labels.ContainsKey("release") ? down.End + 1 == from.State(p.Symbol, "release").First : down.End - down.First >= UsualFilm;
    }

    /// <summary>The state itself, without a press that still plays.</summary>
    /// <param name="through">The state whose animation it runs on into, null for none.</param>
    protected void Begin(Part p, string state, string through = null)
    {
        if (p.State != state)
        {
            bool first = !p.Enters && (p.State == null || !Filled);
            p.State = state;
            (p.First, p.Rest) = (p.Of ?? pics).State(p.Symbol, state);
            if (through != null) p.Rest = (p.Of ?? pics).State(p.Symbol, through).End;
            p.Frame = first ? p.Rest : p.First;
            p.Time = 0;
            if (p.Frame < p.Rest && !p.Runs) { p.Runs = true; running.Add(p); }
        }
        p.Layer.Clear();
        DrawPart(p);
    }

    void ShowPress(Part p, string state)
    {
        p.Press ??= new PressPlay();
        if (p.Press.Ask(state, p.Runs && p.State == "down") is not { } next) { Begin(p, p.State ?? state); return; }
        if (next == "down" && p.State == "down") p.State = "";   // pressed again while it plays: from its start
        Begin(p, next, next == "down" && (p.Of ?? pics).Timeline(p.Symbol).Labels.ContainsKey("release") ? "release" : null);
    }

    protected internal static void Hide(Part p) { p.Layer.Clear(); p.State = null; p.Rest = p.Frame; p.Press = null; }

    void Animate(double delta)
    {
        bool drew = false;
        for (int i = running.Count - 1; i >= 0; i--)
        {
            var p = running[i];
            p.Time += delta;
            int f = Math.Min(p.Rest, p.First + (int)(p.Time * Fps));
            if (f != p.Frame && p.State != null) { p.Frame = f; p.Layer.Clear(); DrawPart(p); drew = true; }
            if (f < p.Rest && p.State != null) continue;
            p.Runs = false;
            running.RemoveAt(i);
            if (p.State != null && p.Press?.Ended() is { } next) { Begin(p, next); drew = true; }
        }
        if (glowFrame >= 0)
        {
            glowTime += delta;
            int last = pics.Timeline(SlotLight).Frames - 1, f = Math.Min(last, (int)(glowTime * Fps));
            if (f != glowFrame) DrawGlow(f);
            if (f >= last) glowFrame = -1;   // it stays as it is
        }
        Move(delta);
        if (drew) TextPainter.End();
    }

    void DrawPart(Part p) { drawing = p; p.Draw(p); drawing = null; }
    Part drawing;       // the one that is being drawn

    // ---- where a label too long for its button stands

    /// <summary>Whether <paramref name="t"/> is the label of the button, tab or row that is being drawn, and one that begins where its full
    /// size does when it is made smaller to fit. That is so for every kind with a one-line field but the headings of lists; where the field
    /// breaks lines the movie makes them small enough to fill it, and the one larger line drawn here goes halfway down (measured in every
    /// movie, tools/As3Run labels). The journal cuts a quest's name, so ours goes halfway down, beside its box. At a larger text size all go halfway down.</summary>
    protected bool StaysAtTop(PictureText t) =>
        drawing != null && t.Name == LabelField && !t.Style.Wrap && !LargeText && !Halfway.Contains(drawing.Symbol);
    const string LabelField = "textField";
    static readonly HashSet<string> Halfway = new(StringComparer.OrdinalIgnoreCase)
    {
        "export_renderer_category", "export_renderer_category_low", "export_renderer_category_symbol",
        "UIShopDialog_renderer_category_symbol", "UIShopDialog_renderer_gacha_category_symbol", "UITradeDialogEx_btn_262TypeB",
        Ms2.Ui.Hud.QuestWindowState.QuestRow,
    };

    /// <summary>Whether <paramref name="t"/> is the label of the button that is being drawn and breaks lines: a smaller line goes halfway down.</summary>
    bool BreaksLines(PictureText t) => drawing != null && t.Name == LabelField && t.Style.Wrap;

    // ---- pictures and texts

    /// <summary><paramref name="add"/>: the pieces that are added to what is under them, for a layer that adds; else the others.</summary>
    protected internal static void DrawPicture(DrawLayer l, NativePicture p, Vector2 at, bool add = false) => p.Draw(l.Id, at, Colors.White, add);

    /// <summary>A text of a picture's field, in the field's own format; the size grows with the text size option as in the movies.
    /// A caption too wide for its field in some languages, of which the movie loses words, is drawn smaller; typed text and what
    /// still has no room is cut at the field. <paramref name="whole"/>: a number whose field the movie sizes to it.
    /// <paramref name="middle"/>: halfway down its field. <paramref name="full"/>: a line the movie lets run out of its field, which is
    /// only cut. Gives the width the line takes, 0 for a text of more lines.</summary>
    protected internal float DrawText(DrawLayer l, PictureText t, string s, Vector2 at, Color? color = null, bool whole = false, bool middle = false, bool full = false)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        var style = StyleOf(t);
        if (!whole && !style.Input)
        {
            if (s.Contains('\n')) { DrawRich(l, t, Plain(s), at, color, middle, shrinks: true); return 0; }
            if (!full && DrawnWidth(t, s) > TextPainter.TextRect(t.Rect, t.Scale).Size.X + 0.01f)
            {
                var (block, size) = LaidOut(style, Plain(s), t.Rect.Size.X / t.Scale.X, t.Rect.Size / t.Scale - new Vector2(4, 4), true);
                // one smaller line stays in the middle of the one it would have been, a button's label at its top
                DrawBlock(l, t, style, block, size, at, color, middle || block.Count > 1 || BreaksLines(t) ? null : StaysAtTop(t) ? 0 : (1 - size) / 2 * block.Height);
                return block.Count > 1 ? 0 : block.Width * size * t.Scale.X;
            }
        }
        if (middle) t = Middle(t);
        if (full && style.Grown > 1)
        {
            // the painter makes a line the text size option grew smaller again towards the top of its field: it stays in the middle of the one it would have been
            float smaller = TextPainter.Shrink(style, text.WholeWidth(style, s, t.Scale.Y), t.Rect, t.Scale);
            if (smaller < 1) t = t with { Rect = new Rect2(t.Rect.Position + new Vector2(0, (1 - smaller) / 2 * assets.LineRatios(style.FontClass).Height * style.Size * t.Scale.Y), t.Rect.Size) };
        }
        var field = new Rect2(t.Rect.Position + at, t.Rect.Size);
        var item = whole || text.Fits(style, s, field, t.Scale) ? l.Id : l.Cut(TextPainter.TextRect(field, t.Scale));
        text.Draw(item, style, s, field, t.Start, t.Scale, color ?? style.Color, l.Pages);
        float drawn = DrawnWidth(t, s);
        return whole ? drawn : Math.Min(drawn, TextPainter.TextRect(field, t.Scale).Size.X);
    }

    /// <summary>A text without markup, for the calls that read markup.</summary>
    protected internal static string Plain(string s) => (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;");

    /// <summary><see cref="DrawText"/> for a field that breaks long lines: the words that find no room go to the next line, and only
    /// the lines the field has the height for show. <paramref name="whole"/>: a text the text size option made too high for its field
    /// is drawn smaller instead of losing lines.</summary>
    protected void DrawWrapped(DrawLayer l, PictureText t, string s, Vector2 at, bool whole = false)
    {
        var style = StyleOf(t);
        if (!style.Wrap || t.Scale != Vector2.One || string.IsNullOrEmpty(s) || text.WholeWidth(style, s) <= t.Rect.Size.X - 4) { DrawText(l, t, s, at); return; }
        var block = text.Rich(style, Plain(s), t.Rect.Size.X, static _ => default);
        if (whole && LargeText && block.Height > t.Rect.Size.Y - 4) { DrawRich(l, t, Plain(s), at, shrinks: true); return; }
        var field = new Rect2(t.Rect.Position + at, t.Rect.Size);
        text.Draw(l.Id, style, block, field, t.Start, style.Color, l.Pages, rows: Math.Max(1, block.WholeLines(TextPainter.TextRect(field, t.Scale).Size.Y)));
    }

    /// <summary><see cref="DrawWrapped"/> for a sentence of which all has to show. At the movie's size it stands as there. One the text
    /// size option made too long is given smaller letters and broken anew until its field holds it, so that its lines keep the field's
    /// whole width; <paramref name="middle"/>: halfway down the field;
    /// <paramref name="more"/>: the free room above and below the field, for more lines than it has.</summary>
    protected void DrawWhole(DrawLayer l, PictureText t, string s, Vector2 at, bool middle = false, float more = 0)
    {
        var free = more > 0 ? t with { Rect = t.Rect.GrowIndividual(0, more, 0, more) } : t;
        var style = StyleOf(free);          // the room there is decides how large the letters may be
        var room = t.Rect.Size / t.Scale - new Vector2(4, 4);
        float grown = style.Grown;
        var block = grown <= 1 || string.IsNullOrEmpty(s) ? null : text.Rich(style, Plain(s), t.Rect.Size.X / t.Scale.X, box);
        if (block == null || block.Height <= room.Y && block.Width <= room.X) { DrawWrapped(l, t, s, at); return; }
        if (more > 0) (t, middle, room.Y) = (free, true, room.Y + 2 * more / t.Scale.Y);
        while (grown > LeastGrown && (block.Height > room.Y || block.Width > room.X))
        {
            grown = Math.Max(LeastGrown, grown - .05f);
            style = style.Sized(grown);
            block = text.Rich(style, Plain(s), t.Rect.Size.X / t.Scale.X, box);
        }
        DrawBlock(l, t, style, block, SizeOf(style, block, room, true), at, null, middle && (block.Count > 1 || more > 0) ? null : 0);
    }
    /// <summary>The smallest letters a sentence is broken anew for, as a share of the movie's.</summary>
    const float LeastGrown = .7f;

    /// <summary>The height of a text whose lines break in its field.</summary>
    protected float WrappedHeight(PictureText t, string s) => text.Rich(StyleOf(t), Plain(s), t.Rect.Size.X, static _ => default).Height;

    /// <summary><see cref="DrawText"/>, the letters made smaller when the text is wider than <paramref name="room"/>, but not smaller
    /// than the movies make them (then it is cut at its field); <paramref name="middle"/>: halfway down its field, where a smaller label
    /// of a button that breaks lines always goes;
    /// <paramref name="most"/>: the largest share of its size.</summary>
    protected internal void DrawTextWithin(DrawLayer l, PictureText t, string s, Vector2 at, float room, Color? color = null, bool middle = false, float most = 1)
    {
        var style = StyleOf(t);
        float width = string.IsNullOrEmpty(s) ? 0 : text.WholeWidth(style, s, t.Scale.Y), size = Math.Min(most, Smaller(style, width, room, t.Scale.Y));
        if (size == 1) { DrawText(l, middle ? Middle(t) : t, s, at, color); return; }
        middle |= BreaksLines(t);
        var field = new Rect2(t.Rect.Position + at, t.Rect.Size);
        var item = width * size <= room + .1f ? l.Id : l.Cut(TextPainter.TextRect(field, t.Scale));
        if (t.Scale == Vector2.One)
        {
            // the line is laid out at its own size and made smaller as a whole, as the movie's text is
            var block = text.Rich(style, Plain(s), OneLine, static _ => default);
            float lower = middle ? Math.Max(0, (t.Rect.Size.Y - 4 - MathF.Floor(block.Height * size * 20 + 1e-4f) / 20) / 2) : 0;
            text.Draw(item, style, block, field, t.Start, color ?? style.Color, l.Pages, null, size, lower);
            return;
        }
        if (middle) t = Middle(t, size);
        text.Draw(item, style.Sized(style.Grown * size), s, new Rect2(t.Rect.Position + at, t.Rect.Size), t.Start, t.Scale, color ?? style.Color, l.Pages);
    }

    /// <summary>One line at its own place. Wider than <paramref name="room"/> it is made smaller: halfway down its field, a button's label
    /// at its top (<see cref="StaysAtTop"/>).</summary>
    protected void DrawFitted(DrawLayer l, PictureText t, string s, Vector2 at, float room) =>
        DrawTextWithin(l, t, s, at, room, middle: !StaysAtTop(t) && TextWidth(t, s) > room);
    protected void DrawFitted(DrawLayer l, PictureText t, string s, Vector2 at) => DrawFitted(l, t, s, at, t.Rect.Size.X - 4);

    /// <summary>A line that is wider than <paramref name="room"/> ends in dots; <paramref name="least"/>: how small its letters may become
    /// before that, as a share of their size.</summary>
    protected string Shortened(PictureText t, string s, float room, float least = 1)
    {
        const string Cut = "...";
        room /= least;
        if (string.IsNullOrEmpty(s) || TextWidth(t, s) <= room) return s;
        for (int length = s.Length - 1; length > 0; length--)
        {
            if (char.IsHighSurrogate(s[length - 1])) continue;
            string cut = string.Concat(s.AsSpan(0, length), Cut);
            if (TextWidth(t, cut) <= room) return cut;
        }
        return Cut;
    }

    /// <summary>The hint of an empty search field with <paramref name="room"/> for it (<see cref="SearchHint"/>).</summary>
    protected string SearchHintIn(PaintStyle style, string sentence, float room, float scale = 1) =>
        SearchHint.For(sentence, string.IsNullOrEmpty(sentence) ? 0 : text.WholeWidth(style, sentence, scale), room);

    /// <summary>How much smaller a line <paramref name="width"/> wide is drawn to fit <paramref name="room"/>, 1 when it does; a line is
    /// not made lower than six pixels (<see cref="AsTextField.TextAutoSizeScale"/>, "shrink").</summary>
    static float Smaller(PaintStyle style, float width, float room, float scale)
    {
        double high = TextMeasure.LineHeight(style.FontClass, style.Size, 0) * scale;
        return (float)AsTextField.TextAutoSizeScale("shrink", width, 0, room, 0, high);
    }

    /// <summary>The width the movies' own layout reads for a text of a field that makes it smaller to fit
    /// <paramref name="room"/> (the field's textWidth), which does not depend on the screen or the text size: for a place that goes
    /// by a text's end.</summary>
    protected static double LaidOut(PictureText t, string s, double room = double.PositiveInfinity)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        double w = TextMeasure.Width(t.Style.FontClass, t.Style.Size, s);
        float size = Smaller(t.Style, (float)w, (float)room, 1);
        return size == 1 ? w : Math.Floor(w * size * 20) / 20;
    }

    const float OneLine = 1e5f;

    /// <summary>The field moved so that its one line, drawn <paramref name="size"/> times as large, stands halfway down it
    /// (TextFieldEx.setVerticalAlign "center").</summary>
    protected PictureText Middle(PictureText t, float size = 1)
    {
        var style = StyleOf(t);
        float room = TextPainter.TextRect(t.Rect, t.Scale).Size.Y - assets.LineRatios(style.FontClass).Height * style.Size * size * t.Scale.Y;
        return room <= 0 ? t : t with { Rect = new Rect2(t.Rect.Position + new Vector2(0, room / 2), t.Rect.Size) };
    }

    /// <summary>An html text with its pictures laid out in the format of a picture's field, in a room of <paramref name="width"/> (null: its
    /// lines are not broken).</summary>
    protected RichText LayOut(PictureText t, string html, float? width = null) => text.Rich(StyleOf(t), html, width ?? OneLine, Inline);

    /// <summary>Draws a laid out text (<see cref="LayOut"/>) in <paramref name="field"/>.</summary>
    protected void DrawText(DrawLayer l, PictureText t, RichText block, Rect2 field)
    {
        var style = StyleOf(t);
        text.Draw(l.Id, style, block, field, t.Start, style.Color, l.Pages);
    }

    /// <summary>The field moved so that its one line stands halfway down the height from <paramref name="top"/> on, that of what it
    /// labels, at any text size.</summary>
    protected internal PictureText Beside(PictureText t, double top, double height)
    {
        var style = StyleOf(t);
        float line = assets.LineRatios(style.FontClass).Height * style.Size * t.Scale.Y, rim = TextPainter.TextRect(t.Rect, t.Scale).Position.Y - t.Rect.Position.Y;
        return t with { Rect = new Rect2(new Vector2(t.Rect.Position.X, (float)(top + height / 2) - line / 2 - rim), t.Rect.Size) };
    }

    /// <summary>A text with markup laid out in a field as wide as the picture's, for its height and its links; it is drawn with
    /// <see cref="DrawBlock"/>.</summary>
    protected internal RichText BlockOf(PictureText t, string html) => text.Rich(StyleOf(t), html, t.Rect.Size.X, Inline);
    Func<HtmlImage, TextNode.ImageBox> Inline => inline ??= im => TextNode.BoxOf(assets, pics.MovieOf(im.Src), movie, im);
    Func<HtmlImage, TextNode.ImageBox> inline;

    /// <param name="top">Where the layer's top is on the screen, for the rows its underlines take.</param>
    /// <param name="size">How much of its size the text is drawn at, in the middle of the height it would have.</param>
    protected internal void DrawBlock(DrawLayer l, PictureText t, RichText block, Vector2 at, float top = 0, float size = 1)
    {
        var style = StyleOf(t);
        text.Draw(l.Id, style, block, new Rect2(t.Rect.Position + at, t.Rect.Size), t.Start, style.Color, l.Pages, null, size, (1 - size) / 2 * block.Height, top: top);
    }

    /// <summary>The line under a link of a text that <see cref="DrawBlock(DrawLayer, PictureText, RichText, Vector2, float, float)"/> drew.</summary>
    protected void DrawUnderline(DrawLayer l, PictureText t, RichText block, Ms2.Ui.Hud.LinkSpan link, Vector2 at, float top)
    {
        var style = StyleOf(t);
        text.Underline(l.Id, style, block, link, new Rect2(t.Rect.Position + at, t.Rect.Size), t.Start, style.Color, l.Pages, top);
    }

    /// <summary>A text with markup as a picture's field lays it out at the text size of now. <paramref name="image"/> gives an IMG tag's picture.</summary>
    protected RichText Laid(PictureText t, string html, Func<HtmlImage, TextNode.ImageBox> image) => text.Rich(StyleOf(t), html, t.Rect.Size.X, image);

    /// <summary>A laid out text in its field, made smaller as a whole when it is wider or higher than that.
    /// <paramref name="align"/>: where its lines stand, null for the field's own.</summary>
    protected void DrawLaid(DrawLayer l, PictureText t, RichText block, Vector2 at, bool shrink = false, HorizontalAlignment? align = null)
    {
        var style = StyleOf(t);
        var room = TextPainter.TextRect(t.Rect, Vector2.One).Size;
        float size = shrink && block.Width > 0 ? Math.Min(1, Math.Min(room.X / block.Width, room.Y / block.Height)) : 1;
        text.Draw(l.Id, style, block, new Rect2(t.Rect.Position + at, t.Rect.Size), t.Start, style.Color, l.Pages, align, size);
    }

    /// <summary>Where some chars of a laid out text stand in one of its lines (<see cref="TextPainter.SpanOf"/>).</summary>
    protected Vector3? SpanOf(PictureText t, RichText block, int line, int first, int end, HorizontalAlignment? align = null, float lower = 0)
        => text.SpanOf(StyleOf(t), block, line, first, end, t.Rect, align, lower);

    /// <summary>The width the movie's field says its text has, for what the movie places behind a text. It is measured finer than
    /// the drawn glyphs' pixels (<see cref="TextWidth"/>), up to half a pixel apart from them.</summary>
    protected internal double FieldWidth(PictureText t, string s)
    {
        var style = StyleOf(t);
        return TextMeasure.Width(style.FontClass, style.Size * t.Scale.Y, s);
    }

    /// <summary>The width a movie reads of a text in such a field, which it sizes boxes by. It is measured apart from how the
    /// letters are drawn at the size of now (<see cref="TextWidth"/>), so it is a little more or less.</summary>
    protected double MovieWidth(PictureText t, string s)
    {
        var style = StyleOf(t);
        return Ms2.Avm2.Flash.TextMeasure.Width(style.FontClass, style.Size * t.Scale.Y, s);
    }

    /// <summary>A slot whose item takes no part of its own (the second slot of an item worn in two) keeps its colours at this
    /// brightness; measured against the original window.</summary>
    const float DarkLevel = 0.35f;

    /// <summary>Whether a layer shows its pictures darkened.</summary>
    protected static void SetDark(DrawLayer l, bool dark) =>
        RenderingServer.CanvasItemSetModulate(l.Id, dark ? new Color(DarkLevel, DarkLevel, DarkLevel) : Colors.White);

    /// <summary>The text size option asks for larger texts than the movie's.</summary>
    protected bool LargeText => textPercent > TextSizePolicy.DefaultPercent;

    /// <summary>A text with markup, and the pictures it names, in a picture's field. A line the text size option made too large
    /// for its field is drawn smaller again, and what still has no room is cut at the field. <paramref name="middle"/>: halfway
    /// down the field. <paramref name="shrinks"/>: the movie's field makes any text smaller until it fits
    /// (TextFieldEx.setTextAutoSize "shrink"). <paramref name="freely"/>: such a text breaks where its letters stay largest.
    /// <paramref name="bottom"/>: its last line stands on the field's lower edge.</summary>
    protected internal void DrawRich(DrawLayer l, PictureText t, string html, Vector2 at, Color? color = null, bool middle = false, bool shrinks = false, bool freely = false, bool bottom = false)
    {
        if (string.IsNullOrEmpty(html)) return;
        var (block, size) = LaidOut(t, html, shrinks, freely);
        middle |= size < 1 && block.Count == 1 && BreaksLines(t);       // one line because its broken lines would be smaller
        DrawBlock(l, t, StyleOf(t), block, size, at, color, middle ? null : bottom ? Math.Max(0, t.Rect.Size.Y / t.Scale.Y - 4 - block.Height * size) : 0);
    }

    /// <summary>A text with markup as <see cref="DrawRich"/> draws it: its lines in the field's own units, and how much smaller they are drawn.</summary>
    protected (RichText Block, float Size) LaidOut(PictureText t, string html, bool shrinks, bool freely)
    {
        var style = StyleOf(t);
        // the block is laid out in the field's own units
        var own = t.Rect.Size / t.Scale;
        var (block, size) = LaidOut(style, html, own.X, own - new Vector2(4, 4), shrinks);
        // the block can already be the one line LaidOut falls back to: a wider break is still tried then
        for (float wide = own.X * 1.1f; freely && size < 1 && wide <= 8 * own.X; wide *= 1.1f)
        {
            var fewer = text.Rich(style, html, wide, box);
            float larger = SizeOf(style, fewer, own - new Vector2(4, 4), true);
            if (larger > size) (block, size) = (fewer, larger);
            if (fewer.Count == 1) break;
        }
        return (block, size);
    }

    /// <summary>How large the letters of a text are that <see cref="DrawRich"/> makes smaller until it fits, as a share of the movie's.</summary>
    protected internal float LettersOf(PictureText t, string html, bool freely = false) =>
        string.IsNullOrEmpty(html) ? 1 : LaidOut(t, html, true, freely).Size * StyleOf(t).Grown;

    /// <summary>Whether a field drawing this text as the movie does would leave out rows it has no height for.</summary>
    protected bool LosesRows(PictureText t, string html)
    {
        var (block, size) = LaidOut(t, html, false, false);
        return block.WholeLines((t.Rect.Size.Y / t.Scale.Y - 4) / size) < block.Count;
    }

    /// <summary>Letters lower than this, in units of the stage, are less than ten pixels on a screen of 720 lines.</summary>
    protected const float LeastLetter = 15;

    /// <summary>Whether a field that makes this text smaller until it fits ends with letters nobody can read.</summary>
    protected bool TooSmall(PictureText t, string html) => LaidOut(t, html, true, false).Size * StyleOf(t).Size * t.Scale.Y < LeastLetter;

    /// <summary>A line through each line of a text that <see cref="DrawRich"/> draws halfway down its field, from the left.</summary>
    protected void DrawStrikes(DrawLayer l, PictureText t, string html, Func<double, NativePicture> strike)
    {
        if (string.IsNullOrEmpty(html)) return;
        var own = t.Rect.Size / t.Scale;
        var (block, size) = LaidOut(StyleOf(t), html, own.X, own - new Vector2(4, 4), true);
        float top = Math.Max(0, (own.Y - 4 - block.Height * size) / 2);
        foreach (var line in block.Lines)
            if (line.Width > 0)
                DrawPicture(l, strike(Math.Round(line.Width * size) + 4), new Vector2(t.Rect.Position.X, MathF.Round(t.Rect.Position.Y + 2 + top + (line.Top + line.Height / 2) * size)));
    }

    /// <summary>A text that comes and goes with the frames of the clip it is in. The renderer plays them: nothing is drawn again.</summary>
    protected internal void DrawPulsing(DrawLayer l, PictureText t, string html, NativeSweep clip)
    {
        const int Every = 4;          // a step lasts a fifteenth of a second
        var frames = clip.Parts.Count > 0 ? clip.Parts[0].Frames : [];
        if (string.IsNullOrEmpty(html)) return;
        if (!System.Array.Exists(frames, static f => f.Mul.A < 1)) { DrawRich(l, t, html, Vector2.Zero, shrinks: true); return; }
        double all = frames.Length / clip.Fps;
        for (int f = 0; f < frames.Length; f += Every)
        {
            RenderingServer.CanvasItemAddAnimationSlice(l.Id, all, f / clip.Fps, Math.Min(all, (f + Every) / clip.Fps));
            text.Fade = frames[Math.Min(f + Every / 2, frames.Length - 1)].Mul.A;
            DrawRich(l, t, html, Vector2.Zero, shrinks: true);
        }
        text.Fade = 1;
    }

    /// <summary>A field with <paramref name="by"/> more below, where a line at a larger text size keeps its descenders.</summary>
    protected static PictureText Taller(PictureText t, float by) => t with { Rect = t.Rect with { Size = t.Rect.Size + new Vector2(0, by) } };

    /// <summary>A text whose long lines go on in the next one, whatever the layout calls the field. At a larger text size it grows
    /// only as far as the field has the height for all its lines.</summary>
    protected internal void DrawAllLines(DrawLayer l, PictureText t, string s, Vector2 at, bool marked = false, bool centred = false)
    {
        if (string.IsNullOrEmpty(s)) return;
        var (style, block) = AllLines(t, marked ? s : Plain(s));
        var own = t.Rect.Size / t.Scale;
        DrawBlock(l, t, style, block, 1, centred ? at + new Vector2(0, MathF.Max(0, own.Y - block.Height) / 2) * t.Scale : at, null, 0);
    }

    /// <summary>A text with markup laid out as <see cref="DrawAllLines"/> draws it.</summary>
    protected (PaintStyle Style, RichText Block) AllLines(PictureText t, string html)
    {
        var style = StyleOf(t with { Style = t.Style.Wrapped() });
        var own = t.Rect.Size / t.Scale;
        var block = text.Rich(style, html, own.X, static _ => default);
        while (block.Height > own.Y - 3 && style.Grown > 1)
            block = text.Rich(style = style.Sized(MathF.Max(1, style.Grown - 0.05f)), html, own.X, static _ => default);
        return (style, block);
    }

    /// <summary>A break after the last line: it would count as one more.</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"[\r\n]+((?:</\w+>)*)$")]
    private static partial System.Text.RegularExpressions.Regex EndBreak();

    /// <summary>A text with markup that is written in <paramref name="rows"/> lines, all of them whole: at a larger text size it grows
    /// only as far as every line stays one line and all have room, and lines too long even then are made smaller. Returns the
    /// middle of its first line from the field's top, and the way from line to line.</summary>
    protected (float First, float Step) DrawLines(DrawLayer l, PictureText t, string html, int rows, Vector2 at)
    {
        if (string.IsNullOrEmpty(html)) return default;
        html = EndBreak().Replace(html, "$1");
        var style = StyleOf(t);
        var own = t.Rect.Size / t.Scale;
        bool Fits(RichText b) => b.Count <= rows && b.Height <= own.Y - 3 && b.Width <= own.X - 3;
        var block = text.Rich(style, html, own.X, box);
        while (!Fits(block) && style.Grown > 1)
            block = text.Rich(style = style.Sized(MathF.Max(1, style.Grown - 0.05f)), html, own.X, box);
        float size = 1;
        if (!Fits(block))
        {
            block = text.Rich(style, html, OneLine, box);
            size = SizeOf(style, block, own - new Vector2(4, 4), true);
        }
        DrawBlock(l, t, style, block, size, at, null, 0);
        return ((TextPainter.Gutter + (block.Lines[0].Top + block.Lines[0].Height / 2) * size) * t.Scale.Y, block.Pitch * size * t.Scale.Y);
    }

    /// <summary>A laid out text in its field, cut there when it has no room: the lines without room don't show. <paramref name="lower"/>: how far under the field's top
    /// it starts; null is halfway down.</summary>
    void DrawBlock(DrawLayer l, PictureText t, PaintStyle style, RichText block, float size, Vector2 at, Color? color, float? lower)
    {
        var field = new Rect2(t.Rect.Position + at, t.Rect.Size);
        var own = field.Size / t.Scale;
        bool over = block.Height * size > own.Y - 3 || !style.Wrap && block.Width * size > own.X - 3;
        text.Draw(over ? l.Cut(TextPainter.TextRect(field, t.Scale)) : l.Id, style, block, field, t.Start, color ?? style.Color, l.Pages, null, size,
            lower ?? Math.Max(0, (own.Y - 4 - block.Height * size) / 2), t.Scale,
            rows: block.Height * size > own.Y - 3 ? block.WholeLines((own.Y - 4) / size) : int.MaxValue);
    }

    /// <summary>A text laid out for a field <paramref name="width"/> wide, and how large it is drawn there. In a field with the
    /// height of one line, a label that breaks into more would become tiny: it stays on one line when that is larger.</summary>
    (RichText Block, float Size) LaidOut(PaintStyle style, string html, float width, Vector2 room, bool shrinks)
    {
        var block = text.Rich(style, html, width, box);
        float size = SizeOf(style, block, room, shrinks);
        if (!shrinks || size >= 1 || block.Count < 2 || room.Y >= 2 * block.LineHeight) return (block, size);
        var line = text.Rich(style, html, OneLine, box);
        float whole = SizeOf(style, line, room, true);
        return whole > size ? (line, whole) : (block, size);
    }

    /// <summary>How large a laid out text is drawn in its field, 1 being its own size.</summary>
    static float SizeOf(PaintStyle style, RichText block, Vector2 room, bool shrinks)
    {
        bool grown = TextSizePolicy.ShouldAutoShrink(style.Grown, style.Multiline, style.Wrap, false, false, block.Count);
        if (!shrinks && !grown) return 1;
        float fits = (float)AsTextField.TextAutoSizeScale("shrink", block.Width, block.Height, room.X, room.Y, block.LineHeight);
        return shrinks ? fits : Math.Clamp(fits, 1 / style.Grown, 1);
    }

    /// <summary>How much larger the text size of now makes a text.</summary>
    protected internal float Grown(PictureText t) => StyleOf(t).Grown;

    /// <summary>The width a text takes in a picture's field at the text size of now, before the field makes it smaller.</summary>
    protected internal float TextWidth(PictureText t, string s) => string.IsNullOrEmpty(s) ? 0 : text.Width(StyleOf(t), s, t.Scale.Y);

    /// <summary>The width <see cref="DrawText"/> gives a text: one the text size option made too wide for its field is smaller again.</summary>
    protected float DrawnWidth(PictureText t, string s)
    {
        float width = TextWidth(t, s);
        return width <= 0 ? 0 : width * TextPainter.Shrink(StyleOf(t), text.WholeWidth(StyleOf(t), s, t.Scale.Y), t.Rect, t.Scale);
    }

    static readonly Vector4 Grays = new(0.3086f, 0.6094f, 0.082f, 0);
    static readonly ColorMap GrayMap = new(Grays, Grays, Grays, new Vector4(0, 0, 0, 1), Vector4.Zero);

    /// <summary>Whether a layer shows its pictures without their colours.</summary>
    protected static void SetGray(DrawLayer l, bool gray) =>
        RenderingServer.CanvasItemSetMaterial(l.Id, gray && ColorMap.Shared(GrayMap, 0) is { } m ? m.GetRid() : default);

    /// <summary>Whether a text that no longer fits its row at a larger size goes on in the next one instead of staying smaller.</summary>
    protected virtual bool GrowsByWrapping(PictureText t) => false;

    /// <summary>Whether the window makes the room a larger text needs, so that it takes the whole of the text size option.</summary>
    protected virtual bool HasRoom(PictureText t) => false;

    /// <summary>The style a field's text is drawn with at the text size the player chose.</summary>
    protected virtual PaintStyle StyleOf(PictureText t)
    {
        if (!LargeText) return t.Style;
        if (grown.TryGetValue(t.Style, out var s)) return s;
        s = t.Style;
        var size = t.Rect.Size / t.Scale;
        float k = HasRoom(t) ? Math.Min(textPercent, TextSizePolicy.MaxPercent) / 100f : TextSizePolicy.ComputeScale(textPercent, s.Size, size.X, size.Y, assets.LineRatios(s.FontClass).Height, s.Multiline, GrowsByWrapping(t), false, s.Input,
            t.Name, movie, 1);
        return grown[t.Style] = k > 1.001f ? s.Sized(s.Grown * k) : s;
    }

    /// <summary>A field with the room its lines need at a larger text size.</summary>
    protected PictureText Roomy(PictureText t)
    {
        if (!LargeText || !t.Style.Wrap || !t.Style.Multiline) return t;
        var style = StyleOf(t);
        float high = TextSizePolicy.WrappedHeight(t.Rect.Size.X, t.Rect.Size.Y, t.Style.Size, style.Size / t.Style.Size, assets.LineRatios(style.FontClass).Height);
        return Taller(t, high - t.Rect.Size.Y);
    }

    protected internal static NativePicture Only(NativePictures pics, string symbol, string child) => pics.Part(symbol, child, (n, _) => n == child, 0, Transform2D.Identity);

    /// <summary>Asks for the frame each state of a part rests at (<see cref="NativeWindowArt.Start"/>), and for what
    /// <see cref="NativePictures.EveryFrame"/> also the frames on the way there and the first one, where it stands before any state.</summary>
    protected static void Rests(NativePictures pics, string symbol, Action<int> get = null)
    {
        var labels = pics.Timeline(symbol).Labels;
        if (labels.Count == 0) { if (get != null) get(0); else pics.Get(symbol, 0); return; }
        if (pics.EveryFrame) Ask(0);
        foreach (var label in labels.Keys)
        {
            var (first, end) = pics.State(symbol, label);
            for (int frame = pics.EveryFrame ? first : end; frame <= end; frame++) Ask(frame);
        }

        void Ask(int frame)
        {
            if (get != null) get(frame); else pics.Get(symbol, frame);
        }
    }

    /// <summary>Where most windows have the light; the others say how low theirs is.</summary>
    protected const float TitleLightY = 12;
    internal static Vector2 LightAt => EfcPlace(TitleLightY).Origin;
    static Transform2D EfcPlace(float y) => new(0, new Vector2(5, y));
    protected static void AskTitleLight(NativePictures pics, float y = TitleLightY)
    {
        for (int f = pics.Timeline(Efc).Frames - 1; f >= 0; f--) pics.Get(Efc, f, EfcPlace(y));
        pics.Mask(Efc, EfcPlace(y).Origin);
    }

    /// <summary>The light that runs along the title bar. It is the rendering server's own flip book, so it costs no frame here.</summary>
    protected void DrawTitleLight(DrawLayer still, DrawLayer sweep, float y = TitleLightY)
    {
        int frames = pics.Timeline(Efc).Frames;
        Rect2? cut = null;
        // the light shines on the bar's tiles only
        var tiles = pics.Mask(Efc, EfcPlace(y).Origin);
        if (tiles != null) RenderingServer.CanvasItemSetMaterial(sweep.Id, tiles.Light().GetRid());
        DrawPicture(still, pics.Get(Efc, 0, EfcPlace(y)), Vector2.Zero);
        for (int f = 0; f < frames; f++)
        {
            RenderingServer.CanvasItemAddAnimationSlice(sweep.Id, frames / Fps, f / Fps, (f + 1) / Fps);
            var pic = pics.Get(Efc, f, EfcPlace(y));
            if (tiles != null) { NativeMask.Draw(sweep, pic); continue; }
            pic.Draw(sweep.Id, Vector2.Zero, Colors.White, true);
            if (pic.Cut is { } c) cut = c;
        }
        // a turned strip under a plain box, which only the canvas item itself can cut
        RenderingServer.CanvasItemSetCustomRect(sweep.Id, cut != null, cut ?? default);
        RenderingServer.CanvasItemSetClip(sweep.Id, cut != null);
    }

    // ---- item slots

    static readonly Color DraggedMul = new(0.5f, 0.5f, 0.5f);

    /// <summary>Draws what a slot shows, in the slot's own 60 x 60 pixels.</summary>
    protected void DrawSlotLook(DrawLayer l, int shown, BagSlotLook look, bool dragged) => DrawSlotLook(l, l, l, shown, look, dragged);

    /// <summary>The same with the icon alone in a layer of its own, for a slot whose icon moves between what is under and over it.</summary>
    protected void DrawSlotLook(DrawLayer under, DrawLayer l, DrawLayer over, int shown, BagSlotLook look, bool dragged)
    {
        l.Clear();
        if (under != l) under.Clear();
        if (over != l) over.Clear();
        late &= ~(UInt128.One << shown);
        soon &= ~(UInt128.One << shown);
        slotsDrawn = true;
        if (look.Empty) return;
        foreach (var layer in look.Under) DrawSlotLayer(under, layer, (layer.X, layer.Y, 1));
        bool ready = assets.ImageReady(As3View.PackImage(look.Icon));
        var icon = ready ? image(look.Icon) : null;
        if (!ready) { soon |= UInt128.One << shown; Wake(); }
        if (icon == null && IsDownload(look.Icon)) late |= UInt128.One << shown;
        if (icon != null)
        {
            l.Pages.Add(icon);
            RenderingServer.CanvasItemAddTextureRect(l.Id, new Rect2((float)look.IconAt, (float)look.IconAt, (float)look.IconSize, (float)look.IconSize), icon.GetRid(), false, dragged ? DraggedMul : Colors.White);
        }
        foreach (var layer in look.Over) if (icon != null || !layer.NeedsIcon) DrawSlotLayer(over, layer, look.PlaceOf(layer));
    }

    // slots whose picture is a player's own design that is still on its way from the server; a window with two lists and the sockets
    // of two items has more than 64
    const int MostSlots = 128;
    UInt128 late;
    double lateTime;
    const double LateStep = 0.5;
    protected static bool IsDownload(string path) => path != null && path.Contains("custom/", StringComparison.OrdinalIgnoreCase);

    void LookForLatePictures(double delta)
    {
        if (late == 0 || (lateTime += delta) < LateStep) return;
        lateTime = 0;
        try
        {
            for (int i = 0; i < MostSlots; i++)
                if ((late & UInt128.One << i) != 0 && image(ShownLook(i)?.Icon) != null) DrawSlot(i);
        }
        finally { TextPainter.End(); }
    }

    // slots whose icon the readers have not finished: they show their ground and marks, never the icon of what lay there before
    UInt128 soon;
    int iconsSeen;
    bool slotsDrawn;

    /// <summary>The shown slots all have their icons (checks).</summary>
    internal bool IconsShown => soon == 0 && looseWaits.Count == 0;

    void LookForReadIcons()
    {
        if (soon == 0 || iconsSeen == assets.ImagesRead) return;
        iconsSeen = assets.ImagesRead;      // before the slots ask: one that finishes meanwhile is seen in the next frame
        try
        {
            for (int i = 0; i < MostSlots; i++)
            {
                if ((soon & UInt128.One << i) == 0) continue;
                if (ShownLook(i) is not { Empty: false } look) soon &= ~(UInt128.One << i);     // it was emptied without being drawn
                else if (assets.ImageReady(As3View.PackImage(look.Icon))) DrawSlot(i);
            }
        }
        finally { TextPainter.End(); }
    }

    // icons outside the slots that the readers have not finished
    readonly List<(DrawLayer Layer, Rect2 Box, string Icon, float? Cut, float Ends)> looseWaits = new();
    int looseSeen;
    protected static readonly Vector2 OwnSize = -Vector2.One;

    /// <summary>Fills a layer with an item's icon that is no slot, as in a film. One the readers have not finished is drawn when they have.</summary>
    /// <param name="cut">A wide picture is cut to the box's shape instead of pressed into it: so much left of its middle, in boxes.</param>
    /// <param name="box">One of <see cref="OwnSize"/> is the corner of a picture that keeps its own; one without a size: it stands as <see cref="OwnBox"/> says.</param>
    /// <param name="ends">So much of its lower end fades out.</param>
    protected internal void DrawIcon(DrawLayer l, Rect2 box, string path, float? cut = null, float ends = 0)
    {
        l.Clear();
        for (int i = looseWaits.Count - 1; i >= 0; i--) if (looseWaits[i].Layer == l) looseWaits.RemoveAt(i);
        if (string.IsNullOrEmpty(path)) return;
        if (!assets.ImageReady(As3View.PackImage(path)))
        {
            looseWaits.Add((l, box, path, cut, ends));
            Wake();
            return;
        }
        if (image(path) is not { } icon) return;
        l.Pages.Add(icon);
        var size = icon.GetSize();
        if (box.Size == OwnSize) box = new Rect2(box.Position, size);
        else if (box.Size == Vector2.Zero) box = OwnBox(box.Position, size);
        float wide = size.Y * box.Size.X / box.Size.Y;
        if (cut is { } left && size.X > wide) RenderingServer.CanvasItemAddTextureRectRegion(l.Id, box, icon.GetRid(), new Rect2(MathF.Max(0, (size.X - wide) / 2 - left * wide), 0, wide, size.Y));
        else if (ends > 0)
        {
            float full = 1 - ends / box.Size.Y, y = box.Position.Y + full * box.Size.Y;
            RenderingServer.CanvasItemAddTextureRectRegion(l.Id, new Rect2(box.Position, box.Size.X, y - box.Position.Y), icon.GetRid(), new Rect2(0, 0, size.X, full * size.Y));
            RenderingServer.CanvasItemAddPolygon(l.Id, new[] { new Vector2(box.Position.X, y), new Vector2(box.End.X, y), box.End, new Vector2(box.Position.X, box.End.Y) },
                new[] { Colors.White, Colors.White, new Color(1, 1, 1, 0), new Color(1, 1, 1, 0) },
                new[] { new Vector2(0, full), new Vector2(1, full), Vector2.One, Vector2.Down }, icon.GetRid());
        }
        else RenderingServer.CanvasItemAddTextureRect(l.Id, box, icon.GetRid());
    }

    /// <summary>Where a loose picture without a box stands: in its own size, its middle at the place.</summary>
    protected virtual Rect2 OwnBox(Vector2 at, Vector2 size) => new(at - size / 2, size);

    void LookForLooseIcons()
    {
        if (looseWaits.Count == 0 || looseSeen == assets.ImagesRead) return;
        looseSeen = assets.ImagesRead;      // before they ask, as with the slots
        for (int i = looseWaits.Count - 1; i >= 0; i--)
        {
            var (l, box, path, cut, ends) = looseWaits[i];
            if (assets.ImageReady(As3View.PackImage(path))) DrawIcon(l, box, path, cut, ends);
        }
    }

    /// <summary>An icon a scroll is about to show.</summary>
    protected void Near(string icon) => assets.ImageNear(As3View.PackImage(icon));

    /// <summary>The icons of the row before a page of slots and of the row after it.</summary>
    protected void NearRows(int first, int shown, int count, int columns, Func<int, string> icon)
    {
        if (icon == null) return;
        for (int i = 0; i < columns; i++)
        {
            if (first - columns + i is >= 0 and var before) Near(icon(before));
            if (first + shown + i is var after && after < count) Near(icon(after));
        }
    }

    void DrawSlotLayer(DrawLayer l, in BagSlotLayer layer, (double X, double Y, double Scale) place)
    {
        var at = new Vector2((float)place.X, (float)place.Y);
        float size = (float)place.Scale;
        var pic = pics.Get(layer.Symbol, 0, layer.ScaleX == 1 ? Transform2D.Identity : new Transform2D(new Vector2((float)layer.ScaleX, 0), new Vector2(0, 1), Vector2.Zero));
        if (size == 1) DrawPicture(l, pic, at);
        else
        {
            RenderingServer.CanvasItemAddSetTransform(l.Id, new Transform2D(0, new Vector2(size, size), 0, at));
            DrawPicture(l, pic, Vector2.Zero);
            RenderingServer.CanvasItemAddSetTransform(l.Id, Transform2D.Identity);
        }
        if (layer.Text == null) return;
        // the number keeps its own size and place while its plate is stretched
        var own = pics.Get(layer.Symbol, 0);
        if (own.Texts.Count > 0) DrawText(l, own.Texts[0], layer.Text, at + new Vector2((float)layer.TextX - (layer.TextX == 0 ? 0 : 2), 0), whole: true);
    }

    /// <summary>The cooldown over a slot at <paramref name="at"/>: the disc and the time left.</summary>
    protected void DrawClock(DrawLayer clocks, Vector2 at, BagSlotLook look, float remain, float total)
    {
        var disc = pics.Get(Clock, 1);   // its first frame is empty
        if (disc.Quads.Count > 0) DrawWipe(clocks, disc.Quads[0], at, BagWindow.CooldownStep(remain, total));
        if (disc.Texts.Count > 0) DrawText(clocks, disc.Texts[0], look.CooldownText(remain), at, whole: true);
    }

    readonly Vector2[] wipe = new Vector2[6], wipeAt = new Vector2[6], wipeUv = new Vector2[6];
    readonly Color[] wipeColor = new Color[1];

    /// <summary>The dark disc over a cooling slot, open clockwise from the top by the steps that passed. The movie turns two half
    /// discs behind masks; here each half is the part of its picture that is left.</summary>
    void DrawWipe(DrawLayer clocks, in PictureQuad half, Vector2 at, int step) =>
        DrawDisc(clocks, half, at, step * MathF.Tau / BagWindow.CooldownSteps, MathF.Tau);

    static readonly Vector2 IconDisc = new(60, 60);

    /// <summary>The part of the dark disc between two angles, clockwise from the top; <paramref name="half"/> is its left half.</summary>
    protected void DrawDisc(DrawLayer l, in PictureQuad half, Vector2 at, float from, float to) => DrawDisc(l, half, IconDisc, false, at, from, to);

    /// <summary>The same of a disc or gauge of another size, from the picture of its left or its right half.</summary>
    protected void DrawDisc(DrawLayer l, in PictureQuad half, Vector2 size, bool rightHalf, Vector2 at, float from, float to)
    {
        if (from < MathF.PI) Sector(l, half, size, rightHalf, at, from, MathF.Min(to, MathF.PI), true);
        if (to > MathF.PI) Sector(l, half, size, rightHalf, at, MathF.Max(from, MathF.PI), to, false);
    }

    void Sector(DrawLayer clocks, in PictureQuad half, Vector2 size, bool rightHalf, Vector2 at, float a, float b, bool right)
    {
        if (b - a < 0.001f) return;
        int n = 0;
        var middle = size / 2;
        float first = MathF.Atan2(middle.X, middle.Y);                          // the angle of the upper right corner
        wipe[n++] = Vector2.Zero;
        wipe[n++] = Edge(a, middle);
        for (int k = 0; k < 4; k++)
        {
            float corner = (k + 1) / 2 * MathF.PI + (k % 2 == 0 ? first : -first);
            if (corner > a + 0.001f && corner < b - 0.001f) wipe[n++] = Edge(corner, middle);
        }
        wipe[n++] = Edge(b, middle);
        var page = half.Tex.GetSize();
        for (int k = 0; k < n; k++)
        {
            var q = wipe[k] + middle;
            wipeAt[k] = at + q;
            if (right != rightHalf) q = size - q;                               // the other half is the picture turned over
            if (rightHalf) q.X -= middle.X;
            wipeUv[k] = (half.Src.Position + q * half.Src.Size / new Vector2(middle.X, size.Y)) / page;
        }
        clocks.Pages.Add(half.Tex);
        wipeColor[0] = half.Mul;
        RenderingServer.CanvasItemAddPolygon(clocks.Id, wipeAt.AsSpan(0, n), wipeColor, wipeUv.AsSpan(0, n), half.Tex.GetRid());
    }

    static Vector2 Edge(float angle, Vector2 middle)
    {
        var d = new Vector2(MathF.Sin(angle), -MathF.Cos(angle));
        return d * MathF.Min(middle.X / MathF.Max(MathF.Abs(d.X), 1e-6f), middle.Y / MathF.Max(MathF.Abs(d.Y), 1e-6f));
    }

    // ---- the light of the slot under the mouse

    DrawLayer glow, glowAdd;
    int glowSlot = -1, glowFrame = -1;
    double glowTime;
    float glowSize = 1;
    Vector2 glowAt;

    protected void MakeGlow(DrawLayer under = null) { glow = NewLayer(false, under); glowAdd = NewLayer(true, under); }

    /// <summary>The slot under the mouse (-1 none), its place and its size: its light starts when it is another one, and goes along with
    /// one that moves.</summary>
    protected void GlowOn(int slot, Vector2 at, float size = 1)
    {
        if (slot == glowSlot && (slot < 0 || at == glowAt && size == glowSize)) return;
        var sized = new Transform2D(new Vector2(size, 0), new Vector2(0, size), at * (1 - size));
        RenderingServer.CanvasItemSetTransform(glow.Id, sized);
        RenderingServer.CanvasItemSetTransform(glowAdd.Id, sized);
        bool same = slot == glowSlot;
        glowSlot = slot;
        (glowAt, glowSize) = (at, size);
        if (same)
        {
            bool over = glowFrame < 0;                                          // its light has come in and stays
            DrawGlow(over ? pics.Timeline(SlotLight).Frames - 1 : glowFrame);
            if (over) glowFrame = -1;
            return;
        }
        glow.Clear(); glowAdd.Clear();
        glowFrame = -1;
        if (slot >= 0) { glowTime = 0; DrawGlow(0); }
    }

    DrawLayer glowUnder;
    /// <summary>The light goes along with a layer and is cut like it; null for the window's own. <see cref="GlowOn"/> then counts from there.</summary>
    protected void GlowUnder(DrawLayer under)
    {
        if (under == glowUnder) return;
        glowUnder = under;
        RenderingServer.CanvasItemSetParent(glow.Id, under?.Id ?? GetCanvasItem());
        RenderingServer.CanvasItemSetParent(glowAdd.Id, under?.Id ?? GetCanvasItem());
    }

    /// <summary>How much of the light shows, that of its slot.</summary>
    protected void GlowShows(float alpha)
    {
        RenderingServer.CanvasItemSetModulate(glow.Id, new Color(1, 1, 1, alpha));
        RenderingServer.CanvasItemSetModulate(glowAdd.Id, new Color(1, 1, 1, alpha));
    }

    void DrawGlow(int f)
    {
        glowFrame = f;
        glow.Clear(); glowAdd.Clear();
        var pic = pics.Get(SlotLight, f);
        pic.Draw(glow.Id, glowAt, Colors.White);
        pic.Draw(glowAdd.Id, glowAt, Colors.White, true);
    }

    // ---- what the display tree asks for

    /// <summary>The node that shows an object of the host's display tree, null when it is not one of the window's own.</summary>
    public Node2D ContentOf(AsDisplayObject o)
    {
        if (shell == null) return null;
        if (ReferenceEquals(o, shell.Entity)) return this;
        if (ReferenceEquals(o, shell.DragSprite) && DraggedLook is { Icon: { } path } look && image(path) is { } icon)
            return new Sprite2D { Texture = icon, Scale = new Vector2((float)look.IconSize, (float)look.IconSize) / icon.GetSize() };
        return OwnContentOf(o);
    }

    /// <summary>The window's panel and title bar: their pictures are this canvas's.</summary>
    public virtual bool ForMouseOnly(AsDisplayObject o) => shell != null && o is AsSprite && !ReferenceEquals(o, shell.Entity) && !ReferenceEquals(o, shell.DragSprite);

    /// <summary>What of the window's pictures could not be drawn as the movie draws it (for the picture check).</summary>
    public IEnumerable<string> Missing => pics.Missing;
}
