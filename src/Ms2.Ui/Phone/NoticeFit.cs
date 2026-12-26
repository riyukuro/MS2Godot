using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Phone;

/// <summary>A line's type and clip; how far it is off the screen's middle; the units from the movie's top to the first text line's;
/// the lines a text may take before it goes over the parts beside it. <c>Middle</c>: the text is centred on its art, so it grows both
/// ways. <c>Small</c>: the letters of a text of two lines, where the art leaves the height of one.
/// <c>Swell</c>: how much larger the line's own movement draws it at its widest.
/// Measured in the movie; the client's own offsets show as crooked once the lines are this large.</summary>
public readonly record struct NoticeKind(int Type, string Clip, double Off, double Top, int Lines = 2, bool Middle = false, bool Fixed = false, double Small = 1, float Swell = 1);

/// <summary>A text as it is fitted: its field's box beside the field's home, the size of its letters there, and the rows it takes
/// beyond one. In units: the height of its rows, 0 without a text; how far under the line's place they begin.</summary>
public readonly record struct NoticeText(RectD Box, double Size, int Extra = 0, double High = 0, double Down = 0);

/// <summary>Port extension, not in the client: how the notice lines fit a phone, the same for the movie's own fields
/// (<see cref="PhoneNotices"/>) and for the lines the engine draws (<see cref="NativePhoneNotices"/>).</summary>
public static class NoticeFit
{
    /// <summary>The lines in the movie's order from the client's ShowMessage types, and which of them give way.</summary>
    public static readonly NoticeKind[] Kinds =
    [
        new(SystemTextController.Warning, "m_gameWarnMessage", 0, 129),
        new(SystemTextController.Warning2, "m_gameWarnMessage2", 24, 173, Middle: true),
        new(SystemTextController.Info, "m_gameInfoMessage", 0, 39),
        new(SystemTextController.Info2, "m_gameInfoMessage2", 24, 173, Middle: true),
        new(SystemTextController.Quest, "m_questMessage", -10, -3, Lines: 1),
        new(SystemTextController.Gm, "m_gmMessage", -10, 163),
        new(SystemTextController.Letter, "m_letterMessage", 0, 95, Swell: 1.09f),
        new(SystemTextController.Interact, "m_interactMessage", 0, 42, Small: .78),
        new(SystemTextController.GuildMegaphone, "m_guildMegaphoneMessage", 0, 230),
        new(SystemTextController.AiWarning, "m_aiWarningMessage", 0, 260),
        new(SystemTextController.FieldName, "m_fieldMessage", -5, 14, Fixed: true),
        new(SystemTextController.Emergency, "m_emergency", 0, 0, Fixed: true),
    ];
    /// <summary>The lines that give way to each other, from the lowest on the screen to the highest.</summary>
    internal static readonly int[] FromBelow = Enumerable.Range(0, Kinds.Length).Where(i => !Kinds[i].Fixed).OrderByDescending(i => Kinds[i].Top).ToArray();
    /// <summary>The units between two of them.</summary>
    internal const double Between = 4;
    /// <summary>The movie's width, and what the emergency line's art covers of it.</summary>
    internal const double MovieWidth = 1920, EmergencyWidth = 1900;
    const int Rows = 2;
    /// <summary>The smallest a text's letters get so that its words fill two lines anew.</summary>
    const double Smallest = .7;
    /// <summary>The smallest they get to stay between the parts of the HUD beside them: no smaller than the chat's.</summary>
    const double Beside = .88;

    /// <summary>Fits a text whose field is at <paramref name="home"/>, with rows <paramref name="line"/> high.</summary>
    /// <param name="older">It stands above the line's newest text, <paramref name="below"/> rows further up than the client has it.</param>
    /// <param name="tail">The empty rows at the text's end: the movie hands a line on as html, whose paragraph leaves one.</param>
    /// <param name="rows">The rows the text takes in a field like that, the empty ones with them.</param>
    internal static NoticeText Fit(in NoticeKind kind, in NoticeRoom room, RectD home, double line, bool older, int below, int tail, bool empty, Func<NoticeText, int> rows, double smallest = Smallest)
    {
        double size = 1, high = Math.Max(home.H, (Rows + tail) * line + 4), scale = room.Scale;
        float widest = room.Widest / kind.Swell, half = Math.Min(room.Half, widest);
        int now = Count();
        // a little smaller rather than over the parts beside it; a text that is too long for that goes over them at its full size
        if (kind.Lines == Rows && half < widest) while (now > Rows && size > Beside) { size = Math.Max(Beside, size - .05); now = Count(); }
        if (now > kind.Lines) { (half, size) = (widest, 1); now = Count(); }
        // one line needs letters less small than two: the first size that makes one
        while (now > 1 && size > kind.Small) { size = Math.Max(kind.Small, size - .02); now = Count(); }
        while (now > Rows && size > smallest) { size -= .05; now = Count(); }
        int extra = Math.Clamp(now, 1, Rows) - 1;
        double letters = empty ? 0 : (extra + 1) * line * size;
        // an older line ends where the new one begins, so one of two lines goes up
        double at = kind.Middle ? (home.H - high * size) / 2
            : kind.Small < 1 ? (line - Math.Min(now, Rows) * line * size) / 2
            : older ? -(extra + below) * line * size : 0;
        return new(Box(at), size, extra, letters, kind.Middle || kind.Small == 1 ? 0 : (line - letters) / 2);

        int Count() => rows(new(Box(0), size)) - tail;
        RectD Box(double down)
        {
            double wide = half * 2 / scale;
            return new(home.X + (home.W - wide) / 2, home.Y + down, wide, high * size);
        }
    }

