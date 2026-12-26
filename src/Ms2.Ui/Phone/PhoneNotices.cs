using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Phone;

/// <summary>What a phone's screen leaves the notice lines, in pixels: the pixels of a stage unit, the middle they are centred on, the
/// top of their movie, the lowest pixel a line may cover, and how far a line reaches to each side: between the parts of the HUD at the
/// upper edge, and at most.</summary>
public readonly record struct NoticeRoom(float Scale, float Middle, float Top, float Bottom, float Half, float Widest)
{
    /// <summary>The pixels of a unit on a screen of the reference height: the movie's smallest letters (18, a quest's line) become the
    /// size of the phone chat's lines, the red line's (24) larger than the open chat's.</summary>
    const double UnitAtReference = 1.89;
    /// <summary>The units the older quest lines stand above the movie's top.</summary>
    internal const double Above = 54;

    /// <param name="pcScale">The client's own scale: the lines never get smaller than on a PC.</param>
    /// <param name="over">The lowest pixel of what hangs from the upper edge (a boss's bar, a banner), 0 for nothing.</param>
    /// <param name="floor">The highest pixel of what the lines must stay above: the buttons, the keyboard.</param>
    /// <param name="left">The right edge of what stands at the left of the upper half, <paramref name="right"/> the other side's left edge.</param>
    public static NoticeRoom Of(PhoneScreen screen, double textScale, float pcScale, float over, float floor, float left, float right)
    {
        double k = PhoneMetrics.ScaleFor(screen, 0);
        float scale = (float)Math.Max(pcScale, UnitAtReference * k * Math.Clamp(textScale, 1, 2));
        float gap = (float)(16 * k), middle = screen.Width * .5f, top = (float)(Above * scale + screen.Top + gap * .5);
        float widest = middle - Math.Max(screen.Left, screen.Right) - (float)(PhoneMetrics.ReferenceEdge * k);
        float half = Math.Min(middle - left, right - middle) - gap;
        return new(scale, middle, over > 0f ? Math.Max(top, over + gap + (float)(Above * scale)) : top,
            Math.Min(floor, screen.Height - screen.Bottom) - gap, Math.Clamp(half, widest * .4f, widest), widest);
    }

    /// <summary>The room of the announcement over all windows, whose letters (48) are large enough in the client's own scale: where the
    /// client has it, a tenth of the height down, or under what hangs there.</summary>
    public NoticeRoom Announcement(PhoneScreen screen, double textScale, float pcScale, float over)
    {
        float gap = (float)(16 * PhoneMetrics.ScaleFor(screen, 0));
        return this with { Scale = (float)(pcScale * Math.Clamp(textScale, 1, 2)), Top = Math.Max(Math.Max(screen.Height * .1f, screen.Top + gap * .5f), over > 0f ? over + gap : 0f) };
    }
}

/// <summary>
/// Port extension, not in the client: the lines of the notice movie (uisystemtext) on a phone. The movie is drawn larger, and each text
/// gets the width the screen has for it and two lines of height; a text too long for that is made smaller, not cut. The look, the
/// movements and the times stay the movie's. <see cref="Restore"/> puts everything back. Runs each frame: nothing is set or
/// allocated while no text and no size changes.
/// </summary>
public sealed class PhoneNotices
{
    static readonly NoticeKind[] Kinds = NoticeFit.Kinds;

    sealed class Clip
    {
        public AsMovieClip At;
        public double X, Y;
        public readonly List<Line> Lines = new(3);
        public readonly NoticeHeight Height = new();
    }

    /// <summary>A text field with what the client gave it.</summary>
    sealed class Line
    {
        public AsTextField Field;
        public AsDisplayObject Icon;
        public RectD Home;
        public NoticeText Now;
        public bool Wrap, Multiline;
        public string Fit, Text;
        public double IconX, IconLead;
        public int Room, Below;
        public bool Older;
    }

    readonly Clip[] clips = new Clip[Kinds.Length];
    AsContainer movie;
    NoticeRoom room;
    int rooms;

    /// <summary>A line with a text is on the screen.</summary>
    public bool Showing { get; private set; }

