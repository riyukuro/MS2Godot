using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ground = Ms2.Ui.Hud.NativeCutScene.Ground;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The pane of a cut scene, drawn from <see cref="NativeCutScene"/>: every clip is one of the player's own movie file
/// (<see cref="NoticeFilm"/>), made when it shows for the first time. What covers the picture is as wide as the window; words are
/// never stretched with it, and none of a text is cut off: what has no room is smaller.
/// </summary>
public sealed partial class CutSceneCanvas : NativeWindowCanvas
{
    public const string Movie = "uicutscenecinematic";
    const string Root = "cscinematic_entity_body", Script = Root + "/m_script", Direct = Root + "/m_direct", Prompt = Root + "/m_skip", Speaker = Root + "/m_npc",
        CaptionClip = "UICutSceneCinematic_caption_movie", CaptionBody = "UICutSceneCinematic_caption_";
    static readonly StringName NodeName = "CutScene";

    // its bars and its black stand between the field and the scene
    protected override bool WaitsForPictures => false;

    static readonly (Ground Is, string Symbol)[] Grounds =
    {
        (Ground.Bars, "cscinematic_movie_movieCinematic"), (Ground.Fade, "cscinematic_movie_movieFadeInOut"), (Ground.CutH, "cscinematic_movie_movieCutH"),
        (Ground.CutV, "cscinematic_movie_movieCutV"), (Ground.Opening, "cscinematic_movie_movieOpening"), (Ground.Intro, "cscinematic_movie_intro"),
        (Ground.Light, "cscinematic_movie_movieCinematicLight"),
    };
    const string Title = "title", Scenario = "scenario", Content = "content";
    static readonly string[] CaptionTypes = { "VerticalCaption", "NameCaption", "HorizonCaption" };

    /// <summary>What a screen wider than the movie stretches of an opening: the ground behind the words, at the depth 1.</summary>
    static readonly NoticeFilm.Rules GroundRules = new() { Without = new[] { Title, Scenario, Content, "@7", "@3" } };
    static readonly NoticeFilm.Rules StoryRules = new() { Without = new[] { "@1" }, Cuts = true };
    static readonly NoticeFilm.Rules ScriptRules = new() { Without = new[] { "dummyTextField" }, Looks = new[] { "npc" } };
    const string Exit = "m_exit", KeyCap = Exit + "/keyCap", KeyText = Exit + "/keyCapText", KeyWords = Exit + "/keyDesc";
    static readonly NoticeFilm.Rules PromptRules = new() { Holes = new[] { KeyCap }, Moved = new[] { KeyWords } };
    const string Instance = "instance", Light = "eff";
    static readonly NoticeFilm.Rules CaptionRules = new() { Holes = new[] { Instance }, Moved = new[] { Light } };

    readonly NativeCutScene part;

