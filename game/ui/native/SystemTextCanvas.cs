using Godot;
using Ms2.Ui.Accessibility;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The system lines, drawn from <see cref="NativeSystemText"/>: each line is a clip of the player's own movie file
/// (<see cref="NoticeFilm"/>), made when it shows for the first time. While no line shows nothing is drawn and nothing runs.
/// </summary>
public sealed partial class SystemTextCanvas : NativeWindowCanvas
{
    public const string Movie = "uisystemtext";
    const string Root = "systemtext_entity_popup";
    static readonly StringName NodeName = "SystemText";

    /// <summary>The clip of each type, and the texts on it, the newest first.</summary>
    static readonly (int Type, string Clip, string[] Texts)[] Clips =
    {
        (SystemTextController.Gm, "m_gmMessage", new[] { "Message" }),
        (SystemTextController.Warning, "m_gameWarnMessage", new[] { "step1/textField", "step2/textField" }),
        (SystemTextController.AiWarning, "m_aiWarningMessage", new[] { "step1/textField", "step2/textField" }),
        (SystemTextController.GuildMegaphone, "m_guildMegaphoneMessage", new[] { "step1/textField", "step2/textField" }),
        (SystemTextController.FieldName, "m_fieldMessage", new[] { "fieldName" }),
        (SystemTextController.Letter, "m_letterMessage", new[] { "textField" }),
        (SystemTextController.Warning2, "m_gameWarnMessage2", new[] { "message/textField" }),
        (SystemTextController.Info2, "m_gameInfoMessage2", new[] { "message/textField" }),
        (SystemTextController.Info, "m_gameInfoMessage", new[] { "message/textField" }),
        (SystemTextController.Quest, "m_questMessage", new[] { "step1/textField", "step2/textField", "step3/textField" }),
        (SystemTextController.Emergency, "m_emergency", new[] { "container/textField" }),
        (SystemTextController.Interact, "m_interactMessage", new[] { "message/textField" }),
    };

    /// <summary>The envelope of the letter's line goes on flashing.</summary>
    static readonly NoticeFilm.Rules LetterRules = new() { Loops = new[] { "", LetterIcon }, Moved = new[] { LetterIcon } };
    static readonly NoticeFilm.Rules EmergencyRules = new() { Moved = new[] { EmergencyBox } };
    static NoticeFilm.Rules RulesOf(int type) => type switch { SystemTextController.Letter => LetterRules, SystemTextController.Emergency => EmergencyRules, _ => null };

    // the letter's envelope: this far before its first line, wherever that begins
    const string LetterIcon = "icon";
    const float LetterIconX = 146, LetterIconLead = 42;
    // the emergency line: a picture and the text beside it, both in the middle of the band however long the text is
    const string EmergencyBox = "container";
    const float EmergencyBand = 1922, EmergencyTextX = 110, EmergencyHigh = 183, EmergencyTop = 24, FieldRim = 5;

    sealed class Shown
    {
        public int Type;
        public string Symbol;
        public string[] Names;
        public DrawLayer Layer;
        public NoticeFilm Film;
        public NoticeFilm.Words[] Texts;
        public int Frame = -1;
        public Action<NoticeFilm.Words, Color?> Write;
    }

    readonly NativeSystemText lines;
    readonly List<Shown> shown = new();

    public SystemTextCanvas(NativeSystemText lines, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, lines, assets, art, image, missing)
    {
        this.lines = lines;
        Name = NodeName;
    }

    /// <summary>All the pictures of the lines.</summary>
    public static void Ask(NativePictures pics)
    {
        pics.Tracks(Root);
        foreach (var (type, clip, _) in Clips) NoticeFilm.Ask(pics, Root + "/" + clip, RulesOf(type));
    }

    protected override void Make()
    {
        // in the movie's own order, which line is over which
        foreach (var part in pics.Tracks(Root).Parts)
            foreach (var (type, clip, texts) in Clips)
            {
                if (clip != part.Name) continue;
                var line = new Shown { Type = type, Symbol = Root + "/" + clip, Names = texts, Layer = NewLayer() };
                Put(line.Layer, part.Frames[0].Xf);
                line.Write = type switch
                {
                    SystemTextController.Emergency => (w, _) => WriteEmergency(line, w),
                    SystemTextController.Letter => (w, _) => WriteLetter(line, w),
                    _ => (w, _) => Write(type, w),
                };
                RenderingServer.CanvasItemSetVisible(line.Layer.Id, false);
                shown.Add(line);
            }
    }