    /// <summary>No line is on the screen: there is nothing to fit, and the screen need not be asked for its room.</summary>
    public bool Idle(AsContainer entity)
    {
        if (entity != movie) Take(entity);
        Showing = false;
        bool idle = true;
        foreach (var c in clips) if (c != null && Seen(c)) idle = false;
        return idle;
    }

    /// <summary>The clip shows letters. One that has ended goes back to its first frame, or stays at its last with all of it faded out.</summary>
    static bool Seen(Clip c)
    {
        if (c.At.Frame > 0 && Letters(c.At)) return true;
        c.Height.Gone();
        return false;
    }

    static bool Letters(AsDisplayObject of)
    {
        if (!of.IsVisible || of.alpha <= 0) return false;
        if (of is AsTextField f) return f.Text.Length > 0;
        if (of is AsContainer c)
            for (int i = 0; i < c.Children.Count; i++) if (Letters(c.Children[i])) return true;
        return false;
    }

    /// <summary>Fits the lines that show into <paramref name="now"/> and tells where the movie is drawn.</summary>
    public FitPlace Place(AsContainer entity, in NoticeRoom now)
    {
        if (entity != movie) Take(entity);
        if (room != now) { room = now; rooms++; }
        Showing = false;
        // lines of two rows, or raised from the buttons, would stand in the line above: each ends where the one under it begins
        double free = double.MaxValue, spare = NoticeFit.Spare(room);
        for (int i = 0; i < clips.Length; i++)
        {
            if (clips[i] is not { } c || !Seen(c)) continue;
            Showing = true;
            OwnSize(c.At, true);
            if (Kinds[i].Fixed) { Put(c, Kinds[i], ref free, 0); continue; }
            Texts(c.At, c, Kinds[i], false, 0);
            Reach(c, Kinds[i]);
            spare -= c.Height.Takes;
        }
        foreach (int i in NoticeFit.FromBelow)
            if (clips[i] is { } c && Seen(c)) Put(c, Kinds[i], ref free, Math.Max(0, spare));
        return NoticeFit.Place(room, entity.x, entity.y);
    }

    /// <summary>The client's sizes and places again.</summary>
    public void Restore()
    {
        foreach (var c in clips)
        {
            if (c == null) continue;
            (c.At.x, c.At.y, c.At.scaleX, c.At.scaleY) = (c.X, c.Y, 1, 1);
            foreach (var l in c.Lines)
            {
                l.Field.scaleX = l.Field.scaleY = 1;
                (l.Field.Box, l.Field.wordWrap, l.Field.multiline, l.Field.TextAutoSize) = (l.Home, l.Wrap, l.Multiline, l.Fit);
                if (l.Icon != null) l.Icon.x = l.IconLead + l.Home.X + 2 + l.Field.getLineMetrics(0).x;
            }
        }
        if (movie != null) OwnSize(movie, false);
        Array.Clear(clips);
        movie = null;
        Showing = false;
    }

    void Take(AsContainer entity)
    {
        if (movie != null) Array.Clear(clips);
        movie = entity;
        for (int i = 0; i < Kinds.Length; i++)
            if (Child(entity, Kinds[i].Clip) is AsMovieClip at) clips[i] = new Clip { At = at, X = at.x, Y = at.y };
    }

    static AsDisplayObject Child(AsContainer of, string name)
    {
        for (int i = 0; i < of.Children.Count; i++) if (of.Children[i].InstanceName == name) return of.Children[i];
        return null;
    }

    /// <summary>The movie as a whole grows with the text size option, so the view does not enlarge its letters once more
    /// (<paramref name="on"/>).</summary>
    static void OwnSize(AsContainer of, bool on)
    {
        for (int i = 0; i < of.Children.Count; i++)
        {
            if (of.Children[i] is AsTextField f) f.HasChosenSize = on;
            else if (of.Children[i] is AsContainer c) OwnSize(c, on);
        }
    }

    static void Reach(Clip c, in NoticeKind kind)
    {
        c.Height.Begin();
        foreach (var l in c.Lines) c.Height.Add(kind, l.Home.H, l.Now, l.Older, l.Field.Parent != null && l.Field.Text.Length > 0);
        c.Height.End();
    }

