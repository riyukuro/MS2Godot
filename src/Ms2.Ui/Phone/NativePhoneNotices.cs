using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Phone;

/// <summary>What the drawing knows of the letters of a line's texts (0 the newest).</summary>
public interface INoticeLetters
{
    /// <summary>The texts the line has room for.</summary>
    int Texts(int type);
    /// <summary>A text's field in the layout, the height of a row, and the empty rows its text ends with.</summary>
    (RectD Home, double Line, int Tail) Field(int type, int text);
    /// <summary>The rows the text takes in a field like that.</summary>
    int Rows(int type, int text, NoticeText at);
}

/// <summary>
/// Port extension, not in the client: the notice lines the engine draws, on a phone: larger, each text with the width the screen has
/// for it and two rows of height (<see cref="NoticeFit"/>). Nothing is fitted or allocated while no text and no size changes.
/// </summary>
public sealed class NativePhoneNotices(NativeSystemText lines, INoticeLetters letters)
{
    sealed class Text
    {
        public string Said;
        public int Room, Below;
        public double Home;
        public NoticeText Now;
        public bool Changed;
    }

    sealed class Fitted
    {
        public readonly Text[] Texts = [new(), new(), new()];
        public readonly NoticeHeight Height = new();
        public double Up;
    }

    readonly Fitted[] all = Array.ConvertAll(NoticeFit.Kinds, _ => new Fitted());
    NoticeRoom room;
    int rooms;

    /// <summary>A line with a text is on the screen.</summary>
    public static bool Showing(NativeSystemText of)
    {
        foreach (var kind in NoticeFit.Kinds) if (of.Shows(kind.Type)) return true;
        return false;
    }

    /// <summary>Where the stage goes on the screen; the lines stand at (<paramref name="x"/>, <paramref name="y"/>) on it.</summary>
    public static Touch.FitPlace Place(in NoticeRoom room, double x, double y) => NoticeFit.Place(room, x, y);

    static string Said(NativeSystemText.Line line, int text) => text switch { 0 => line.Text, 1 => line.Before, _ => line.Oldest };

    /// <summary>The letters are measured anew: the font or the screen's pixels changed.</summary>
    public void Renew() => rooms++;

    /// <summary>Fits the lines that show into <paramref name="now"/>.</summary>
    public void Fit(in NoticeRoom now)
    {
        if (room != now) { room = now; rooms++; }
        double free = double.MaxValue, spare = NoticeFit.Spare(room);
        for (int i = 0; i < all.Length; i++)
        {
            ref readonly var kind = ref NoticeFit.Kinds[i];
            var line = lines.Of(kind.Type);
            if (!lines.Shows(kind.Type)) { all[i].Height.Gone(); all[i].Up = 0; continue; }
            if (kind.Fixed) continue;
            Fit(all[i], kind, line);
            spare -= all[i].Height.Takes;
        }
        foreach (int i in NoticeFit.FromBelow)
            if (lines.Shows(NoticeFit.Kinds[i].Type)) all[i].Up = all[i].Height.Raise(room, rooms, ref free, Math.Max(0, spare));
    }

    void Fit(Fitted f, in NoticeKind kind, NativeSystemText.Line line)
    {
        f.Height.Begin();
        for (int i = 0, n = letters.Texts(kind.Type); i < n; i++)
        {
            var t = f.Texts[i];
            string said = Said(line, i);
            // what the line under it takes beyond one row; the newest text is the lowest
            int below = i == 2 ? f.Texts[1].Now.Extra : 0;
            if (t.Room != rooms || t.Said != said || t.Below != below)
            {
                (t.Room, t.Said, t.Below, t.Changed) = (rooms, said, below, true);
                var (home, high, tail) = letters.Field(kind.Type, i);
                int type = kind.Type, text = i;
                t.Home = home.H;
                t.Now = NoticeFit.Fit(kind, room, home, high, i > 0, below, tail, said.Length == 0, at => letters.Rows(type, text, at));
            }
            f.Height.Add(kind, t.Home, t.Now, i > 0, said.Length > 0);
        }
        f.Height.End();
    }

    /// <summary>How a text of a line lies; <paramref name="changed"/>: not as it did when last asked.</summary>
    public NoticeText Of(int type, int text, out bool changed)
    {
        var t = all[IndexOf(type)].Texts[text];
        (changed, t.Changed) = (t.Changed, false);
        return t.Now;
    }

    /// <summary>Where a line's clip goes that the client has at (<paramref name="x"/>, <paramref name="y"/>), and its size.</summary>
    public (double X, double Y, double Size) ClipOf(int type, double x, double y)
    {
        int i = IndexOf(type);
        if (type == SystemTextController.Emergency)
        {
            var (at, size) = NoticeFit.Emergency(room, x);
            return (at, y, size);
        }
        return (x - NoticeFit.Kinds[i].Off, y - all[i].Up, 1);
    }

    /// <summary>The line's texts are fitted; the others stand in the fields they have.</summary>
    public static bool IsFitted(int type) => !NoticeFit.Kinds[IndexOf(type)].Fixed;

    static int IndexOf(int type)
    {
        for (int i = 0; i < NoticeFit.Kinds.Length; i++) if (NoticeFit.Kinds[i].Type == type) return i;
        throw new ArgumentOutOfRangeException(nameof(type));
    }
}
