using Godot;
using Ms2.Ui.Accessibility;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The system lines, drawn from <see cref="NativeSystemText"/>: each line is a clip of the player's own movie file
/// (<see cref="NoticeFilm"/>), made when it shows for the first time. While no line shows nothing is drawn and nothing runs.
/// </summary>
public sealed partial class SystemTextCanvas : NativeWindowCanvas, INoticeLetters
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
        /// <summary>Where the client has the line, and where it is now.</summary>
        public Transform2D Home, Place;
        public NoticeFilm Film;
        public NoticeFilm.Words[] Texts;
        public int Frame = -1;
        public Action<NoticeFilm.Words, Color?> Write;
        /// <summary>How far the part the canvas moves is from its place in the layout.</summary>
        public Vector2 Moved;
    }

    readonly NativeSystemText lines;
    readonly List<Shown> shown = new();
    readonly NativePhoneNotices phone;

    public SystemTextCanvas(NativeSystemText lines, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, lines, assets, art, image, missing)
    {
        this.lines = lines;
        phone = new NativePhoneNotices(lines, this);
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
                var line = new Shown { Type = type, Symbol = Root + "/" + clip, Names = texts, Layer = NewLayer(), Home = part.Frames[0].Xf, Place = part.Frames[0].Xf };
                Put(line.Layer, line.Home);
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
        if (anew) phone.Renew();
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
        }
        if (lines.PhoneRoom is { } room) phone.Fit(room);
        foreach (var s in shown)
        {
            if (s.Frame <= 0) continue;
            Stand(s);
            for (int i = 0; lines.PhoneRoom != null && NativePhoneNotices.IsFitted(s.Type) && i < s.Texts.Length; i++)
            {
                phone.Of(s.Type, i, out bool changed);
                if (changed) s.Texts[i]?.Renew();
            }
            s.Film.Write(s.Write);
        }
        lines.Drawn();
    }

    /// <summary>The line in the client's place, or in the one a phone has for it.</summary>
    void Stand(Shown s)
    {
        var place = s.Home;
        if (lines.PhoneRoom != null)
        {
            var (x, y, size) = phone.ClipOf(s.Type, s.Home.Origin.X, s.Home.Origin.Y);
            place = new(s.Home.X * (float)size, s.Home.Y * (float)size, new((float)x, (float)y));
        }
        if (place == s.Place) return;
        s.Place = place;
        Put(s.Layer, place);
    }

    Shown Of(int type)
    {
        foreach (var s in shown) if (s.Type == type) return s;
        return null;
    }

    int INoticeLetters.Texts(int type) => Of(type).Texts.Length;

    (Ms2.Avm2.Flash.RectD Home, double Line, int Tail) INoticeLetters.Field(int type, int text)
    {
        var w = Of(type).Texts[text];
        var (r, style) = (w.Field.Rect, StyleOf(w.Field));
        var block = BlockOf(w.Field, Html(type, w.Text));
        return (new(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y), Ms2.Avm2.Flash.TextMeasure.LineHeight(style.FontClass, style.Size, style.Leading ?? 0), block.Text.Length > 0 && block.Text[^1] is '\n' or '\r' ? 1 : 0);
    }

    int INoticeLetters.Rows(int type, int text, NoticeText at)
    {
        var w = Of(type).Texts[text];
        return BlockOf(w.Field with { Rect = new(Vector2.Zero, new((float)(at.Box.W / at.Size), 0)), Style = w.Field.Style.Wrapped() }, Html(type, w.Text)).Count;
    }

    static string Html(int type, string text) => NativeSystemText.IsMarked(type) ? text : Plain(text);

    /// <summary>On a phone the lines as a whole grow with the text size option, so their letters are not made larger once more.</summary>
    protected override PaintStyle StyleOf(PictureText t) => lines.PhoneRoom != null ? t.Style : base.StyleOf(t);

    protected override bool GrowsByWrapping(PictureText t) => t.Style.Wrap;

    void Write(int type, NoticeFilm.Words w)
    {
        if (FittedOf(type, w) is { } fitted)
        {
            DrawRich(w.Layer, fitted, Html(type, w.Text), Vector2.Zero, shrinks: true);
            return;
        }
        // a field of one line makes a longer text smaller; the name of the field stands in the middle of its plate
        bool one = type is SystemTextController.Warning2 or SystemTextController.Info2;
        // the movie cuts the rows its field has no room for: here the whole text is drawn smaller, but beside the letter its picture keeps the size
        var field = Roomy(w.Field);
        string html = Html(type, w.Text);
        bool rows = ShrinksRows(type, w.Field) && LosesRows(field, html);
        DrawRich(w.Layer, field, html, Vector2.Zero, null, middle: one || type == SystemTextController.FieldName, shrinks: one || rows, freely: rows);
    }

    static bool ShrinksRows(int type, PictureText field) => field.Style.Wrap && type is not (SystemTextController.Letter or SystemTextController.FieldName);

    /// <summary>A text's field as a phone has it, null for the client's.</summary>
    PictureText? FittedOf(int type, NoticeFilm.Words w)
    {
        if (lines.PhoneRoom == null || !NativePhoneNotices.IsFitted(type)) return null;
        var at = phone.Of(type, Array.IndexOf(Of(type).Texts, w), out _);
        return w.Field with
        {
            Rect = new((float)at.Box.X, (float)at.Box.Y, (float)at.Box.W, (float)at.Box.H), Scale = new((float)at.Size, (float)at.Size), Style = w.Field.Style.Wrapped(),
        };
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
        var field = FittedOf(s.Type, w) ?? w.Field;
        var own = field with { Rect = new(Vector2.Zero, field.Rect.Size / field.Scale), Scale = Vector2.One };
        var block = BlockOf(own, Plain(w.Text));
        float start = block.Count == 0 ? 0 : (own.Rect.Size.X - RowWidth(own, block, 0)) / 2;
        s.Moved = new(field.Rect.Position.X - w.Field.Rect.Position.X + start * field.Scale.X - LetterIconLead - LetterIconX, 0);
        Put(s.Film.Hole(LetterIcon), new Transform2D(0, s.Moved));
    }

    void WriteEmergency(Shown s, NoticeFilm.Words w)
    {
        var block = BlockOf(w.Field, Plain(w.Text));
        float wide = FieldRim, high = block.Height + FieldRim;
        for (int i = 0; i < block.Count; i++) wide = Math.Max(wide, RowWidth(w.Field, block, i) + FieldRim);
        var place = new Vector2(EmergencyTextX, Math.Max(EmergencyTop, (EmergencyHigh - high) / 2));
        DrawBlock(w.Layer, w.Field, block, place - w.At - w.Field.Rect.Position);
        // the box is at the left end of its band in the layout
        s.Moved = new((EmergencyBand - EmergencyTextX - wide) / 2, 0);
        Put(s.Film.Hole(EmergencyBox), new Transform2D(0, s.Moved));
    }

    /// <summary>A text with letters as it stands on the screen: the rows it takes, in the canvas's units the box around them and the
    /// size of the letters, how much of them shows, whether the field holds them all, and whether they are smaller for it than the movie's,
    /// which would leave rows out.</summary>
    internal readonly record struct Standing(int Type, int Text, string Said, int Rows, Rect2 Box, float Letters, float Alpha, bool Whole, bool Spared);

    /// <summary>For the checks: all texts that show.</summary>
    internal IEnumerable<Standing> Now()
    {
        foreach (var s in shown)
        {
            if (s.Frame <= 0) continue;
            for (int i = 0; i < s.Texts.Length; i++)
            {
                if (s.Texts[i] is not { Text.Length: > 0 } w || s.Film.PlaceOf(w) is not { } place) continue;
                var field = FittedOf(s.Type, w) ?? w.Field;
                var own = field.Rect.Size / field.Scale;
                bool fitted = lines.PhoneRoom != null && NativePhoneNotices.IsFitted(s.Type), rows = !fitted && s.Type != SystemTextController.Emergency && ShrinksRows(s.Type, field);
                bool one = s.Type is SystemTextController.Warning2 or SystemTextController.Info2;
                if (rows || one && !fitted) own = Roomy(field).Rect.Size / field.Scale;
                var home = field with { Rect = new(Vector2.Zero, own), Scale = Vector2.One };
                string html = Html(s.Type, w.Text);
                rows = rows && LosesRows(home, html);
                var (block, smaller) = LaidOut(home, html, fitted || one || rows, rows);
                var drawn = new Vector2(block.Width, block.Height) * smaller;
                var size = drawn * field.Scale;
                var at = field.Rect.Position + new Vector2((field.Rect.Size.X - size.X) / 2, 2 * field.Scale.Y);
                if (s.Type == SystemTextController.Emergency) at = new Vector2(EmergencyTextX, Math.Max(EmergencyTop, (EmergencyHigh - block.Height - FieldRim) / 2)) - w.At + s.Moved;
                else if (field.Scale == Vector2.One && lines.PhoneRoom != null && !NativePhoneNotices.IsFitted(s.Type)) at.Y = field.Rect.GetCenter().Y - size.Y / 2;
                var way = s.Place * place.Xf;
                var box = way * new Rect2(at, size);
                yield return new(s.Type, i, w.Text, block.Count, box, StyleOf(field).Size * smaller * field.Scale.Y * way.Y.Length(), place.Alpha,
                    // the emergency line's field grows with its text, inside its band; the others draw the rows they have the height for
                    drawn.X <= own.X - 3.9f && (s.Type == SystemTextController.Emergency ? drawn.Y <= EmergencyHigh - 3.9f : block.WholeLines((own.Y - 4) / smaller) == block.Count), rows);
            }
        }
    }
}