    /// <summary>The clip off the client's place where the screen has less room: up from the buttons and from the line under it, and
    /// the emergency line's art between the edges.</summary>
    void Put(Clip c, in NoticeKind kind, ref double free, double spare)
    {
        double x = c.X - kind.Off, y = c.Y, size = 1;
        if (kind.Type == SystemTextController.Emergency) (x, size) = NoticeFit.Emergency(room, c.X);
        else if (!kind.Fixed) y -= c.Height.Raise(room, rooms, ref free, spare);
        if (c.At.x != x) c.At.x = x;
        if (c.At.y != y) c.At.y = y;
        if (Math.Abs(c.At.scaleX - size) > 1e-6) c.At.scaleX = c.At.scaleY = size;
    }

    /// <summary>Every text of a clip. A clip with older lines above the new one has them in step2 and, above that, step3:
    /// <paramref name="below"/> is what the line under it takes beyond one.</summary>
    void Texts(AsContainer of, Clip c, in NoticeKind kind, bool older, int below)
    {
        for (int i = 0; i < of.Children.Count; i++)
        {
            if (of.Children[i] is AsTextField f) Fit(f, of, c, kind, older, below);
            else if (of.Children[i] is AsContainer inner) Texts(inner, c, kind, older || inner.InstanceName is "step2" or "step3", inner.InstanceName == "step3" ? Extra(of, c, kind) : below);
        }
    }

    int Extra(AsContainer of, Clip c, in NoticeKind kind)
    {
        if (Child(of, "step2") is not AsContainer next) return 0;
        Texts(next, c, kind, true, 0);
        for (int i = 0; i < c.Lines.Count; i++) if (c.Lines[i].Field.Parent == next) return c.Lines[i].Now.Extra;
        return 0;
    }

    void Fit(AsTextField f, AsContainer beside, Clip c, in NoticeKind kind, bool older, int below)
    {
        Line l = null;
        for (int i = 0; i < c.Lines.Count && l == null; i++) if (c.Lines[i].Field == f) l = c.Lines[i];
        if (l == null)
        {
            // the timeline made the field again: the one before is gone
            for (int i = c.Lines.Count - 1; i >= 0; i--) if (c.Lines[i].Field.Parent == null) c.Lines.RemoveAt(i);
            c.Lines.Add(l = new Line { Field = f, Home = f.Box, Wrap = f.wordWrap, Multiline = f.multiline, Fit = f.TextAutoSize, Icon = Child(beside, "icon"), IconX = double.NaN });
        }
        bool icon = l.Icon != null && l.Icon.x != l.IconX;
        if (l.Room == rooms && l.Text == f.Text && l.Below == below && !icon) return;
        // the movie put the icon beside the first line as if the field began at its home
        if (icon) l.IconLead = l.Icon.x - l.Home.X - 2 - f.getLineMetrics(0).x;
        (l.Room, l.Text, l.Below) = (rooms, f.Text, below);
        (f.wordWrap, f.multiline, f.TextAutoSize) = (true, true, "shrink");
        int tail = f.Text.Length > 0 && f.Text[^1] is '\n' or '\r' ? 1 : 0;
        l.Older = older;
        l.Now = NoticeFit.Fit(kind, room, l.Home, TextMeasure.LineHeight(f.FontClass, f.FontSize, f.Leading), older, below, tail, f.Text.Length <= tail, t => { Set(f, t); return f.numLines; });
        Set(f, l.Now);
        if (l.Icon != null) l.Icon.x = l.IconX = l.IconLead + l.Now.Box.X + (2 + f.getLineMetrics(0).x) * l.Now.Size;
    }

    static void Set(AsTextField f, in NoticeText t)
    {
        // the field's own scale turns about its corner, not about its box
        f.scaleX = f.scaleY = t.Size;
        f.Box = new RectD(t.Box.X / t.Size, t.Box.Y / t.Size, t.Box.W / t.Size, t.Box.H / t.Size);
    }
}