    public CutSceneCanvas(NativeCutScene part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    static bool HasStory(Ground g) => g is Ground.Opening or Ground.Intro;

    /// <summary>All the pictures of a cut scene.</summary>
    public static void Ask(NativePictures pics)
    {
        pics.Tracks(Root);
        pics.Tracks(Speaker);
        foreach (var (ground, symbol) in Grounds)
        {
            // the Western files have no shade alone, and show nothing for it
            if (ground == Ground.Light && !pics.Has(symbol)) continue;
            NoticeFilm.Ask(pics, symbol, HasStory(ground) ? GroundRules : null);
            if (HasStory(ground)) NoticeFilm.Ask(pics, symbol, StoryRules);
        }
        NoticeFilm.Ask(pics, Script, ScriptRules);
        NoticeFilm.Ask(pics, Direct);
        NoticeFilm.Ask(pics, Prompt, PromptRules);
        pics.Get(Prompt + "/" + Exit);
        NoticeFilm.Ask(pics, CaptionClip, CaptionRules);
        foreach (string type in CaptionTypes) pics.Get(CaptionBody + type);
        pics.Stretch(CaptionBody + "NameCaption/bg", 340, 80);
    }

    DrawLayer speaker, behind, story, script, direct, captions, prompt;
    LayerTrack speakerTrack;
    NoticeFilm scriptFilm, directFilm, promptFilm;
    readonly Dictionary<Ground, (DrawLayer Layer, NoticeFilm Film, DrawLayer Words, NoticeFilm Story)> grounds = new();
    Ground shownGround;
    string picture;

    protected override void Make()
    {
        speaker = NewLayer();
        behind = NewLayer();
        story = NewLayer();
        script = NewLayer();
        direct = NewLayer();
        captions = NewLayer();
        prompt = NewLayer();
        Put(script, PlaceIn("m_script"));
        Put(direct, PlaceIn("m_direct"));
        speakerTrack = new LayerTrack(NewLayer(speaker), pics.Tracks(Speaker).Parts[0]);
        speakerTrack.Show(NativePictureGone);
    }
    const int NativePictureGone = 34;

    Transform2D PlaceIn(string child) => pics.TransformOf(Root, child) ?? Transform2D.Identity;

    /// <summary>Where a text's field counts from, in the movie's space: the clip of a line and the clip of its words in that.</summary>
    Vector2 PlaceOf(string line, string words, NoticeFilm.Words w) =>
        PlaceIn(line).Origin + (pics.TransformOf(Root + "/" + line, words) ?? Transform2D.Identity).Origin + w.At;

    protected override void Fill()
    {
        bool anew = part.TakeAnew();
        // a phone's words, and long ones on every screen, end where the prompt begins
        FillPrompt(anew);
        if (Asked != wordsAsked) (wordsAsked, anew) = (Asked, true);
        FillGround(anew);
        FillSpeaker();
        if (part.Speaker.Length + part.Script.Length > 0) scriptFilm ??= new NoticeFilm(this, pics, script, Script, ScriptRules);
        if (scriptFilm != null)
        {
            if (anew || part.Script != asideOf)
            {
                // a name stands over its text also where that begins further to the left
                string html = asideOf = part.Script;
                float to = html == "" ? 0 : Written(ref html).Field.Rect.Position.X - scriptFilm.Text("typingText/textField").Field.Rect.Position.X;
                if (to != aside) (aside, anew) = (to, true);
            }
            if (anew) scriptFilm.Renew();
            scriptFilm.Show(0, part.NameFrame);
            scriptFilm.Text("npcName/npcName/textField")?.Say(part.Speaker);
            scriptFilm.Text("typingText/textField")?.Say(part.Script);
            scriptFilm.Write(writeScript ??= WriteScript);
        }
        if (part.Direct.Length > 0) directFilm ??= new NoticeFilm(this, pics, direct, Direct);
        if (directFilm != null)
        {
            if (anew) directFilm.Renew();
            directFilm.Show(part.DirectFrame);
            directFilm.Text("m_text/textField")?.Say(part.Direct);
            directFilm.Write(writeRows ??= (w, _) => WriteRows(w, Plain(w.Text), PlaceOf("m_direct", "m_text", w)));
        }
        FillCaptions(anew);
        part.Drawn();
    }

    Action<NoticeFilm.Words, Color?> writeScript, writeRows, writeStory;
    float Asked => part.Asks ? PromptPlate.Position.X : float.PositiveInfinity;
    float wordsAsked = float.PositiveInfinity, aside;
    string asideOf;

    void FillGround(bool anew)
    {
        var is_ = part.Behind;
        if (is_ != shownGround)
        {
            if (grounds.TryGetValue(shownGround, out var was)) { See(was.Layer, false); See(was.Words, false); }
            shownGround = is_;
            if (grounds.TryGetValue(is_, out var known)) { See(known.Layer, true); See(known.Words, true); }
        }
        if (is_ == Ground.None) return;
        if (!grounds.TryGetValue(is_, out var g))
        {
            string symbol = null;
            foreach (var (which, name) in Grounds) if (which == is_ && (which != Ground.Light || pics.Has(name))) symbol = name;
            if (symbol != null)
            {
                g.Layer = NewLayer(behind);
                g.Film = new NoticeFilm(this, pics, g.Layer, symbol, HasStory(is_) ? GroundRules : null);
                if (HasStory(is_))
                {
                    g.Words = NewLayer(story);
                    g.Story = new NoticeFilm(this, pics, g.Words, symbol, StoryRules);
                }
            }
            grounds[is_] = g;
            anew = true;
        }
        if (g.Film == null) return;
        if (anew)
        {
            // over the whole width where the movie's picture is not as wide as the window
            var room = part.Room;
            Put(behind, room.W > NativeCutScene.StageW ? new Transform2D(new Vector2((float)(room.W / NativeCutScene.StageW), 0), Vector2.Down, new Vector2((float)room.X, 0)) : Transform2D.Identity);
            g.Story?.Renew();
        }
        g.Film.Show(part.BehindFrame);
        if (g.Story is not { } film) return;
        film.Show(part.BehindFrame);
        foreach (var w in film.Texts) w.Say(is_ == Ground.Intro || w.Name.StartsWith(Title) == part.IsTitle ? part.Story : "");
        // the movie reads the marks of a title and a story, and shows those of the lower line as they are written
        film.Write(writeStory ??= (w, _) => WriteRows(w, w.Text, null, middle: !w.Name.StartsWith(Title)));
    }

    static void See(DrawLayer l, bool on) { if (l != null) RenderingServer.CanvasItemSetVisible(l.Id, on); }

    void FillSpeaker()
    {
        speakerTrack.Show(part.PictureFrame);
        if (part.Picture == picture && part.PictureX == pictureX) return;
        (picture, pictureX) = (part.Picture, part.PictureX);
        Put(speaker, new Transform2D(0, new Vector2((float)pictureX, PlaceIn("m_npc").Origin.Y)));
        DrawIcon(speakerTrack.Layer, default, picture);
    }
    double pictureX = double.NaN;

    const float SpeakerSize = 819;
    /// <summary>A square picture fills the place, any other one stands in its own size on the middle of its lower edge, as in the movie.</summary>
    protected override Rect2 OwnBox(Vector2 at, Vector2 size) => size.X == size.Y ? new Rect2(0, 0, SpeakerSize, SpeakerSize) : new Rect2((SpeakerSize - size.X) / 2, SpeakerSize - size.Y, size);

    /// <summary>All of a text. One the movie shows whole has the movie's letters; only one that would lose rows there is smaller, until
    /// all of it has room. <paramref name="from"/>: where the clip of a text stands that a phone gives more room.</summary>
    void WriteRows(NoticeFilm.Words w, string html, Vector2? from, bool middle = false)
    {
        var field = Roomy(w.Field);
        if (from is { } at) field = FieldFor(field, at, ref html);
        bool loses = LosesRows(field, html);
        DrawRich(w.Layer, field, html, Vector2.Zero, middle: middle, shrinks: loses, freely: loses);
    }

    void WriteScript(NoticeFilm.Words w, Color? color)
    {
        if (w.Field.Style.Wrap) WriteRows(w, w.Text, PlaceOf("m_script", "typingText", w));
        else DrawRich(w.Layer, NameField(w.Field), Plain(w.Text), new Vector2(aside, 0), shrinks: true);
    }

    const float WordsEdge = 24;      // from the words to the prompt, and on a PC to the window's edges

    /// <summary>A field ends where the screen does: the movie's goes on under it, and the rows there are as lost as those it has no height for.</summary>
    static PictureText Seen(PictureText t, Vector2 at, float bottom) =>
        !t.Style.Wrap || at.Y + t.Rect.End.Y <= bottom ? t : t with { Rect = new Rect2(t.Rect.Position, new Vector2(t.Rect.Size.X, bottom - at.Y - t.Rect.Position.Y)) };

    /// <summary>The smallest letters of a text on a PC, as long as there is room: 13 pixels of a window of 1280 x 720.</summary>
    internal const float LeastOnPc = 19.5f;

    /// <summary>Where a speaker's text and the lower line are written. On a phone the field goes on to the prompt and to the lower edge of
    /// the screen, and has letters the eye can read there; on a PC only that of a text which loses rows in the movie's. The few texts still
    /// too long begin at the screen's left edge, and then lose the breaks within a paragraph.</summary>
    PictureText FieldFor(PictureText t, Vector2 at, ref string html)
    {
        html = Readable(t, html);
        bool phone = part.PhoneRoom != null;
        var own = Seen(t, at, (float)(part.Room.Y + part.Room.H));
        if (!phone && !LosesRows(own, html)) return own;
        var safe = part.PhoneRoom ?? new RectD(part.Room.X + WordsEdge, part.Room.Y, part.Room.W - 2 * WordsEdge, part.Room.H);
        var field = Larger(t, at, safe);
        if (Reads(field, html)) return field;
        float left = Math.Min(t.Rect.Position.X, (float)safe.X - at.X);
        field = Larger(t with { Rect = new Rect2(left, t.Rect.Position.Y, t.Rect.End.X - left, t.Rect.Size.Y) }, at, safe);
        if (!Reads(field, html)) html = Joined(html);
        return field;

        bool Reads(PictureText f, string words) =>
            !LosesRows(f, words) || LaidOut(f, words, true, true).Size * StyleOf(f).Size * f.Scale.Y >= (phone ? part.LeastLetter : LeastOnPc);
    }

    static readonly System.Text.RegularExpressions.Regex Breaks = new(@"(?<before>[^\s<>]?)(?<tags>(?:<(?!br\b)[^>]*>)*)[ \t]*(?<breaks>(?:\r?\n|<br\s*/?>)(?:\s|<br\s*/?>)*)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>A text broken into so many short lines that its letters would be too small: the lines of a paragraph go on in one row, and
    /// a paragraph begins a row of its own without an empty one. Languages that write without spaces get none.</summary>
    internal static string Joined(string html) => Breaks.Replace(html, static m =>
        m.Groups["before"].Value + m.Groups["tags"].Value
        + (m.Groups["breaks"].Value.Replace("\r", "").Replace("<br", "\n", StringComparison.OrdinalIgnoreCase).AsSpan().Count('\n') > 1 ? "\n"
            : m.Groups["before"].Value is [>= '\u2E80' and not (>= '\uAC00' and <= '\uD7A3')] ? "" : " "));

    PictureText NameField(PictureText t) => part.PhoneRoom is { } safe ? Larger(t, default, safe) : t;

    static readonly System.Text.RegularExpressions.Regex SizeMark = new(@"(<font\b[^>]*?\bsize\s*=\s*['""]?)(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>A phone's text whose marks ask for letters too small to read there: those have the size of the text itself.</summary>
    string Readable(PictureText t, string html)
    {
        if (part.PhoneRoom == null || html == null || !html.Contains("size", StringComparison.OrdinalIgnoreCase)) return html;
        float high = Math.Max(StyleOf(t).Size * t.Scale.Y, (float)part.LeastLetter), own = t.Style.Size;
        return SizeMark.Replace(html, m => float.Parse(m.Groups[2].Value) is var n && n < own && high * n / own < part.LeastLetter ? m.Groups[1].Value + (int)MathF.Ceiling(own) : m.Value);
    }

    PictureText Larger(PictureText t, Vector2 at, RectD safe)
    {
        var (room, start) = (part.Room, at + t.Rect.Position);
        float right = Math.Min((float)(safe.X + safe.W), Asked - WordsEdge), bottom = (float)Math.Min(room.Y + room.H, safe.Y + safe.H);
        float larger = Math.Max(1, (float)part.LeastLetter / (StyleOf(t).Size * t.Scale.Y));
        var size = t.Style.Wrap ? new Vector2(Math.Max(t.Rect.Size.X, right - start.X), bottom - start.Y) : t.Rect.Size * larger;
        return t with { Rect = new Rect2(t.Rect.Position, size), Scale = t.Scale * larger };
    }

    protected override bool GrowsByWrapping(PictureText t) => t.Style.Wrap;

    // ---- the captions

    sealed class CaptionView
    {
        public NativeCutScene.Caption Of;
        public DrawLayer Layer;
        public NoticeFilm Film;
        public float Wide;
    }
    readonly List<CaptionView> views = new();
    int captionOrder;

    void FillCaptions(bool anew)
    {
        foreach (var v in views)
        {
            if (v.Of == null || Shows(v.Of)) continue;
            v.Of = null;
            See(v.Layer, false);
        }
        for (int i = 0; i < part.Captions.Count; i++)
        {
            var c = part.Captions[i];
            CaptionView view = null, free = null;
            foreach (var v in views) if (v.Of == c) view = v; else if (v.Of == null) free = v;
            if (view == null)
            {
                view = free ?? NewCaption();
                view.Of = c;
                See(view.Layer, true);
                // the newest is over the others, whichever of the layers it takes
                RenderingServer.CanvasItemSetDrawIndex(view.Layer.Id, ++captionOrder);
                DrawCaption(view);
            }
            else if (anew) DrawCaption(view);
            view.Film.Show(c.Frame);
        }
    }

    bool Shows(NativeCutScene.Caption c)
    {
        for (int i = 0; i < part.Captions.Count; i++) if (part.Captions[i] == c) return true;
        return false;
    }

    CaptionView NewCaption()
    {
        var v = new CaptionView { Layer = NewLayer(captions) };
        v.Film = new NoticeFilm(this, pics, v.Layer, CaptionClip, CaptionRules);
        views.Add(v);
        return v;
    }

    /// <summary>The plate as wide as its texts, which the movie counts so, and the light over it.</summary>
    const float LeastField = 300, LeastPlate = 440, PlateHigh = 80, FieldRim = 5, SideRoom = 140, NameRoom = 40, CaptionWide = 640;

    void DrawCaption(CaptionView v)
    {
        var c = v.Of;
        var l = v.Film.Hole(Instance);
        l.Clear();
        string type = System.Array.Find(CaptionTypes, t => t == c.Type);
        float wide = LeastPlate;
        if (type != null)
        {
            (var one, var two, wide) = Plate(c, type);
            string body = CaptionBody + type;
            DrawPicture(l, pics.Stretch(body + "/bg", wide, PlateHigh), Vector2.Zero);
            DrawRich(l, one, Plain(c.Text1), Vector2.Zero, middle: true, shrinks: true);
            DrawRich(l, two, Plain(c.Text2), Vector2.Zero, middle: true, shrinks: true);
        }
        else Wide(null, 0, 0);
        v.Wide = wide;
        Put(v.Film.Hole(Light), new Transform2D(new Vector2(wide / CaptionWide, 0), Vector2.Down, Vector2.Zero));
        var (left, top) = part.PlaceOf(c, wide);
        float size = (float)part.SizeOf(c);
        Put(v.Layer, new Transform2D(new Vector2(size, 0), new Vector2(0, size), new Vector2((float)left, (float)top)));
        See(v.Layer, type != null);
    }

    /// <summary>The fields of a caption's two texts and the width of its plate, at the caption's own size. On a phone the plate is as wide
    /// as its words, up to what the camera leaves of the screen: letters made smaller for less could not be read there.</summary>
    (PictureText One, PictureText Two, float Wide) Plate(NativeCutScene.Caption c, string type)
    {
        var texts = pics.Get(CaptionBody + type).Texts;
        PictureText one = texts[0], two = texts[1];
        float first = Words(one, c.Text1), second = Words(two, c.Text2), most = Math.Max(one.Rect.Size.X, two.Rect.Size.X), screen = 0;
        if (part.PhoneRoom is { } safe)
            screen = (float)((Math.Min(part.Room.X + part.Room.W, safe.X + safe.W) - Math.Max(part.Room.X, safe.X)) / part.SizeOf(c));
        if (type == "HorizonCaption")
        {
            // the second text begins where the first one ends
            float whole = screen - SideRoom, x = one.Rect.Position.X;
            float a = Math.Min(first, screen > 0 ? Math.Max(whole - second, whole / 2) : one.Rect.Size.X), b = Math.Min(second, screen > 0 ? whole - a : two.Rect.Size.X);
            return (Wide(one, x, a), Wide(two, x + a, b), Math.Max(LeastPlate, a + b + SideRoom));
        }
        float room = type == "NameCaption" ? NameRoom : SideRoom;
        float field = Math.Clamp(Math.Max(first, second) - FieldRim, LeastField, screen > 0 ? Math.Max(LeastField, screen - room) : Math.Min(most, CaptionWide - 4 - room));
        // words on the middle stand on the middle of the plate; the rim is only there so that the longest one is not made smaller
        float to = type == "NameCaption" ? FieldRim / 2 : 0;
        return (Wide(one, one.Rect.Position.X - to, field + FieldRim), Wide(two, two.Rect.Position.X - to, field + FieldRim), field + room);
    }

    /// <summary>The height of a caption's smallest letters, in the movie's units, and the width of its plate there.</summary>
    internal (float Letters, float Wide) CaptionLetters(NativeCutScene.Caption c)
    {
        if (System.Array.Find(CaptionTypes, t => t == c.Type) is not { } type) return (float.MaxValue, 0);
        var (one, two, wide) = Plate(c, type);
        float size = (float)part.SizeOf(c);
        float High(PictureText t, string s) => string.IsNullOrEmpty(s) ? float.MaxValue : LaidOut(t, Plain(s), true, false).Size * StyleOf(t).Size * t.Scale.Y * size;
        return (Math.Min(High(one, c.Text1), High(two, c.Text2)), wide * size);
    }

    static PictureText Wide(PictureText t, float x, float width) => t with { Rect = new Rect2(x, t.Rect.Position.Y, width, t.Rect.Size.Y) };
    float Words(PictureText t, string s) => string.IsNullOrEmpty(s) ? FieldRim : (float)Math.Max(FieldWidth(t, s), TextWidth(t, s)) + FieldRim;

    // ---- the skip prompt

    const float PromptEdge = 20, KeyRoom = 20, KeyHigh = 45, WordsGap = 7, WordsRim = 2;

    void FillPrompt(bool anew)
    {
        if (part.PromptOn) promptFilm ??= new NoticeFilm(this, pics, prompt, Prompt, PromptRules);
        if (promptFilm == null) return;
        See(prompt, part.PromptVisible);
        if (!part.PromptVisible) return;
        promptFilm.Show(part.PromptFrame);
        string key = assets.Str(part.Key), label = assets.Str(part.Label);
        // for a finger the plate of the key is a button with the words on it
        if (!part.KeyShown) (key, label) = (label, "");
        if (!anew && key == shownKey && label == shownLabel) return;
        (shownKey, shownLabel) = (key, label);
        var cap = promptFilm.Text(KeyText);
        var says = promptFilm.Text(KeyWords);
        if (cap == null || says == null) return;
        var style = (Key: cap.Field, Says: says.Field);
        float keyWide = Words(style.Key, key) - FieldRim + KeyRoom, wordsAt = keyWide + WordsGap, wide = label == "" ? keyWide : wordsAt + Words(style.Says, label) - FieldRim + WordsRim;
        var hole = promptFilm.Hole(KeyCap);
        hole.Clear();
        Put(hole, Transform2D.Identity);     // the layout has it stretched to the size it has with one key
        DrawPicture(hole, pics.Stretch(Prompt + "/" + KeyCap, keyWide, KeyHigh), Vector2.Zero);
        cap.Say(key);
        says.Say(label);
        promptFilm.Renew();
        promptFilm.Write((w, _) =>
        {
            float room = w == cap ? keyWide : wide - wordsAt - WordsRim + 2 * FieldRim;
            DrawRich(w.Layer, w.Field with { Rect = new Rect2(w.Field.Rect.Position, room, w.Field.Rect.Size.Y) }, Plain(w.Text), Vector2.Zero, shrinks: true);
        });
        Put(promptFilm.Hole(KeyWords), new Transform2D(0, new Vector2(wordsAt - HomeOf(KeyWords), 0)));
        // its right edge keeps its distance from the window's, whatever the words are
        var window = part.Room;
        double right = window.X + window.W - PromptEdge, top = PlaceIn("m_skip").Origin.Y, size = part.PhoneRoom == null ? 1 : part.PhoneSize;
        double bottom = top + KeyHigh;
        if (part.PhoneRoom is { } safe) (right, bottom) = (Math.Min(right, safe.X + safe.W), Math.Min(bottom, safe.Y + safe.H));
        var at = new Vector2((float)(right - wide * size), (float)(bottom - KeyHigh * size));
        Put(prompt, new Transform2D(new Vector2((float)size, 0), new Vector2(0, (float)size), at));
        PromptLetters = (float)size * (part.KeyShown ? Math.Min(style.Key.Style.Size * style.Key.Scale.Y, style.Says.Style.Size * style.Says.Scale.Y) : style.Key.Style.Size * style.Key.Scale.Y);
        PromptPlate = new Rect2(at, new Vector2((float)(wide * size), (float)(KeyHigh * size)));
        // a finger needs more than the letters' height, and as much where the window's edge cuts it
        double more = part.PhoneRoom == null ? 0 : KeyHigh * size, cut = more == 0 ? 0 : Math.Max(0, at.Y + KeyHigh * size + more - (window.Y + window.H));
        part.PromptBox = new RectD(at.X - more, at.Y - more - cut, wide * size + 2 * more, KeyHigh * size + 2 * more);
    }
    string shownKey, shownLabel;

    float HomeOf(string child) => pics.TransformOf(Prompt + "/" + Exit, child[(Exit.Length + 1)..])?.Origin.X ?? 0;

    /// <summary>A speaker's text (or the lower line) in its field, as it is written.</summary>
    (RichText Block, float Size, PictureText Field) Written(ref string html, bool lower = false)
    {
        var w = lower ? directFilm.Text("m_text/textField") : scriptFilm.Text("typingText/textField");
        var field = Roomy(w.Field);
        field = FieldFor(field, lower ? PlaceOf("m_direct", "m_text", w) : PlaceOf("m_script", "typingText", w), ref html);
        bool loses = LosesRows(field, html);
        var (block, size) = LaidOut(field, html, loses, loses);
        return (block, size, field);
    }

    // ---- for the checks

    /// <summary>How much smaller than its size a speaker's text is drawn; and how much of the field's height it then takes.</summary>
    internal (float Size, float Filled) ScriptSize(string html)
    {
        var (block, size, field) = Written(ref html);
        return (size, block.Height * size / (field.Rect.Size.Y / field.Scale.Y - 4));
    }

    /// <summary>How many of a text's rows do not show where its clip stands now, and how far above the screen's lower edge the last one
    /// ends, in the movie's units.</summary>
    internal (int Lost, float Over) RowsLost(string html, bool lower = false)
    {
        var (block, size, field) = Written(ref html, lower);
        var film = lower ? directFilm : scriptFilm;
        float stands = PlaceIn(lower ? "m_direct" : "m_script").Origin.Y + film.PlaceOf(film.Text(lower ? "m_text/textField" : "typingText/textField")).Value.Xf.Origin.Y;
        float top = stands + field.Rect.Position.Y + 2 * field.Scale.Y, bottom = (float)(part.Room.Y + part.Room.H);
        int whole = 0;
        foreach (var line in block.Lines) if (top + line.Bottom * size * field.Scale.Y <= bottom + 1) whole++;
        return (block.Count - Math.Min(whole, block.WholeLines((field.Rect.Size.Y / field.Scale.Y - 4) / size)), bottom - top - block.Height * size * field.Scale.Y);
    }

    /// <summary>The height of that text's letters, in the movie's units: of its smallest where marks name sizes.</summary>
    internal float ScriptLetters(string html, bool lower = false)
    {
        var (_, size, field) = Written(ref html, lower);
        float smallest = field.Style.Size;
        foreach (System.Text.RegularExpressions.Match m in SizeMark.Matches(html)) smallest = Math.Min(smallest, float.Parse(m.Groups[2].Value));
        return size * StyleOf(field).Size * field.Scale.Y * smallest / field.Style.Size;
    }

    /// <summary>The height of a story's letters in the ground that shows, in the movie's units.</summary>
    internal float StoryLetters(string html)
    {
        float least = float.MaxValue;
        foreach (var w in grounds[part.Behind].Story.Texts)
        {
            if (w.Name.StartsWith(Title)) continue;
            var field = Roomy(w.Field);
            bool loses = LosesRows(field, html);
            least = Math.Min(least, LaidOut(field, html, loses, loses).Size * StyleOf(field).Size * field.Scale.Y);
        }
        return least;
    }

    /// <summary>The prompt as it stands, in the movie's space.</summary>
    internal Rect2 PromptPlate { get; private set; }

    /// <summary>The height of its smallest letters.</summary>
    internal float PromptLetters { get; private set; }

    /// <summary>The plates of the captions as they stand, in the movie's space.</summary>
    internal IEnumerable<(NativeCutScene.Caption Of, Rect2 Box)> Plates()
    {
        foreach (var v in views)
        {
            if (v.Of == null) continue;
            var (x, y) = part.PlaceOf(v.Of, v.Wide);
            yield return (v.Of, new Rect2((float)x, (float)y, v.Wide * (float)part.SizeOf(v.Of), PlateHigh * (float)part.SizeOf(v.Of)));
        }
    }
}
