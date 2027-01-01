using System.Reflection;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// The lines and notices over the field drawn natively beside the movies' (res://tests/notice_look.tscn): the offline HUD says the
/// same in both modes, stepped by one clock, and the whole picture is compared in the same frames. <c>-- --out DIR</c> gets a picture
/// per case (the movie's, ours, the difference). Quits with 1 when more than <c>--allow N</c> pixels (60) of a case differ clearly or
/// an edge of what is drawn stands more than a pixel off (<c>--only a,b</c>: cases whose name starts so).
/// <c>--cost</c> compares no pictures: it writes what a notice costs the main thread in both forms, and is 1 when ours costs more
/// than the movie or does anything at all while nothing shows.
/// </summary>
public partial class NoticeLookCheck : Node
{
    public override void _Ready()
    {
        Ui.Native.LetterLine.AsTheMovies = true;
        GetTree().Root.Size = new Vector2I(1280, 720);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new NoticeLookDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class NoticeLookDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const double Frame = 1000.0 / 60;
    long seconds = 5000;     // the server's, for the ticker
    static readonly Color Back = new(0.45f, 0.55f, 0.4f);
    readonly ulong startMs = Time.GetTicksMsec();
    HudScene hud;
    double tick = 1_000_000;
    int wait, failures;
    bool started;

    static object Get(object o, string name) => o.GetType().GetField(name, Private)?.GetValue(o);
    static string Arg(string name)
    {
        var a = OS.GetCmdlineUserArgs();
        int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
    }
    static bool Asked(string name) => Arg("--only") is not { } only || only.Split(',').Any(name.StartsWith);

    static void Say(string s) => GD.Print("notice look: " + s);
    void Fail(string what) { failures++; Say("FAIL " + what); }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 900_000) { Fail("timed out"); GetTree().Quit(1); SetProcess(false); return; }
        if (started || GetTree().CurrentScene is not HudScene h || !Field.LoadComplete || ++wait < 30) return;
        hud = h;
        started = true;
        _ = Guarded();
    }

    async Task Guarded()
    {
        try { await Run(); }
        catch (Exception e) { Fail(e.ToString()); }
        if (Ms2Godot.Ui.Native.NativePictures.InFrame is { Count: > 0 } made) Fail("frames flattened or read what no worker was asked for: " + string.Join(", ", made));
        Say($"{(failures == 0 ? "PASS" : "FAIL")} ({failures} failure(s)), {(Time.GetTicksMsec() - startMs) / 1000} s");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    /// <summary>A notice in both forms.</summary>
    /// <param name="Late">Its window is only there while something shows.</param>
    sealed record Part(string Name, string Field, string Show, Func<bool> Native, Action Step, Action Empty, bool Late = false);

    MovieDialog DialogOf(Part p) => (MovieDialog)Get(hud, p.Field);

    /// <summary>The part in one of its forms with nothing on it: the form is changed there and back.</summary>
    void Fresh(Part p, bool classic)
    {
        // the clock is told in whole ms: from the middle of one, every frame of both forms comes in the same step
        tick = Math.Ceiling(tick / 50) * 50 + .5;
        foreach (bool now in new[] { !classic, classic })
        {
            Settings.OriginalInventory = now;
            hud.GetType().GetMethod(p.Show, Private, Type.EmptyTypes).Invoke(hud, null);
        }
        p.Empty();
        if (!p.Late && p.Native() == classic) Fail($"{p.Name}: the mode did not change (original {classic})");
        Own(p);
    }

    void Own(Part p)
    {
        if (DialogOf(p) is not { } d) return;
        d.View.AutoPlay = false;
        d.Player.Clock = () => tick;
    }

    void Step(Part p, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            tick += Frame;
            p.Step();
            DialogOf(p)?.Player.Advance(Frame, 1);
        }
    }

    /// <summary>The rest of the interface blinks and changes by itself.</summary>
    void Alone(MovieDialog dialog)
    {
        var way = new HashSet<Node>();
        for (Node n = dialog.View; n != null && n != hud; n = n.GetParent()) way.Add(n);
        foreach (var own in way)
            foreach (var n in own.GetParent().GetChildren())
                if (n is CanvasLayer layer) layer.Visible = way.Contains(n);
                else if (n is CanvasItem item && (item.Modulate.A > 0) != way.Contains(n)) item.Modulate = way.Contains(n) ? Colors.White : Colors.Transparent;
    }

    async Task<Image> Drawn(Part p)
    {
        if (DialogOf(p) is { } dialog) Alone(dialog);
        if (MouseCursorLayer.Instance is { } pointer) pointer.Visible = false;
        await Frames(2);
        if (await Read(p)) await Frames(2);         // what is stepped without a frame of the engine has its canvas only now
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var all = GetViewport().GetTexture().GetImage();
        all.Convert(Image.Format.Rgb8);
        return all;
    }

    /// <summary>A notice comes, and its time begins, when its pictures are read, some frames after it was said. The frames compared are
    /// counted from there. Gives whether it waited.</summary>
    async Task<bool> Read(Part p)
    {
        for (int i = 0; ; i++)
        {
            if (DialogOf(p) is not { } dialog) return i > 0;
            bool waits = false;
            foreach (var n in dialog.View.FindChildren("*", "", true, false)) waits |= n is Ms2Godot.Ui.Native.NativeWindowCanvas { Waits: true } c && c.IsVisibleInTree();
            if (!waits) return i > 0;
            if (i == 600) { Fail($"{p.Name}: its pictures are not there after {i} frames"); return true; }
            await Frames(1);
        }
    }

    /// <summary>One case: what is said, by the frames it is said before, and the frames looked at.</summary>
    async Task Case(Part p, string name, Action<int> say, params int[] at)
    {
        if (!Asked(name)) return;
        if (Costs) { if (Timed.Contains(name)) await Cost(p, name, say); return; }
        var seen = new List<Image>();
        var spared = new bool[at.Length];
        foreach (bool classic in new[] { true, false })
        {
            Fresh(p, classic);
            await Frames(1);
            int now = 0;
            for (int i = 0; i < at.Length; i++)
            {
                for (int f = at[i]; now < f; now++)
                {
                    say(now);
                    await Read(p);
                    Step(p, 1);
                    await Read(p);
                }
                if (p.Late && DialogOf(p) != null && p.Native() == classic) Fail($"{p.Name}: shown in the other form (original {classic})");
                seen.Add(await Drawn(p));
                if (!classic) spared[i] = Spared(p, $"{name}-{at[i]:000}");
            }
        }
        for (int i = 0; i < at.Length; i++) Judge($"{name}-{at[i]:000}", seen[i], seen[i + at.Length], EdgesOnly(name, at[i]), spared[i]);
        foreach (var s in seen) s.Dispose();
    }

    /// <summary>Whether a line of ours is drawn smaller to keep the words the movie leaves out. No line may lose any; only the letter's
    /// text, which keeps its size beside its picture, may be cut as in the movie.</summary>
    bool Spared(Part p, string name)
    {
        if (DialogOf(p) is not { } dialog || PhoneNoticeDriver.Canvas(dialog) is not { } canvas) return false;
        bool any = false;
        foreach (var s in canvas.Now())
        {
            if (s.Alpha <= 0) continue;
            any |= s.Spared;
            if (!s.Whole && s.Type != Ms2.Ui.Hud.SystemTextController.Letter) Fail($"{name}: the field does not hold the whole of \"{s.Said}\"");
        }
        return any;
    }

    static readonly bool Costs = OS.GetCmdlineUserArgs().Contains("--cost");
    /// <summary>The cases whose cost is taken: one of every kind of notice, and one line of each of the busy ways.</summary>
    /// <summary>What moves as long as it stands there, in the movie as well: the light and the bubble of an offer, the search for a dungeon.</summary>
    static readonly string[] Endless = ["offers", "top-all"];
    static readonly string[] Timed = ["warning", "news", "interact", "letter", "warnings", "announcement", "ticker", "caption", "offers", "note-whisper", "toast-item", "toast-fish", "tab-open", "top-still", "top-all", "portal", "pad-menu", "fame-taken", "rank-301", "intro-round", "mass-win", "mass-steps", "mass-notice"];

    /// <summary>What a notice costs the main thread from its first frame on, and what the part costs when nothing shows any more. Every
    /// round is the same frames again and a frame counts with its fastest round, so other programs on the machine do not count.</summary>
    async Task Cost(Part p, string name, Action<int> say)
    {
        const int rounds = 5, frames = 240, still = 120;
        var mean = new double[2];
        foreach (bool classic in new[] { true, false })
        {
            var fast = Enumerable.Repeat(1e9, frames).ToArray();
            long busy = 0, later = 0, rest = 0, turned = 0;
            Node own = null;
            Fresh(p, classic);
            for (int round = -1; round < rounds; round++)
            {
                busy = rest = turned = 0;
                for (int f = 0; f < frames; f++)
                {
                    // the engine's own frame in between leaves the memory cold for the next one here: another one every round, so that
                    // each frame has rounds without it
                    if ((f + round + 1) % 8 == 0) await Frames(1);
                    if (f == frames / 2) later = busy;
                    say(f);
                    own ??= classic ? null : Canvas(p);
                    double us = Turn(p, own, ref busy, ref turned);
                    if (round >= 0) fast[f] = Math.Min(fast[f], us);        // the first one only warms up
                }
                // until it has gone
                for (int f = 0; f < 900; f++)
                {
                    if (f % 60 == 0) { await Frames(1); seconds += CommunityPopupController.LineSeconds; }
                    long none = 0;
                    Turn(p, own, ref none, ref none);
                }
                if (p.Late) own = null;
                turned = 0;
                for (int f = 0; f < still; f++) Turn(p, own, ref rest, ref turned);
            }
            mean[classic ? 0 : 1] = fast.Average();
            Say($"cost {name}, {(classic ? "movie" : "ours")}: {fast.Average():0.0} us a frame, worst {fast.Max():0}, {busy / frames} bytes, of it from the middle on {fast.Skip(frames / 2).Average():0.0} us, {(busy - later) / (frames / 2)} bytes; at rest {rest / still} bytes, {turned} frames drawn");
            if (!classic && rest > 0) Fail($"{name}: {rest} bytes in {still} frames at rest");
            if (!classic && p.Late && busy - later > 0) Fail($"{name}: {(busy - later) / (frames / 2)} bytes a frame while its light goes round");
            if (!classic && turned > 0 && !Endless.Contains(name)) Fail($"{name}: our canvas ran {turned} of {still} frames at rest");
        }
        // (a part that stands still costs either of them two microseconds, once more and once less than the other: one between them says nothing)
        if (mean[1] > mean[0] + 1) Fail($"{name}: ours costs more than the movie, {mean[1]:0.0} us and {mean[0]:0.0}");
    }

    Node Canvas(Part p) => DialogOf(p) is { } d ? d.View.FindChild(d.Host.Controller.GetType().Name.Replace("Controller", ""), true, false) : null;

    /// <summary>One frame of the part: its own step, the movie's view, our canvas.</summary>
    double Turn(Part p, Node own, ref long bytes, ref long ran)
    {
        tick += Frame;
        bool ours = own != null && IsInstanceValid(own);
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(), b0 = GC.GetAllocatedBytesForCurrentThread();
        p.Step();
        long b1 = GC.GetAllocatedBytesForCurrentThread();
        if (DialogOf(p) is { } d)
        {
            d.View.AutoPlay = true;
            d.View._Process(Frame / 1000);
            d.View.AutoPlay = false;
        }
        long b2 = GC.GetAllocatedBytesForCurrentThread();
        if (ours && own.IsProcessing()) { ran++; own._Process(Frame / 1000); }
        double us = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMicroseconds;
        // the empty player beside our canvas is every native window's and not counted here
        bytes += GC.GetAllocatedBytesForCurrentThread() - b0 - (ours ? b2 - b1 : 0);
        return us;
    }

    /// <summary>The pixels that differ clearly; those in a line one pixel wide apart (a picture's edge at a part of a pixel).</summary>
    static (int Apart, int Lines) Differ(byte[] p, byte[] q, byte[] d)
    {
        int apart = 0, lines = 0;
        bool before = false, one = false;
        for (int i = 0; i + 2 < p.Length; i += 3)
        {
            int m = 0;
            for (int k = 0; k < 3; k++)
            {
                int by = Math.Abs(p[i + k] - q[i + k]);
                m = Math.Max(m, by);
                d[i + k] = (byte)Math.Min(255, by * 4);
            }
            bool far = m > 16;
            if (far && before) { apart += one ? 2 : 1; one = false; }
            else if (far) one = true;
            else if (one) { lines++; one = false; }
            before = far;
        }
        return (apart, lines);
    }

    /// <summary>The box of what is drawn over the plain ground.</summary>
    static Rect2I Ink(byte[] p, int w, int h)
    {
        int l = w, t = h, r = -1, b = -1;
        for (int y = 0, i = 0; y < h; y++)
            for (int x = 0; x < w; x++, i += 3)
            {
                if (Math.Abs(p[i] - Back.R8) + Math.Abs(p[i + 1] - Back.G8) + Math.Abs(p[i + 2] - Back.B8) < 48) continue;
                (l, t, r, b) = (Math.Min(l, x), Math.Min(t, y), Math.Max(r, x), Math.Max(b, y));
            }
        return r < 0 ? default : new Rect2I(l, t, r - l + 1, b - t + 1);
    }

    /// <summary>Where the letters may stand a part of a pixel apart, so that only the place of the whole is judged: lines that come in
    /// or go magnified (another raster size), the quest's, whose clip is a little higher than wide (the movie takes the letters' size
    /// from the height), and a centred row of several, which the movie places by a width of its own measure and we by the drawn
    /// letters'.</summary>
    static bool EdgesOnly(string name, int frame) =>
        name.StartsWith("news") && frame is > 5 and < 20 || name.StartsWith("interact") && frame is > 2 and < 18 || name.StartsWith("quest")
        // the ticker's light while it crosses the middle: its mask has round corners, and in the movie's view such a mask swallows part of
        // the light added under it (with a plain rectangle in its place both are the same to the pixel)
        || name == "ticker" && frame is 40 or 500
        // the letter's text while it is larger than it stands, and the megaphone's in the frames it rolls in: letters at a part of a pixel
        || name == "letter" && frame is 5 or 20 or 75 or 150 || name == "guilds" && frame == 70
        // the movie breaks these lines one word early (in the other font, in Korean and in German), and its notes stand up to a pixel apart
        // once one has gone
        || name is "note-boss-font" or "note-boss-ko" or "note-boss-de" || name == "note-three" && frame == 120
        // the movie loses this line's last word: it breaks there, and the band has room for one line only
        || name == "emergency-ko"
        // it loses the lines after the third, which are all there and smaller here
        || name == "mass-more"
        // and the last word of a button's caption that is wider than its field in English: ours makes such a caption smaller
        || name == "side-weddings"
        // the sparks of the hot time go by the renderer's clock
        || name == "top-hot"
        || name.Contains("-long") || name.Contains("-text")
        // the movie's view fades a speaker behind a mask twice as they come and go, with the picture and with its mask
        || (name == "side-talk" || name == "side-war") && frame == 184 || name == "side-bottom" && frame != 60
        // a chapter's name is a picture of letters the movie draws a little larger than they are: letters at a part of a pixel
        || name.StartsWith("book-name") && frame == 250
        // in the other font, and with one story in this one, the movie offers to scroll a story of which every line is seen
        || name is "book-font" or "book-goes-font" or "book-item"
        // the light that runs over the pressed button is a sixtieth of a second apart
        || name.StartsWith("book-goes") && frame == 205
        // the movie's book is larger than this window, and what ends the page lies below it: ours is made as large as fits
        || name.StartsWith("book") && name.Contains("-scale150")
        // the guide's balloon centres its words by a width of the movie's own measure, and its plates grow, shrink and carry words at a
        // part of a pixel; so does the line on a screen of another scale
        || name.StartsWith("guide-arrows") && name != "guide-arrows-plain" || name == "guide-sum" && frame is not (22 or 26 or 40)
        // the last row of a tip's ground falls on half a pixel while it grows
        || name.StartsWith("guide-tip") && frame is > 10 and < 30
        || name.StartsWith("guide-line") && name.Contains("-scale150")
        // what comes up in the pad's menu stands at a part of a pixel in these frames
        || name == "pad-menu" && frame is (10 or 14) || name == "pad-group" && frame is (122 or 182)
        // the light round an entry with news runs on the renderer's clock: it starts at any of its frames
        || name == "pad-loop"
        // letters the other font lacks stand on the line of its own here, and two pixels under it in the movie
        || name is "side-war-font" or "side-wedding-font" || name.StartsWith("guide-") && name.EndsWith("-font");

    void Judge(string name, Image movie, Image ours, bool edgesOnly, bool spared)
    {
        int allow = int.TryParse(Arg("--allow"), out int n) ? n : 60;
        var size = movie.GetSize();
        if (size != ours.GetSize()) { Fail($"{name}: {size} and {ours.GetSize()}"); return; }
        byte[] p = movie.GetData(), q = ours.GetData(), d = new byte[p.Length];
        var (apart, lines) = Differ(p, q, d);
        Rect2I a = Ink(p, size.X, size.Y), b = Ink(q, size.X, size.Y);
        var off = new[] { b.Position.X - a.Position.X, b.Position.Y - a.Position.Y, b.End.X - a.End.X, b.End.Y - a.End.Y };
        Say($"{name}: {apart} pixels differ clearly, {lines} in lines one pixel wide; drawn {a.Size.X}x{a.Size.Y} at {a.Position}, edges off by {string.Join(" ", off)}");
        if (apart > allow && !edgesOnly) Fail($"{name}: {apart} pixels differ");
        // the movie keeps the emergency text's room of the plain size, so a larger text breaks out of the band: ours stays in it
        if (name.StartsWith("emergency-text")) off = [off[0], off[1], off[2], Math.Max(0, off[3])];
        // the movie's notes keep the plain size's width and height too, and the action key's caption its letters
        if ((name.StartsWith("note-") || name.StartsWith("caption-")) && name.Contains("-text")) off = [off[0], off[1], Math.Min(0, off[2]), Math.Min(0, off[3])];
        // the movie's offers keep the plain size's plates, ours grow with the letters, to both sides as the row is centred
        if (name.StartsWith("offers-text")) off = [Math.Max(0, off[0]), off[1], Math.Min(0, off[2]), off[3]];
        // the movie's larger clock runs over the coin beside it, ours moves the rest of the bar on
        if (name.StartsWith("top-") && name.Contains("-text")) off = [off[0], off[1], Math.Min(0, off[2]), off[3]];
        // the side talk and the field war's note grow upwards with a larger text; the movie's keep the height of the plain size
        if (name.StartsWith("side-talk-long-text") || name.StartsWith("side-war-text")) off = [off[0], Math.Max(0, off[1]), off[2], off[3]];
        // almost gone, and faded twice by the movie's view (see EdgesOnly): what is left of it is too faint to have an edge
        if (name == "side-talk-190" && apart == 0) off = [0, 0, 0, 0];
        // the movie cuts the long title at its field, between two words where it can: ours is smaller and fills the field, which has the
        // stage's middle in its own
        if (name.StartsWith("toast-item-long")) off = [Math.Min(0, off[0]), off[1], Math.Max(0, b.End.X - (size.X - a.Position.X)), off[3]];
        // the movie shows only the rows its field has room for, so the edges of the two are those of different words
        if (!spared && a.HasArea() && b.HasArea() && off.Any(o => Math.Abs(o) > 1)) Fail($"{name}: an edge stands off");
        if (a.HasArea() != b.HasArea()) Fail($"{name}: drawn {a.Size} and {b.Size}");
        if (Arg("--out") is not { } dir) return;
        var room = a.HasArea() ? b.HasArea() ? a.Merge(b) : a : b;
        if (!room.HasArea()) return;
        room = room.Grow(12).Intersection(new Rect2I(Vector2I.Zero, size));
        using var diff = Image.CreateFromData(size.X, size.Y, false, Image.Format.Rgb8, d);
        using var sheet = Image.CreateEmpty(room.Size.X, room.Size.Y * 3 + 8, false, Image.Format.Rgb8);
        sheet.Fill(Colors.Magenta);
        sheet.BlitRect(movie, room, Vector2I.Zero);
        sheet.BlitRect(ours, room, new Vector2I(0, room.Size.Y + 4));
        sheet.BlitRect(diff, room, new Vector2I(0, room.Size.Y * 2 + 8));
        sheet.SavePng($"{dir}/{name}.png");
    }

    string Short = "The skill is not ready yet.", Marked = "You got <font color=\"#ffe787\">Fire Wave</font> from the chest.";
    string Long = "This is a much longer line that a server or a quest may well send, with so many words in it that one row of the clip cannot hold them all.";

    /// <summary>The same lines in the languages whose letters the game's font has only in part or not at all.</summary>
    static readonly (string Name, string Short, string Marked, string Long)[] Letters =
    [
        ("ko", "\uC544\uC9C1 \uC2A4\uD0AC\uC744 \uC4F8 \uC218 \uC5C6\uC2B5\uB2C8\uB2E4.", "\uC0C1\uC790\uC5D0\uC11C <font color=\"#ffe787\">\uBD88\uAE38</font>\uC744 \uC5BB\uC5C8\uC2B5\uB2C8\uB2E4.",
            "\uC11C\uBC84\uB098 \uD018\uC2A4\uD2B8\uAC00 \uBCF4\uB0BC \uC218 \uC788\uB294 \uC544\uC8FC \uAE34 \uC904\uC774\uB77C\uC11C \uD55C \uC904\uC5D0 \uB2E4 \uB4E4\uC5B4\uAC00\uC9C0 \uC54A\uACE0 \uB2E4\uC74C \uC904\uB85C \uB118\uC5B4\uAC00\uC57C \uD569\uB2C8\uB2E4."),
        ("ja", "\u307E\u3060\u30B9\u30AD\u30EB\u3092\u4F7F\u3048\u307E\u305B\u3093\u3002", "\u7BB1\u304B\u3089<font color=\"#ffe787\">\u708E\u306E\u6CE2</font>\u3092\u624B\u306B\u5165\u308C\u307E\u3057\u305F\u3002",
            "\u30B5\u30FC\u30D0\u30FC\u3084\u30AF\u30A8\u30B9\u30C8\u304C\u9001\u308B\u3053\u3068\u306E\u3042\u308B\u3001\u3068\u3066\u3082\u9577\u3044\u4E00\u884C\u306A\u306E\u3067\u3001\u4E00\u3064\u306E\u6BB5\u306B\u306F\u5165\u308A\u304D\u3089\u305A\u3001\u6B21\u306E\u6BB5\u3078\u7D9A\u304F\u5FC5\u8981\u304C\u3042\u308A\u307E\u3059\u3002"),
        ("zh", "\u6280\u80FD\u8FD8\u4E0D\u80FD\u4F7F\u7528\u3002", "\u4ECE\u7BB1\u5B50\u91CC\u5F97\u5230\u4E86<font color=\"#ffe787\">\u706B\u7130\u6CE2</font>\u3002",
            "\u8FD9\u662F\u670D\u52A1\u5668\u6216\u4EFB\u52A1\u53EF\u80FD\u53D1\u9001\u7684\u5F88\u957F\u7684\u4E00\u884C\u6587\u5B57\uFF0C\u4E00\u6392\u653E\u4E0D\u4E0B\uFF0C\u5FC5\u987B\u63A5\u5230\u4E0B\u4E00\u6392\u7EE7\u7EED\u663E\u793A\uFF0C\u624D\u80FD\u5168\u90E8\u770B\u5230\u3002"),
        ("th", "\u0E22\u0E31\u0E07\u0E43\u0E0A\u0E49\u0E17\u0E31\u0E01\u0E29\u0E30\u0E44\u0E21\u0E48\u0E44\u0E14\u0E49", "\u0E44\u0E14\u0E49\u0E23\u0E31\u0E1A <font color=\"#ffe787\">\u0E04\u0E25\u0E37\u0E48\u0E19\u0E44\u0E1F</font> \u0E08\u0E32\u0E01\u0E01\u0E25\u0E48\u0E2D\u0E07",
            "\u0E19\u0E35\u0E48\u0E04\u0E37\u0E2D\u0E02\u0E49\u0E2D\u0E04\u0E27\u0E32\u0E21 \u0E17\u0E35\u0E48\u0E22\u0E32\u0E27\u0E21\u0E32\u0E01 \u0E0B\u0E36\u0E48\u0E07\u0E40\u0E0B\u0E34\u0E23\u0E4C\u0E1F\u0E40\u0E27\u0E2D\u0E23\u0E4C \u0E2B\u0E23\u0E37\u0E2D\u0E40\u0E04\u0E27\u0E2A \u0E2D\u0E32\u0E08\u0E2A\u0E48\u0E07\u0E21\u0E32 \u0E41\u0E25\u0E30\u0E43\u0E2A\u0E48\u0E44\u0E21\u0E48\u0E1E\u0E2D \u0E43\u0E19\u0E41\u0E16\u0E27\u0E40\u0E14\u0E35\u0E22\u0E27"),
        ("de", "Die F\u00E4higkeit ist noch nicht bereit.", "Aus der Truhe: <font color=\"#ffe787\">Gro\u00DFe Flammenwelle</font>!",
            "Eine sehr lange Zeile, wie sie ein Server oder eine Aufgabe schicken k\u00F6nnte, mit Benachrichtigungseinstellungsm\u00F6glichkeiten, die in keine Reihe passen."),
    ];

    static Action<int> Once(Action what) => f => { if (f == 0) what(); };

    /// <summary>What the last case said is not kept, as at a change of the field.</summary>
    void EmptyLines()
    {
        hud.SystemText.ForgetParked();
        var slot = hud.GetType().GetField("systemText", Private);
        var make = hud.GetType().GetMethod("NewSystemText", Private, Type.EmptyTypes).CreateDelegate<Func<MovieDialog>>(hud);
        slot.SetValue(hud, ((MovieDialog)slot.GetValue(hud)).ReplacedBy(make));
    }

    async Task Lines(string how, bool all)
    {
        var part = new Part("lines", "systemText", "ShowSystemText", () => hud.SystemText.PartHost != null, () => { hud.SystemText.Process(); hud.SystemText.Native?.Step(); }, () => EmptyLines());
        Task One(string name, int type, string text, params int[] at) =>
            Case(part, name + how, Once(() => { if (type == SystemTextController.AiWarning) hud.SystemText.ShowTimedMessage(text, type, 5000); else hud.SystemText.ShowMessage(text, type, 0); }), at);
        Task Row(string name, int type, int every, params int[] at) =>
            Case(part, name + how, f => { if (f % every == 0 && f < every * 3) hud.SystemText.ShowMessage($"{Short} {f / every + 1}", type, 0); }, at);
        await One("warning", SystemTextController.Warning, Short, all ? new[] { 1, 5, 10, 30, 55 } : new[] { 30 });
        await One("news", SystemTextController.Info, Marked, all ? new[] { 1, 5, 9, 14, 20, 30, 50, 100, 170, 176 } : new[] { 100 });
        await One("field", SystemTextController.FieldName, "Tria", all ? new[] { 1, 6, 14, 24, 40, 60, 100, 140, 148 } : new[] { 100 });
        await One("emergency", SystemTextController.Emergency, Short, all ? new[] { 1, 6, 12, 18, 40, 300, 545, 555 } : new[] { 300 });
        await One("interact", SystemTextController.Interact, Short, all ? new[] { 2, 10, 18, 30, 45, 70, 100, 170, 181, 200 } : new[] { 100 });
        await One("warning2", SystemTextController.Warning2, Marked, all ? new[] { 2, 8, 15, 30, 60, 110 } : new[] { 60 });
        await One("warning-long", SystemTextController.Warning, Long, 30);
        await One("gm-long", SystemTextController.Gm, Long, 50);
        if (!all) return;
        await One("news2", SystemTextController.Info2, Short, 2, 8, 15, 30, 60, 110);
        await One("letter", SystemTextController.Letter, Short, 5, 20, 40, 75, 110, 150, 225);
        await One("letter-long", SystemTextController.Letter, Long, 110);
        await One("letter-word", SystemTextController.Letter, "Mail", 110);
        await One("quest", SystemTextController.Quest, Marked, 5, 15, 40, 70, 90);
        await One("gm", SystemTextController.Gm, Short, 5, 20, 60, 100, 115);
        await One("ai", SystemTextController.AiWarning, Short, 5, 12, 40, 100);
        await One("guild", SystemTextController.GuildMegaphone, Short, 5, 12, 40, 75, 100);
        await One("news-long", SystemTextController.Info, Long, 100);
        await One("emergency-long", SystemTextController.Emergency, Long, 300);
        await One("interact-long", SystemTextController.Interact, Long, 100);
        await One("ai-long", SystemTextController.AiWarning, Long, 40);
        await Row("warnings", SystemTextController.Warning, 7, 12, 50, 56, 100, 110);
        await Row("quests", SystemTextController.Quest, 7, 12, 30, 50, 60, 90);
        await Row("guilds", SystemTextController.GuildMegaphone, 7, 12, 70, 75, 80);
    }

    async Task Announcements(string how, bool all)
    {
        var part = new Part("announcement", "topLayer", "ShowTopLayer", () => hud.TopLayer.PartHost != null, () => hud.TopLayer.Native?.Step(), () => hud.TopLayer.Hide(), Late: true);
        void Said(string text)
        {
            hud.TopLayer.ShowMessage(text, 1500);
            Own(part);
        }
        await Case(part, "announcement" + how, Once(() => Said(Short)), all ? new[] { 1, 10, 20, 40, 95, 110, 121 } : new[] { 40 });
        if (!all) return;
        await Case(part, "announcement-marked", Once(() => Said(Marked)), 40);
        await Case(part, "announcement-again", f => { if (f is 0 or 50) Said(f == 0 ? Short : "Another one."); }, 40, 55, 90);
    }

    async Task Ticker(string how, bool all)
    {
        var part = new Part("ticker", "communityPopup", "ShowCommunityPopup", () => hud.CommunityPopup.PartHost != null,
            () => { hud.CommunityPopup.Tick(Frame / 1000); hud.CommunityPopup.Native?.Step(); }, () => { while (hud.CommunityPopup.IsOpen) { seconds += CommunityPopupController.LineSeconds + 1; hud.CommunityPopup.Tick(0); } }, Late: true);
        Action<int> Said(string text) => Once(() => { hud.CommunityPopup.Show(text, ""); Own(part); });
        hud.SetProcess(false);      // it scrolls the line by the time of the real frames
        await Case(part, "ticker" + how, Said(Short), all ? new[] { 1, 40, 70, 95, 120, 330, 500 } : new[] { 330 });
        if (all) await Case(part, "ticker-long", Said(Marked + Long), 330, 700);
        hud.SetProcess(true);
    }

    /// <summary>The action key's caption: it comes, stands as long as the action is there, and goes.</summary>
    async Task Caption(string how, bool all)
    {
        using var said = new SaidCaption(hud);
        var c = hud.ActionTooltip;
        c.TickMs = () => (uint)tick;
        var part = new Part("caption", "actionTooltip", "ShowActionTooltip", () => c.PartHost != null, () => { c.Process(); c.Native?.Step(); }, said.Take);
        Action<int> Said(string text, string kind = "key", int key = SaidCaption.Letter) => f =>
        {
            if (f == 0) said.Say(text, kind, key);
            if (f == 40) said.Take();
        };
        int[] life = [1, 3, 6, 10, 15, 20, 30, 41, 44, 48, 52, 56], one = [30];
        hud.SetProcess(false);      // it steps the caption by the time of the real frames
        await Case(part, "caption" + how, Said(Short), all ? life : one);
        await Case(part, "caption-space" + how, Said(Marked, key: SaidCaption.Space), all ? life : one);
        await Case(part, "caption-watch" + how, Said(Short, "watch"), one);
        await Case(part, "caption-pad" + how, Said(Short, key: SaidCaption.Pad), one);
        if (all)
        {
            await Case(part, "caption-lock", Said(Short, "lock"), life);
            await Case(part, "caption-word", Said("Talk"), one);
            await Case(part, "caption-padstart", Said("Talk", key: SaidCaption.PadStart), one);
            await Case(part, "caption-wide", Said(Marked + " " + Short), one);
            await Case(part, "caption-other", f => { if (f is 0 or 25) said.Say(f == 0 ? "Talk" : "Open", "key", f == 0 ? SaidCaption.Letter : SaidCaption.Space); }, 24, 26, 32, 50);
        }
        hud.SetProcess(true);
    }

    /// <summary>The offer buttons: they come in a row, sweep, light up while they are on, and carry a bubble.</summary>
    async Task Offers(string how, bool all)
    {
        var c = (SmartPushStripController)Get(hud, "smartPushStrip");
        c.TickMs = () => (uint)tick;
        var slot = hud.GetType().GetField("smartPushMovie", Private);
        var make = hud.GetType().GetMethod("NewSmartPush", Private, Type.EmptyTypes).CreateDelegate<Func<MovieDialog>>(hud);
        var part = new Part("offers", "smartPushMovie", "ShowSmartPush", () => c.PartHost != null, () => c.Native?.Step(),
            () => slot.SetValue(hud, ((MovieDialog)slot.GetValue(hud)).ReplacedBy(make)));
        var icons = ((Ms2.Ui.UiModel)Get(hud, "hudModel")).Tables.SmartPush.All.Select(d => d.ImgPath).Where(p => p != "").Distinct().ToArray();
        void Add(int id, string text, bool active = false, bool toggle = false, string popup = "", string movie = null, bool small = false)
        {
            string icon = icons[id % icons.Length];
            c.AddPush(new() { Id = id, Text = text, Icon = icon, Active = active, IsToggle = toggle, EventPopup = popup, ActiveMovie = movie ?? icon, IsSmallActiveIcon = small });
        }
        int[] life = [1, 4, 8, 12, 15, 20, 30, 45, 58, 61, 90, 121, 140], one = [30];
        hud.SetProcess(false);      // the offers of the field itself
        await Case(part, "offers" + how, Once(() => { Add(1, Short); Add(2, "Fish"); Add(3, "Sale", popup: "50% off"); }), all ? life : one);
        if (all)
        {
            await Case(part, "offers-on", Once(() => { Add(1, "Safe ride", active: true); Add(2, "Fish", active: true, movie: "UISmartPush_autofish"); Add(3, "Water", active: true, toggle: true, popup: "10% off"); Add(4, "Small", active: true, small: true); }), life);
            await Case(part, "offers-off", f =>
            {
                if (f == 0) { Add(1, "Safe ride", active: true); Add(3, "Water", active: true, toggle: true); Add(4, "Mine", popup: "50% off"); }
                if (f == 40) { Add(1, "Safe ride"); Add(3, "Water", toggle: true); Add(4, "Mine", active: true, popup: "50% off"); }
                if (f == 60) c.RemovePush(3);
            }, 39, 42, 70, 100);
            await Case(part, "offers-word", Once(() => Add(5, "Go")), 30);
        }
        hud.SetProcess(true);
    }

    /// <summary>The picture of an npc of the game's data, for a sender and for a boss.</summary>
    static string Face(HudScene hud)
    {
        var npcs = Ms2Godot.World.FieldContents.Npcs(((UiAssets)Get(hud, "assets")).Packs);
        for (int id = 11000001; id < 11001000; id++) if (npcs.Find(id)?.Portrait is { Length: > 0 } picture) return picture;
        return "";
    }

    async Task Notes(string how, bool all)
    {
        var c = (WhisperNotifyController)Get(hud, "whisperNotify");
        c.Ticks = () => (long)tick;
        var slot = hud.GetType().GetField("whisperNotifyMovie", Private);
        var make = hud.GetType().GetMethod("NewWhisperNotify", Private, Type.EmptyTypes).CreateDelegate<Func<MovieDialog>>(hud);
        var part = new Part("notes", "whisperNotifyMovie", "ShowWhisperNotify", () => c.PartHost != null, () => c.Native?.Step(),
            () => slot.SetValue(hud, ((MovieDialog)slot.GetValue(hud)).ReplacedBy(make)));
        string face = Face(hud);
        if (face == "") Fail("notes: no npc has a picture");
        long sender = 1000;
        Action<int> Whisper(string text) => Once(() => c.AddWhisper(++sender, text, face));
        Action<int> Boss(string text) => Once(() => c.AddSystemWhisper("boss", face, text));
        int[] life = [2, 6, 10, 14, 17, 25, 60, 183, 186], one = [60];
        await Case(part, "note-whisper" + how, Whisper(Short), all ? life : one);
        await Case(part, "note-boss" + how, Boss(Marked), all ? life : one);
        await Case(part, "note-boss-long" + how, Boss(Long), 60);
        if (!all) return;
        await Case(part, "note-whisper-long", Whisper(Marked + " " + Long), 60);
        await Case(part, "note-whisper-word", Whisper("Hi"), 60);
        var items = c.Model.Tables.Items;
        int gift = items.Ids().First(id => items.Get(id) is { SlotMax: > 1, IconPath.Length: > 0 });
        await Case(part, "note-gift", Once(() => c.OnGift("Sender", gift, 3, 5)), life);
        await Case(part, "note-three", f =>
        {
            if (f == 0) Whisper(Short)(0);
            if (f == 30) Boss(Short)(0);
            if (f == 60) Whisper("Hi")(0);
            if (f == 90) Boss(Marked)(0);
        }, 58, 88, 120);
    }

    async Task Rewards(string how, bool all)
    {
        var c = (RewardNotifyController)hud.GetType().GetMethod("EnsureRewardNotify", Private).Invoke(hud, null);
        c.TickMs = () => (uint)tick;
        var slot = hud.GetType().GetField("rewardNotifyMovie", Private);
        var make = hud.GetType().GetMethod("NewRewardNotify", Private, Type.EmptyTypes).CreateDelegate<Func<MovieDialog>>(hud);
        var part = new Part("rewards", "rewardNotifyMovie", "ShowRewardNotify", () => c.PartHost != null, () => { c.Update(); c.Native?.Step(); },
            () => slot.SetValue(hud, ((MovieDialog)slot.GetValue(hud)).ReplacedBy(make)));
        var items = c.Model.Tables.Items;
        string icon = items.Get(items.Ids().First(id => items.Get(id) is { IconPath.Length: > 0 })).IconPath, face = Face(hud);
        int[] life = [2, 8, 14, 22, 32, 45, 60, 80, 99, 104, 110, 116], one = [60];
        Task Toast(string name, Action what, int[] at) => Case(part, "toast-" + name + how, Once(what), at);
        await Toast("item", () => c.ShowItem(20000001, 5, 0xffff00, "Blade", icon, true), all ? life : one);
        await Toast("achieve", () => c.ShowAchieve("Won the first of many fights", icon, 1), all ? life : one);
        await Toast("fish", () => c.ShowFishingSuccess(1, "Carp", icon, 33, 1, 2), all ? life : one);
        await Toast("stamp", () => c.ShowStamp("The first stamp", 1, "pinkbean"), all ? life : one);
        await Toast("level", c.ShowSkillLevelUp, all ? [2, 8, 14, 22, 32, 45, 60, 80, 120, 300, 588, 596] : one);
        await Toast("item-long", () => c.ShowIconNotice(icon, Long, 1), one);
        await TitleEnds(part, "toast-item-end" + how, title => c.ShowIconNotice(icon, title, 1));
        if (!all) return;
        await Toast("exp", () => c.ShowExp(12345, 0), life);
        await Toast("money", () => c.ShowMoney(100, 5), one);
        foreach (int grade in new[] { 1, 2, 3, 4, 6 }) await Toast("grade" + grade, () => c.ShowItem(20000001, grade, 0xffffff, "Blade", icon, false), one);
        await Toast("achieve-great", () => c.ShowAchieve("Won", face, 9), one);
        await Toast("learn", () => c.ShowLearnSkill("Slash", false, icon), life);
        await Toast("learn-passive", () => c.ShowLearnSkill("Slash", true, icon), life);
        await Toast("message", () => c.AppendReward(c.Host.Obj(("type", NativeRewardNotify.SkillMessage), ("msg", Marked), ("skillType", 1000), ("skillIconPath", icon))), [2, 14, 32, 60, 90, 99, 110, 125, 200]);
        await Toast("merat", () => c.ShowMeratNotice(5), life);
        await Toast("merat-red", () => c.ShowMeratRedNotice(5), life);
        await Toast("fish-big", () => c.ShowFishingSuccess(1, "Carp", icon, 133, 3, 3), life);
        await Toast("fish-none", () => c.ShowFishingSuccess(1, "Carp", icon, 3, 1, 0), one);
        await Toast("fish-fail", () => c.ShowFishingFail(1, "Carp", icon, 33, 1), life);
        foreach (string tag in new[] { "", "halloween", "zakum", "rabbitmoon", "other" }) await Toast("stamp-" + tag, () => c.ShowStamp("A stamp", 0, tag), [30, 60]);
        await Toast("box", () => c.ShowBoxOpen("Coupon", icon), [2, 10, 20, 40, 57, 75, 90, 120, 160, 172]);
        await Case(part, "toast-two", f => { if (f == 0) { c.ShowMoney(100, 5); c.ShowStamp("A stamp", 0, ""); } }, 60, 118, 122, 150, 200);
    }

    /// <summary>A name as long as the longest ones of the game's items is there to its last letter: two that differ in it only are two
    /// pictures. (The movie cuts both, so ours are compared with each other.)</summary>
    async Task TitleEnds(Part p, string name, Action<string> show)
    {
        if (!Asked(name) || Costs) return;
        var seen = new Image[2];
        for (int i = 0; i < seen.Length; i++)
        {
            Fresh(p, false);
            await Frames(1);
            show("You got an extraordinarily large box of building materials for a house (level 50/roof" + "WM"[i]);
            Step(p, 60);
            seen[i] = await Drawn(p);
        }
        byte[] a = seen[0].GetData(), b = seen[1].GetData();
        if (Differ(a, b, new byte[a.Length]).Apart == 0) Fail($"{name}: the title's last letter is cut off");
        if (Arg("--out") is { } dir) seen[0].SavePng($"{dir}/{name}.png");
        foreach (var s in seen) s.Dispose();
    }

    /// <summary>The notice tab. A page of one colour stands for the browser's, and the movie's own placeholder (a red plate for the
    /// author's eyes) is taken away: without a page ours shows the plain panel.</summary>
    async Task Tab(string how, bool all)
    {
        var c = (NoticeDialogController)((MovieDialog)Get(hud, "notice")).Host.Controller;
        c.TickMs = () => (uint)tick;
        c.NoticeUrl = "";
        c.Service = new WebBrowserService();        // no browser is asked
        var slot = hud.GetType().GetField("notice", Private);
        var make = hud.GetType().GetMethod("NewNotice", Private).CreateDelegate<Func<NoticeDialogController, MovieDialog>>(hud);
        void Empty()
        {
            if (c.IsOpen) c.Hide();
            slot.SetValue(hud, ((MovieDialog)slot.GetValue(hud)).ReplacedBy(() => make(c)));
            if (c.PartHost == null) NoPlate(c);
        }
        var part = new Part("tab", "notice", "ShowNotice", () => c.PartHost != null, () => c.Native?.Step(), Empty);
        await Case(part, "tab-in" + how, _ => { }, 1);
        await Case(part, "tab-open" + how, f => { if (f is 0 or 40) c.ToggleShowHide(); }, all ? [1, 3, 6, 10, 14, 30, 41, 44, 48, 60] : [30]);
        if (!all) return;
        var page = NewPage();
        await Case(part, "tab-page", f =>
        {
            if (f != 0) return;
            DialogOf(part).View.ImageLookup = url => url.Contains(":webBrowser/") ? page : null;
            c.ToggleShowHide();
            c.OpenUrl("");
        }, 8, 30);
        c.Hide();
    }

    /// <summary>The movie's own placeholder under the page.</summary>
    static void NoPlate(NoticeDialogController c)
    {
        object window = c.Host.Child("m_mainWindow"), target = window == null ? null : c.Host.Child("m_renderTarget", window);
        if (target is AsContainer { Children: var all }) foreach (var child in all) child.alpha = 0;
    }

    /// <summary>A page with an edge of its own: its place and its size are seen.</summary>
    static Texture2D NewPage()
    {
        using var picture = Image.CreateEmpty(408, 921, false, Image.Format.Rgba8);
        picture.Fill(Colors.DarkRed);
        picture.FillRect(new Rect2I(20, 20, 368, 881), Colors.SkyBlue);
        picture.FillRect(new Rect2I(100, 100, 40, 300), Colors.Black);
        return ImageTexture.CreateFromImage(picture);
    }

    /// <summary>The bar at the top: its row with every button, under the mouse and pressed, the lights of a gain, the running notice,
    /// the search for a dungeon and the hot time.</summary>
    async Task TopBar(string how, bool all)
    {
        var c = (UpperHudController)Get(hud, "upperHudSide");
        if (!UpperHudController.HasNative(c.Model)) { Fail("top: these files keep the movie"); return; }
        c.TickMs = () => (uint)tick;
        c.Model.ServerTime = () => new DateTime(2026, 1, 2, 13, 45, 6);
        (c.Party, c.HotTimes, c.Notices) = (new(), new(_ => false), new(null));
        var slot = hud.GetType().GetField("upperHud", Private);
        var make = hud.GetType().GetMethod("NewUpperHud", Private, Type.EmptyTypes).CreateDelegate<Func<MovieDialog>>(hud);
        AsMovieClip Entity() => (AsMovieClip)c.Host.Entity;
        void Row(int grade, int badge, bool mouse = false, bool pad = false)
        {
            (c.PcBangGrade, c.PcBangReceivable) = (grade, badge);
            c.RefreshPcBang();
            c.SetMouseMode(mouse);
            c.SetGamePadMode(pad);
            if (c.PartHost == null) c.Host.Invoke("arrangePos");
        }
        void Search(bool on)
        {
            c.Party.Apply(new Ms2.Net.Packets.PartyDungeonMatchRegister(1, on, false, on ? 1 : 0), 1, false);
            c.UpdateSearchDungeon();
        }
        void HotTime(bool on) => c.HotTimes.Apply(on
            ? new Ms2.Net.Packets.GameEventMessage(1, [], [], false) { HotTimes = [new(3, false, "35", "0.5", "Double EXP")] }
            : new Ms2.Net.Packets.GameEventMessage(2, [], [3], false));
        void Mouse(double x, double y) => c.Host.Player.MouseMove(Entity().x + x, Entity().y + y);
        void Empty()
        {
            Row(-1, 0);
            Search(false);
            HotTime(false);
            c.SetNotice("");
            slot.SetValue(hud, ((MovieDialog)slot.GetValue(hud)).ReplacedBy(make));
            // a notice begins with the last frame's time: none for both forms, however far the clock was put on
            for (int i = 0; i < 2; i++) c.Process((ulong)tick);
        }
        // the seconds of the bar go on for both forms alike
        var part = new Part("top", "upperHud", "ShowUpperHud", () => c.PartHost != null, () => { c.Process((ulong)tick); c.Native?.Step(); }, Empty);
        hud.SetProcess(false);
        // the real pointer stays where the last program on this display left it: under a button's panel it would hold the panel open in one form
        GetViewport().WarpMouse(GetViewport().GetVisibleRect().GetCenter());
        await Frames(2);
        await Case(part, "top-row" + how, Once(() => Row(1, 4)), 2);
        await Case(part, "top-modes" + how, Once(() => { Row(1, 0, mouse: true, pad: true); c.SetNotice(Short + "   " + Long); Search(true); }), all ? [2, 20, 45, 79, 81, 150, 400] : [45]);
        if (all)
        {
            await Case(part, "top-still", _ => { }, 2);
            await Case(part, "top-gain", Once(() => { c.Model.Notify(Ms2.Ui.StatusEvent.Merat, 1); c.Model.Notify(Ms2.Ui.StatusEvent.TokenMoney, 1); }), 1, 3, 6, 10, 15, 20, 25, 29, 40);
            await Case(part, "top-hot", Once(() => HotTime(true)), 90);
            // over each button of the row, held, and let go beside it
            await Case(part, "top-mouse", f =>
            {
                if (f == 0) Row(1, 12);
                if (f % 10 != 0) return;
                double x = Placed(c, f / 30);
                if (f % 30 == 0) Mouse(x, 16);
                else if (f % 30 == 10) c.Host.Player.MouseButton(true);
                else { Mouse(x, 300); c.Host.Player.MouseButton(false); }
            }, [.. Enumerable.Range(0, 6).SelectMany(i => new[] { i * 30 + 5, i * 30 + 15, i * 30 + 25 })]);
            await Case(part, "top-version", Once(() => { c.SetVersionText(1_700_000_000, 3); if (!c.VersionShown) c.ToggleVersionText(); Row(1, 0); }), 2);
            c.ToggleVersionText();
            await Case(part, "top-all", Once(() => { Row(1, 4); Search(true); c.SetNotice(Long); }), 30);
        }
        hud.SetProcess(true);
    }

    /// <summary>The middle of a button of the row: all of them are 32 apart.</summary>
    static double Placed(UpperHudController c, int button)
    {
        if (c.Native is { } n) return n.Buttons.First(b => b.Shown).X + 14 + button * 32;
        return ((AsDisplayObject)c.Host.Child("m_tokenPocketButton")).x + 14 + button * 32;
    }

    async Task All(string how, bool all)
    {
        await Lines(how, all);
        await Announcements(how, all);
        await Ticker(how, all);
        await Caption(how, all);
        await Offers(how, all);
        await Notes(how, all);
        await Rewards(how, all);
        await SideTalk(how, all);
        await Entrance(how, all);
        await PadMenu(how, all);
        await Fame(how, all);
        await JobRank(how, all);
        await Introduced(how, all);
        await MassEvent(how, all);
        await ChapterPage(how, all);
        await Guides(how, all);
        await Tab(how, all);
        await TopBar(how, all);
    }

    async Task Run()
    {
        hud.SystemText.TickMs = hud.TopLayer.TickMs = hud.CommunityPopup.TickMs = () => (uint)tick;
        hud.CommunityPopup.ServerTime = () => seconds;
        var ground = new CanvasLayer { Layer = 9 };
        AddChild(ground);
        ground.AddChild(new ColorRect { Color = Back, Size = new Vector2(8000, 5000), MouseFilter = Control.MouseFilterEnum.Ignore });
        bool original = Settings.OriginalInventory, font = Settings.ReadableFont;
        (int text, int scale) = (Settings.TextSize, Settings.UiScale);
        void Scale(int percent) { Settings.UiScale = percent; UiScale.SetExtraScale(percent); }

        await All("", true);
        if (Costs) { Settings.OriginalInventory = original; return; }
        var plain = (Short, Marked, Long);
        foreach (var letters in Letters)
        {
            (Short, Marked, Long) = (letters.Short, letters.Marked, letters.Long);
            await All("-" + letters.Name, false);
        }
        (Short, Marked, Long) = plain;
        foreach (int percent in new[] { 150, 200 }) { Settings.TextSize = percent; await All("-text" + percent, false); }
        Settings.TextSize = text;
        Settings.ReadableFont = !font;
        await All("-font", false);
        Settings.ReadableFont = font;
        foreach (int percent in new[] { 80, 150 })
        {
            Scale(percent);
            await Frames(10);
            await All("-scale" + percent, false);
        }
        Scale(scale);
        foreach (var size in new[] { new Vector2I(1920, 1080), new Vector2I(2400, 1080), new Vector2I(3840, 2160) })
        {
            GetWindow().Size = size;
            await Frames(10);
            if (GetWindow().Size != size) Fail($"the window is {GetWindow().Size}, not {size}");
            await All($"-window{size.X}x{size.Y}", false);
        }
        Settings.OriginalInventory = original;
    }
}