    /// <summary>The announcement over all windows, which stands by itself: up to two rows from its field's top down.
    /// Its letters are twice as large as a line's, so a long text may have half of them.</summary>
    /// <param name="rows">The rows the text takes in a field like that.</param>
    public static NoticeText Announcement(in NoticeRoom room, RectD home, double line, bool empty, Func<NoticeText, int> rows) =>
        Fit(new NoticeKind(0, "", 0, 0), room, home, line, false, 0, 0, empty, rows, .5);

    /// <summary>Where the announcement at <paramref name="x"/>, <paramref name="y"/> of the stage is drawn.</summary>
    public static Touch.FitPlace AnnouncementPlace(in NoticeRoom room, double x, double y) =>
        new(room.Scale, (float)(room.Middle - (x + NativeTopLayerNotify.Room.W / 2) * room.Scale), (float)(room.Top - y * room.Scale));

    /// <summary>The units the lines leave free between the movie's top and what they stay above.</summary>
    internal static double Spare(in NoticeRoom room) => (room.Bottom - room.Top) / room.Scale + NoticeRoom.Above;

    /// <summary>The emergency line's size and place: its art stays between the edges.</summary>
    internal static (double X, double Size) Emergency(in NoticeRoom room, double x)
    {
        double size = Math.Min(1, room.Widest * 2 / room.Scale / EmergencyWidth);
        return (MovieWidth / 2 - (MovieWidth / 2 - x) * size, size);
    }

    /// <summary>Where a movie at the stage's corner is drawn.</summary>
    internal static Touch.FitPlace Place(in NoticeRoom room, double x, double y) =>
        new(room.Scale, (float)(room.Middle - (x + MovieWidth / 2) * room.Scale), (float)(room.Top - y * room.Scale));
}

/// <summary>Where a line's letters begin and end, in units under the movie's top, and how far it is raised.</summary>
sealed class NoticeHeight
{
    public double First { get; private set; }
    public double Last { get; private set; }
    double up, foot, first, last, older;
    int upRoom;

    /// <summary>What the line takes of the height with the room to the next one.</summary>
    public double Takes => Last > First ? Last - First + NoticeFit.Between : 0;

    /// <summary>The line is off the screen: the next one begins anew.</summary>
    public void Gone() => First = Last = up = 0;

    public void Begin() => (first, last, older, foot) = (double.MaxValue, double.MinValue, 0, double.MinValue);

    /// <summary>One of the line's texts while it stands still. A text that leaves goes over to the field of an older one: its place
    /// stays the one it had.</summary>
    /// <param name="seen">Its field is on the screen and has letters.</param>
    public void Add(in NoticeKind kind, double homeHigh, in NoticeText text, bool isOlder, bool seen)
    {
        foot = Math.Max(foot, kind.Middle ? kind.Top + (homeHigh + text.Box.H) / 2 : kind.Top + text.Box.H);
        if (!seen || text.High <= 0) return;
        if (isOlder) { older += text.High; return; }
        double begins = kind.Middle ? kind.Top + (homeHigh - text.High) / 2 : kind.Top + text.Down;
        (first, last) = (Math.Min(first, begins), Math.Max(last, begins + text.High));
    }

    public void End()
    {
        if (last > first) (First, Last) = (first - older, last);
    }

    /// <summary>How far the line goes up where the screen has less room: from the buttons, and until it ends above
    /// <paramref name="free"/>, where the line under it begins; that becomes where it begins itself. Raised once, it stays there
    /// until it is gone, also when the line under it goes first.</summary>
    /// <param name="rooms">The number of the room it is raised in.</param>
    /// <param name="spare">The units the lines leave free: as much of its box's height a line keeps from the buttons, as it rises from there.</param>
    public double Raise(in NoticeRoom room, int rooms, ref double free, double spare)
    {
        if (Last <= First) return 0;
        double rise = Math.Max(0, Last + Math.Min(Math.Max(Last, foot) - Last, spare) - (room.Bottom - room.Top) / room.Scale);
        // not over the upper edge: with more lines than the screen holds the uppermost overlap
        rise = Math.Max(rise, Math.Min(Last - free, First + NoticeRoom.Above));
        if (upRoom == rooms) rise = Math.Max(rise, up);
        (up, upRoom) = (rise, rooms);
        free = Math.Min(free, First - rise - NoticeFit.Between);
        return rise;
    }
}