    protected override void Fill()
    {
        bool anew = lines.TakeAnew();
        foreach (var s in shown)
        {
            var line = lines.Of(s.Type);
            int frame = s.Type == SystemTextController.FieldName && lines.FieldNameHidden ? 0 : line.Frame - 1;
            if (anew) s.Film?.Renew();
            if (frame != s.Frame)
            {
                if (frame > 0 != s.Frame > 0) RenderingServer.CanvasItemSetVisible(s.Layer.Id, frame > 0);
                s.Frame = frame;
            }
            if (frame <= 0) continue;
            if (s.Film == null)
            {
                s.Film = new NoticeFilm(this, pics, s.Layer, s.Symbol, RulesOf(s.Type));
                s.Texts = Array.ConvertAll(s.Names, s.Film.Text);
            }
            s.Film.Show(frame);
            for (int i = 0; i < s.Texts.Length; i++) s.Texts[i]?.Say(i switch { 0 => line.Text, 1 => line.Before, _ => line.Oldest });
            s.Film.Write(s.Write);
        }
        lines.Drawn();
    }

    protected override bool GrowsByWrapping(PictureText t) => t.Style.Wrap;

    /// <summary>A field with the room its lines need at a larger text size.</summary>
    PictureText Roomy(PictureText t)
    {
        if (!LargeText || !t.Style.Wrap || !t.Style.Multiline) return t;
        var style = StyleOf(t);
        float high = TextSizePolicy.WrappedHeight(t.Rect.Size.X, t.Rect.Size.Y, t.Style.Size, style.Size / t.Style.Size, assets.LineRatios(style.FontClass).Height);
        return Taller(t, high - t.Rect.Size.Y);
    }

    void Write(int type, NoticeFilm.Words w)
    {
        // a field of one line makes a longer text smaller; the name of the field stands in the middle of its plate
        bool one = type is SystemTextController.Warning2 or SystemTextController.Info2;
        DrawRich(w.Layer, Roomy(w.Field), NativeSystemText.IsMarked(type) ? w.Text : Plain(w.Text), Vector2.Zero, null, middle: one || type == SystemTextController.FieldName, shrinks: one);
    }

    /// <summary>A row's width as the movie counts it: one that breaks at a space counts with that space.</summary>
    float RowWidth(PictureText field, RichText block, int row)
    {
        var line = block.Lines[row];
        bool broken = row + 1 < block.Count && line.To < block.Text.Length && block.Text[line.To] == ' ';
        return (float)FieldWidth(field, block.Text[line.From..(broken ? line.To + 1 : line.To)]);
    }

    void WriteLetter(Shown s, NoticeFilm.Words w)
    {
        Write(s.Type, w);
        var block = BlockOf(w.Field, Plain(w.Text));
        float start = block.Count == 0 ? 0 : (w.Field.Rect.Size.X - RowWidth(w.Field, block, 0)) / 2;
        Put(s.Film.Hole(LetterIcon), new Transform2D(0, new Vector2(start - LetterIconLead - LetterIconX, 0)));
    }

    void WriteEmergency(Shown s, NoticeFilm.Words w)
    {
        var block = BlockOf(w.Field, Plain(w.Text));
        float wide = FieldRim, high = block.Height + FieldRim;
        for (int i = 0; i < block.Count; i++) wide = Math.Max(wide, RowWidth(w.Field, block, i) + FieldRim);
        var place = new Vector2(EmergencyTextX, Math.Max(EmergencyTop, (EmergencyHigh - high) / 2));
        DrawBlock(w.Layer, w.Field, block, place - w.At - w.Field.Rect.Position);
        // the box is at the left end of its band in the layout
        Put(s.Film.Hole(EmergencyBox), new Transform2D(0, new Vector2((EmergencyBand - EmergencyTextX - wide) / 2, 0)));
    }
}