/// <summary>An action under the key that is not in the field: the check says its caption, kind and key. What the scene asks is put back.</summary>
internal sealed class SaidCaption : IDisposable
{
    /// <summary>The keys F and Space.</summary>
    public const int Letter = 0x21, Space = 0x39;
    /// <summary>Keys of the game pad: their names are signs.</summary>
    public const int Pad = 0x9c, PadStart = 0xa0;
    readonly ActionTooltipController c;
    readonly (Func<uint> Tick, Func<bool> Player, Func<bool> Enabled, Func<int> Current, Func<string> Caption, Func<string> Title, Func<string> Kind, Func<Ms2.Formats.Model.Vec3?> Target, Func<bool> Gamepad, Func<Ms2.Ui.KeyTable> Keys) was;
    readonly Ms2.Ui.KeyTable keys = Ms2.Ui.KeyTable.CreateEmpty(), signs;
    bool pad;
    int action = ActionTooltipController.NoAction;
    string text = "", kind = "key";

    public SaidCaption(HudScene hud)
    {
        c = hud.ActionTooltip;
        signs = new Ms2.Ui.KeyTable(Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir), "en");
        was = (c.TickMs, c.HasPlayer, c.Enabled, c.Current, c.Caption, c.Title, c.Kind, c.Target, c.Gamepad, c.Keys);
        c.HasPlayer = c.Enabled = () => true;
        c.Current = () => action;
        (c.Caption, c.Title, c.Kind) = (() => text, () => "", () => kind);
        c.Target = () => null;
        c.Gamepad = () => pad;
        c.Keys = () => pad ? signs : keys;
        (signs.PadFeature, signs.PadKind) = (() => true, () => Ms2.Ui.PadKinds.XInput);
    }

    public void Say(string text, string kind = "key", int key = Letter)
    {
        (this.text, this.kind, action) = (text, kind, 1);
        pad = key is Pad or PadStart;
        if (pad)
            foreach (int k in new[] { Pad, PadStart }) signs.SetBinding(k, k == key ? 2 : 0, k == key ? ActionTooltipController.ActionKeyCode : 0, 0, 2);
        foreach (int k in new[] { Letter, Space }) keys.SetBinding(k, k == key ? 2 : 0, k == key ? ActionTooltipController.ActionKeyCode : 0, 0, 0);
        c.Refresh();
    }

    public void Take()
    {
        action = ActionTooltipController.NoAction;
        c.HideAction();
    }

    public void Dispose()
    {
        Take();
        (c.TickMs, c.HasPlayer, c.Enabled, c.Current, c.Caption, c.Title, c.Kind, c.Target, c.Gamepad, c.Keys) = was;
    }
}
