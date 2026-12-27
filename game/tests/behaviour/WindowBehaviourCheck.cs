using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Ui;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>
/// Behaviour check (res://tests/window_behaviour.tscn): one window is played twice with the same steps, once as the original's movie
/// ("Original windows") and once as the native window, over the same controller, data and character. After every step what was asked
/// for (calls, packets, sounds, tooltips), the picture, the state and the time until it stood still are compared. The movie is the
/// reference and is only run, never read.
/// <para>Args after `--`: --window NAME; --size WxH; --scale N (the interface size of the options, 80-150 %); --text N; --walks N, --length N, --seed N (random walks after the written steps);
/// --steps "a; b; c" (only these); --form movie|native (only looks at one form twice, for the noise of the check itself);
/// --out DIR (report.txt and a picture pair for each difference). Quits with 0 when only wanted differences are left.</para>
/// </summary>
public partial class WindowBehaviourCheck : Node
{
    public static string Arg(string name, string or = null) => OS.GetCmdlineUserArgs().SkipWhile(a => a != name).Skip(1).FirstOrDefault() ?? or;

    public override void _Ready()
    {
        var size = Arg("--size", "1920x1080").Split('x');
        Settings.TextSize = int.Parse(Arg("--text", "100"));
        ScreenMode.ApplyRequest(new WindowRequest(false, false, int.Parse(size[0]), int.Parse(size[1])));
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new WindowBehaviourDriver { Name = "WindowBehaviourDriver" });
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class WindowBehaviourDriver : Node
{
    /// <summary>How far the mean colour of a square may lie apart (0-255): the letters of the two forms are not drawn the same way.</summary>
    const float Apart = 32;
    /// <summary>A square that changed in one form by more than <see cref="Changed"/> and in the other by less than <see cref="Still"/>.</summary>
    const float Changed = 9, Still = 2;
    const int TimeApart = 210, Longest = 3000, FramesPerSecond = 60;
    /// <summary>A picture every so many frames; the frames between are not drawn at all.</summary>
    const int PictureEvery = 6;
    /// <summary>A square that is another one in so many pictures of a step moves by itself: a light that beats, an arrow that floats.</summary>
    const int MovesByItself = 8;

    static readonly Dictionary<string, Func<BehaviourWindow>> Windows = new()
    {
        ["bag"] = () => new BagBehaviour(),
        ["world_map"] = () => new WorldMapBehaviour(),
        ["shop"] = () => new ShopBehaviour(),
        ["skill"] = () => new SkillBehaviour(),
        ["quest"] = () => new QuestBehaviour(),
        ["character"] = () => new CharacterBehaviour(),
        ["friends"] = () => new FriendsBehaviour(),
        ["mail"] = () => new MailBehaviour(),
        ["trade"] = () => new TradeBehaviour(),
        ["enchant"] = () => new EnchantBehaviour(),
        ["talk"] = () => new TalkBehaviour(),
        ["options"] = () => new OptionBehaviour(),
    };

    /// <summary>What was seen after one step.</summary>
    sealed class Seen
    {
        public string Step;
        public List<string> Calls, Sounds, Tooltips;
        public List<(string Name, string Value)> State;
        public WindowLook Look, Before;
        public Image Picture;
        public List<WindowPart> Parts;
        public long Settled, Took;     // stood still after, looked at for (ms)
        public bool Held;           // with the button down
        public int[] Turns;         // in how many pictures each square was another one
    }

    /// <summary>One difference. The same fault found twice has the same <see cref="Mark"/>.</summary>
    sealed record Difference(int At, string Step, string Kind, string Subject, string Words, bool Held)
    {
        public string Mark => (Held ? "held " : "") + Step.Split(' ')[0] + "|" + Kind + "|" + Regex.Replace(Subject, @"\d+", "#");
    }

    sealed record Wanted(Regex Kind, Regex Subject, Regex Step, string Reason);

    BehaviourWindow window;
    readonly CallRecorder recorder = new();
    readonly List<string> sounds = new(), tooltips = new();
    readonly Dictionary<string, string> shown = new();
    readonly StringBuilder report = new(), full = new();
    readonly List<Wanted> wanted = new();
    readonly HashSet<string> found = new();
    readonly Dictionary<string, int> wantedSeen = new();
    string outDir;
    int pictures;
    Vector2 mouse;
    Transform2D stage = Transform2D.Identity;
    Vector2 corner, scale = Vector2.One;

    public async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    public async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);

    void Say(string line) { GD.Print("behaviour: " + line); report.AppendLine(line); }

    public override void _Ready() => _ = Guarded();

    async Task Guarded()
    {
        int bad = 1;
        bool original = Settings.OriginalInventory;
        try { bad = await Run(); }
        catch (Exception e) { Say("FAIL " + e); }
        Say($"{Engine.GetProcessFrames()} frames in {Time.GetTicksMsec() / 1000} s, {reading.ElapsedMilliseconds / 1000} s of them for {read} pictures");
        Settings.OriginalInventory = original;
        RenderingServer.RenderLoopEnabled = true;
        if (outDir != null)
        {
            File.WriteAllText(Path.Combine(outDir, "report.txt"), report.ToString());
            File.WriteAllText(Path.Combine(outDir, "full.txt"), full.ToString());
        }
        GD.Print("behaviour: " + (bad == 0 ? "OK" : $"FAIL {bad}"));
        GetTree().Quit(bad == 0 ? 0 : 1);
    }

    // ---- what is played

    async Task<int> Run()
    {
        string name = WindowBehaviourCheck.Arg("--window", "bag");
        outDir = WindowBehaviourCheck.Arg("--out");
        if (outDir != null) DirAccess.MakeDirRecursiveAbsolute(outDir);
        FrameClock.Movies();
        window = Windows[name]();
        window.Driver = this;
        // the engine keeps its own arguments to itself: a fixed rate shows in steps of the same length
        bool even = true;
        for (int i = 0; i < 6; i++) { await Frames(1); even &= Math.Abs(GetProcessDeltaTime() - 1 / 60.0) < 1e-6; }
        if (!even) Say("without --fixed-fps 60 before the scene: the times are not the game's");
        for (int i = 0; i < 1200 && (window.Hud = GetTree().CurrentScene as HudScene) == null; i++) await Frames(1);
        ReadWanted(name);
        // the frames are counted, not timed: none has to wait for a screen
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 0;
        if (WindowBehaviourCheck.Arg("--scale") is { } percent) UiScale.SetOptionScale((200 - int.Parse(percent)) / 100f);
        await window.Prepare();
        // the field moves behind the half transparent frames, and who talks in it has a balloon
        GetViewport().Disable3D = true;
        foreach (var layer in GetTree().Root.FindChildren("*", nameof(CanvasLayer), true, false))
            if (layer is Ms2Godot.World.NpcEmoticons talk) talk.Visible = false;

        RenderingServer.RenderLoopEnabled = false;      // only the frames of a picture are drawn
        drawn = Engine.GetProcessFrames();
        if (WindowBehaviourCheck.Arg("--steps") is { } only)
        {
            await Compare(Steps(only), "the given steps", false);
            return found.Count;
        }
        // "2/3": every third script, from the second on, so that three runs side by side play them all
        var part = WindowBehaviourCheck.Arg("--part", "1/1").Split('/').Select(int.Parse).ToArray();
        foreach (var script in window.Script.Where((_, i) => i % part[1] == part[0] - 1))
            try { await Compare(Steps(script), script, false); }
            catch (Exception e)
            {
                // one script that cannot be played leaves the others their turn
                found.Add("not played|" + script);
                Say($"-- {script}: NOT PLAYED, {e.Message}\n{e.StackTrace}");
            }
        int walks = int.Parse(WindowBehaviourCheck.Arg("--walks", "2")), length = int.Parse(WindowBehaviourCheck.Arg("--length", "25"));
        int seed = int.Parse(WindowBehaviourCheck.Arg("--seed", "1"));
        for (int i = 0; i < walks; i++)
        {
            var random = new Random(seed + i);
            await Compare(Enumerable.Range(0, length).Select(_ => window.Wander(random)).ToList(), $"walk {seed + i}", true);
        }
        foreach (var (reason, n) in wantedSeen) Say($"wanted, {n} times: {reason}");
        Say($"{found.Count} different kinds of difference");
        return found.Count;
    }

    static List<string> Steps(string text) => text.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();

    /// <summary>Plays the steps in both forms and reports what differs; the walk's new differences are shortened.</summary>
    async Task Compare(List<string> steps, string what, bool walk)
    {
        var (movie, native, all) = await Both(steps);
        var news = all.Where(d => found.Add(d.Mark)).ToList();
        Say($"-- {what}: {steps.Count} steps, {all.Count} differences, {news.Count} new");
        full.AppendLine("-- " + what);
        for (int i = 0; i < movie.Count && i < native.Count; i++)
        {
            full.AppendLine($"step {i} \"{movie[i].Step}\": still after {movie[i].Settled} ms of {movie[i].Took} in the movie, {native[i].Settled} of {native[i].Took} in the native window");
            foreach (var d in all.Where(d => d.At == i)) full.AppendLine("    " + d.Words);
        }
        foreach (var d in news)
        {
            Say($"step {d.At} \"{d.Step}\": {d.Words}");
            if (d.Kind is "picture" or "change" or "motion") SavePair(d, movie[d.At], native[d.At]);
        }
        if (walk)
            foreach (var d in news.GroupBy(d => d.At).Select(g => g.First()).Take(4))
                Say($"   shortest for {d.Kind} {d.Subject}: {string.Join("; ", await Shorten(steps.Take(d.At).ToList(), d.Mark))}");
        foreach (var s in movie.Concat(native)) s.Picture?.Dispose();
    }

    async Task<(List<Seen> Movie, List<Seen> Native, List<Difference> Differences)> Both(List<string> steps)
    {
        string form = WindowBehaviourCheck.Arg("--form");
        // the native window first: it says where a part is that moves with what is shown
        places.Clear();
        List<Seen> movie = null, native;
        if (window.PlacesMove)
        {
            keeping = true;
            native = await Play(steps, false);
            keeping = false;
            movie = await Play(steps, form != "native");
            if (form == "movie") native = await Play(steps, true);
        }
        else
        {
            movie = await Play(steps, form != "native");
            native = await Play(steps, form == "movie");
        }
        var all = new List<Difference>();
        for (int i = 0; i < movie.Count && i < native.Count; i++)
            foreach (var d in Differences(i, movie[i], native[i]))
                if (wanted.FirstOrDefault(w => w.Kind.IsMatch(d.Kind) && w.Subject.IsMatch(d.Subject) && w.Step.IsMatch(d.Step)) is { } w)
                    wantedSeen[w.Reason] = wantedSeen.GetValueOrDefault(w.Reason) + 1;
                else all.Add(d);
        return (movie, native, all);
    }

    /// <summary>Leaves out steps, half of them at first and single ones at last, as long as the difference is still there.</summary>
    async Task<List<string>> Shorten(List<string> steps, string mark)
    {
        int tries = 24;
        for (int size = Math.Max(1, steps.Count / 2); ; size = Math.Max(1, size / 2))
        {
            for (int at = steps.Count - 1 - size; at >= 0 && tries > 0; at -= size)
            {
                if (at + size >= steps.Count) continue;
                var less = steps.Take(at).Concat(steps.Skip(at + size)).ToList();
                tries--;
                var (movie, native, all) = await Both(less);
                foreach (var s in movie.Concat(native)) s.Picture?.Dispose();
                if (all.Any(d => d.Mark == mark)) steps = less;
            }
            if (size == 1 || tries <= 0) return steps;
        }
    }

    async Task<List<Seen>> Play(List<string> steps, bool original)
    {
        Settings.OriginalInventory = original;
        window.Fresh();
        nextPlace = 0;
        mouse = new Vector2(-1, -1);
        Move(new Vector2(5, 5));
        await Frames(2);
        Screen().Dispose();
        shown.Clear();
        recorder.Take();
        lock (sounds) sounds.Clear();
        UiSound.Requested = (name, _) => { lock (sounds) sounds.Add(name); };
        var seen = new List<Seen>();
        try
        {
            Open();
            await Look(seen, "open");
            foreach (var step in steps)
            {
                if (step == "reopen")
                {
                    window.CloseAtOnce();
                    await Frames(3);
                    Open();
                }
                else await Do(step);
                await Look(seen, step);
            }
        }
        finally
        {
            foreach (var b in new[] { MouseButton.Left, MouseButton.Right }) if (Input.IsMouseButtonPressed(b)) Button(b, false);
            window.CloseAtOnce();
            UiSound.Requested = null;
            await Frames(4);
        }
        return seen;
    }

    void Open()
    {
        window.Open();
        foreach (var o in window.Askers) { FrameClock.Give(o); recorder.Listen(o, window.Done, window.Ignored); }
        shown.Clear();
        var player = window.Dialog.Host.Player;
        var to = player.External;
        player.External = (name, args) =>
        {
            if (name == "Tooltip" && args.Length > 1)
            {
                string id = CallRecorder.Say(UiHost.FromAs(args[1]));
                if (args[0] is "createTooltip")
                {
                    // a movie hands over a text's key where the native window has the words already
                    string text = TextKey.Replace(CallRecorder.Say(UiHost.FromAs(args[2])), m => player.Translate?.Invoke(m.Value) ?? m.Value) + (args.Length > 3 ? " beside " + Rounded(UiHost.FromAs(args[3])) : "");
                    shown[id] = text;
                    tooltips.Add(text);
                }
                else if (args[0] is "destroyTooltip") shown.Remove(id);
            }
            return to?.Invoke(name, args);
        };
    }

    static readonly System.Text.RegularExpressions.Regex TextKey = new(@"\$s_\w+");

    static string Rounded(object place) => place is IDictionary<string, object> d
        ? string.Join(",", new[] { "x", "y", "width", "height" }.Select(k => Math.Round(Convert.ToDouble(d.TryGetValue(k, out var v) ? v ?? 0d : 0d)))) : CallRecorder.Say(place);

    // ---- what is seen

    /// <summary>Only the window itself is in a picture: the tooltips and the pointer are compared by name, and what the game
    /// shows behind a half transparent frame runs by itself. The nodes do not notice, so the game goes on as ever.</summary>
    void OnlyTheWindow()
    {
        if (window.Dialog is not { } dialog) return;
        static void Hide(Node n) { if (n is CanvasItem item) RenderingServer.CanvasItemSetVisible(item.GetCanvasItem(), false); }
        foreach (var n in dialog.GetParent().GetChildren()) if (n != dialog) Hide(n);
        foreach (var layer in new CanvasLayer[] { TooltipLayer.Instance, MouseCursorLayer.Instance })
            if (layer != null) foreach (var n in layer.GetChildren()) Hide(n);
    }

    ulong drawn;
    Image Screen()
    {
        OnlyTheWindow();
        // the picture's frame carries the time of the frames that were not drawn: what the renderer moves by itself goes on with the game
        ulong frame = Engine.GetProcessFrames();
        RenderingServer.ForceDraw(false, (frame - drawn) / 60.0);
        drawn = frame;
        reading.Start();
        var image = GetViewport().GetTexture().GetImage();
        reading.Stop();
        read++;
        return image;
    }

    readonly System.Diagnostics.Stopwatch reading = new();
    int read;

    /// <summary>Waits until the window stands still and writes down what it shows and asked for.</summary>
    async Task Look(List<Seen> seen, string step)
    {
        // the game's own time (the run has a fixed frame rate): a busy PC changes nothing
        ulong start = Engine.GetProcessFrames();
        long least = step == "open" || step == "reopen" ? 700 : step.StartsWith("over") ? 600 : 400, last = 0;
        WindowLook look = null;
        Image picture = null;
        var parts = window.Dialog == null ? new List<WindowPart>() : window.Parts.ToList();
        bool[] runs = null;
        int[] turns = null;         // how often a square changed, and when it did last
        long[] turned = null;
        while (true)
        {
            using var screen = Screen();
            long now = (long)(Engine.GetProcessFrames() - start) * 1000 / FramesPerSecond;
            var next = WindowLook.Read(screen, window.Area, At);
            if (runs?.Length != next.Count)
                (runs, turns, turned) = (Enumerable.Range(0, next.Count).Select(i => PartAt(parts, next, i)?.Runs == true).ToArray(), new int[next.Count], new long[next.Count]);
            if (look?.Fits(next) == true)
                for (int i = 0; i < next.Count; i++) if (next.Off(look, i) > 2) { turns[i]++; turned[i] = now; }
            last = 0;
            for (int i = 0; i < next.Count; i++) if (!runs[i] && turns[i] < MovesByItself) last = Math.Max(last, turned[i]);
            look = next;
            if (now >= least && now - last >= 250 && window.Ready || now > Longest * (window.Ready ? 1 : 10))
            {
                if (outDir != null) picture = screen.GetRegion(Region(screen));
                break;
            }
            await Frames(PictureEvery - 1);
        }
        var state = new List<(string, string)> { ("open", window.Dialog != null ? "yes" : "no") };
        if (window.Dialog is { } dialog)
        {
            var entity = (Ms2.Avm2.Flash.AsDisplayObject)dialog.Host.Entity;
            state.Add(("place", $"{Math.Round(entity.x)},{Math.Round(entity.y)}"));
            state.Add(("typing", dialog.Host.Player.Focus is Ms2.Avm2.Flash.AsTextField f ? $"\"{f.text}\"" : "no"));
            state.Add(("cursor", CursorDelegate.Current.ToString()));
            state.Add(("tooltip", string.Join(" and ", shown.Values.OrderBy(t => t, StringComparer.Ordinal))));
            state.AddRange(window.State());
        }
        List<string> heard;
        lock (sounds) { heard = sounds.ToList(); sounds.Clear(); }
        seen.Add(new Seen
        {
            Step = step, Calls = recorder.Take(), Sounds = heard, Tooltips = tooltips.ToList(), State = state,
            Look = look, Before = seen.Count > 0 ? seen[^1].Look : null, Picture = picture, Parts = parts, Settled = last, Took = (long)(Engine.GetProcessFrames() - start) * 1000 / FramesPerSecond,
            Held = Input.IsMouseButtonPressed(MouseButton.Left), Turns = turns,
        });
        tooltips.Clear();
    }

    WindowPart PartAt(List<WindowPart> parts, WindowLook look, int square)
    {
        var p = look.Middle(window.Area, square);
        foreach (var part in parts) if (part.Box.HasPoint(p)) return part;
        return null;
    }

    Rect2I Region(Image screen)
    {
        Vector2 a = At(window.Area.Position.X, window.Area.Position.Y), b = At(window.Area.End.X, window.Area.End.Y);
        return new Rect2I((Vector2I)a, (Vector2I)(b - a)).Intersection(new Rect2I(0, 0, screen.GetWidth(), screen.GetHeight()));
    }

    IEnumerable<Difference> Differences(int at, Seen movie, Seen native)
    {
        Difference D(string kind, string subject, string words) => new(at, movie.Step, kind, subject, words, movie.Held);
        foreach (var (kind, a, b) in new[] { ("call", movie.Calls, native.Calls), ("sound", movie.Sounds, native.Sounds) })
        {
            if (a.SequenceEqual(b)) continue;
            var more = new List<string>(b);
            var less = a.Where(x => !more.Remove(x)).ToList();
            foreach (var x in less) yield return D(kind, x.Split('(')[0], $"only the movie asks {kind} {x}");
            foreach (var x in more) yield return D(kind, x.Split('(')[0], $"only the native window asks {kind} {x}");
            if (less.Count + more.Count == 0) yield return D(kind, "order", $"{kind}s in another order: {string.Join(" ", a)}, native {string.Join(" ", b)}");
        }
        foreach (var x in movie.Tooltips.Where(x => !native.Tooltips.Any(y => SameTip(x, y)))) yield return D("tooltip", "movie", "only the movie shows the tooltip " + x);
        foreach (var x in native.Tooltips.Where(x => !movie.Tooltips.Any(y => SameTip(y, x)))) yield return D("tooltip", "native", "only the native window shows the tooltip " + x);
        foreach (var (name, value) in movie.State)
        {
            string other = native.State.Where(s => s.Name == name).Select(s => s.Value).FirstOrDefault();
            if (other != value && !(name == "place" && Near(value, other)) && !(name == "tooltip" && SameTip(value, other))) yield return D("state", name, $"{name}: {value} in the movie, {other ?? "not there"} in the native window");
        }
        // behind a closed window is the game
        if (!movie.Look.Fits(native.Look) || new[] { movie, native }.Any(s => s.State.Contains(("open", "no")))) yield break;
        // the picture, by the parts of the window
        var off = new Dictionary<string, (float Most, WindowPart Part)>();
        var turns = new Dictionary<string, (float Movie, float Native, int Lit)>();
        var restless = new Dictionary<string, bool>();
        for (int i = 0; i < movie.Look.Count; i++)
        {
            var part = PartAt(movie.Parts, movie.Look, i);
            if (part?.Runs == true) continue;
            string name = part?.Name ?? "the rest";
            int most = Math.Max(movie.Turns[i], native.Turns[i]), least = Math.Min(movie.Turns[i], native.Turns[i]);
            if (most >= MovesByItself)
            {
                if (least == 0) restless[name] = movie.Turns[i] > 0;
                continue;
            }
            float d = movie.Look.Off(native.Look, i);
            if (d > off.GetValueOrDefault(name).Most) off[name] = (d, part);
            if (movie.Before == null || native.Before == null || !movie.Look.Fits(movie.Before) || !native.Look.Fits(native.Before)) continue;
            float m = movie.Look.Off(movie.Before, i), n = native.Look.Off(native.Before, i);
            var t = turns.GetValueOrDefault(name);
            turns[name] = (Math.Max(t.Movie, m), Math.Max(t.Native, n), t.Lit);
        }
        foreach (var (name, (most, _)) in off.OrderByDescending(o => o.Value.Most))
            if (most > Apart) yield return D("picture", name, $"{name} looks different ({most:F0} of 255)");
        foreach (var (name, movies) in restless) yield return D("motion", name, $"{name} moves by itself only in the {(movies ? "movie" : "native window")}");
        foreach (var (name, (m, n, _)) in turns)
            if (m > Changed && n < Still) yield return D("change", name, $"{name} changes only in the movie ({m:F0}, native {n:F0})");
            else if (n > Changed && m < Still) yield return D("change", name, $"{name} changes only in the native window ({n:F0}, movie {m:F0})");
        if (movie.Settled > 0 && native.Settled > 0 && Math.Abs(movie.Settled - native.Settled) > TimeApart)
            yield return D("time", "window", $"stands still after {movie.Settled} ms in the movie, after {native.Settled} ms in the native window");
    }

    /// <summary>The same place but for the rounding of a window pushed to the edge.</summary>
    static bool Near(string a, string b)
    {
        if (b == null) return false;
        var (p, q) = (a.Split(','), b.Split(','));
        return p.Length == q.Length && Enumerable.Range(0, p.Length).All(i => Math.Abs(double.Parse(p[i]) - double.Parse(q[i])) <= 1);
    }

    /// <summary>The same words beside the same place, but for its rounding.</summary>
    static bool SameTip(string a, string b)
    {
        if (a == b) return true;
        const string beside = " beside ";
        int i = a.LastIndexOf(beside, StringComparison.Ordinal), j = b?.LastIndexOf(beside, StringComparison.Ordinal) ?? -1;
        return i > 0 && i == j && a[..i] == b[..j] && Regex.IsMatch(a[(i + beside.Length)..] + "," + b[(j + beside.Length)..], @"^[-\d,]+$")
               && Near(a[(i + beside.Length)..], b[(j + beside.Length)..]);
    }

    void SavePair(Difference d, Seen movie, Seen native)
    {
        if (outDir == null || movie.Picture == null || native.Picture == null) return;
        int w = movie.Picture.GetWidth(), h = Math.Max(movie.Picture.GetHeight(), native.Picture.GetHeight());
        using var pair = Image.CreateEmpty(w + native.Picture.GetWidth() + 8, h, false, movie.Picture.GetFormat());
        pair.BlitRect(movie.Picture, new Rect2I(0, 0, w, movie.Picture.GetHeight()), Vector2I.Zero);
        pair.BlitRect(native.Picture, new Rect2I(0, 0, native.Picture.GetWidth(), native.Picture.GetHeight()), new Vector2I(w + 8, 0));
        string file = $"{++pictures:000}-{Regex.Replace(d.Step + "-" + d.Subject, "[^A-Za-z0-9]+", "-")}.png";
        pair.SavePng(Path.Combine(outDir, file));
        Say("   " + file + " (movie, native)");
    }

    /// <summary>tests/behaviour/wanted.tsv: window, kind, subject, step (patterns) and the reason. "bag@KR" is the bag with
    /// data of that locale only.</summary>
    void ReadWanted(string name)
    {
        string here = name + "@" + Ms2.Ui.LobbyFeatures.LocaleOf(Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir));
        // an exported game has no such file in it: --wanted FILE
        foreach (var line in Godot.FileAccess.GetFileAsString(WindowBehaviourCheck.Arg("--wanted", "res://tests/behaviour/wanted.tsv")).Split('\n'))
        {
            if (line.StartsWith('#') || line.Split('\t') is not [var of, var kind, var subject, var step, var reason] || of != name && of != "*" && of != here) continue;
            static Regex Whole(string p) => new("^(?:" + p + ")$", RegexOptions.Singleline);
            wanted.Add(new Wanted(Whole(kind), Whole(subject), Whole(step), reason.Trim()));
        }
    }

    // ---- the hands

    /// <summary>A point of the window on the screen; of a closed one, where it was.</summary>
    Vector2 At(double x, double y)
    {
        if (window.Dialog is { Host.Entity: Ms2.Avm2.Flash.AsDisplayObject e } d)
        {
            stage = d.View.GetGlobalTransformWithCanvas();
            corner = new Vector2((float)e.x, (float)e.y);
            scale = new Vector2((float)e.scaleX, (float)e.scaleY);      // the native map is drawn smaller on a small stage
        }
        return stage * (corner + new Vector2((float)x, (float)y) * scale);
    }

    /// <summary>The places of the native window's play in their order, for the movie's.</summary>
    readonly List<Vector2> places = new();
    int nextPlace;
    bool keeping;

    Vector2 Place(string text)
    {
        if (!window.PlacesMove) return window.Place(text);
        if (keeping) places.Add(window.Place(text));
        return places[nextPlace++];
    }

    Vector2 At(string place) { var p = Place(place); return At(p.X, p.Y); }

    void Move(Vector2 p, MouseButtonMask held = 0)
    {
        GetViewport().WarpMouse(p);     // a drop asks the display for the pointer, not the last event
        Input.ParseInputEvent(new InputEventMouseMotion { Position = p, GlobalPosition = p, Relative = p - mouse, ButtonMask = held });
        mouse = p;
    }

    void Button(MouseButton b, bool down, bool twice = false, bool shift = false) => Input.ParseInputEvent(new InputEventMouseButton
    {
        Position = mouse, GlobalPosition = mouse, ButtonIndex = b, Pressed = down, DoubleClick = twice, ShiftPressed = shift,
        ButtonMask = down ? b == MouseButton.Right ? MouseButtonMask.Right : MouseButtonMask.Left : 0,
    });

    async Task Press(Key key, bool down, int letter = 0)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = letter, Pressed = down });
        await Frames(1);
    }

    /// <summary>Two moves to the place: parts that were just made take the mouse with its second move over them. With the button
    /// held the mouse slides there as a hand does: what is picked up goes with it from the first pixels on.</summary>
    async Task To(Vector2 p, MouseButtonMask held = 0)
    {
        if (held != 0)
        {
            var from = mouse;
            int n = Math.Min(40, (int)(from.DistanceTo(p) / 6));
            for (int i = 1; i < n; i++) { Move(from.Lerp(p, i / (float)n), held); await Frames(1); }
        }
        Move(p + new Vector2(1, 0), held); await Frames(2);
        Move(p, held); await Frames(2);
    }

    async Task Tap(MouseButton b, bool twice = false, bool shift = false)
    {
        Button(b, true, twice, shift); await Frames(2);
        Button(b, false, false, shift); await Frames(2);
    }

    async Task Drag(Vector2 from, Vector2 to)
    {
        await To(from);
        Button(MouseButton.Left, true); await Frames(3);
        for (int i = 1; i <= 6; i++) { Move(from.Lerp(to, i / 6f), MouseButtonMask.Left); await Frames(3); }
        // the game asks every 50 ms of the PC's clock whether the mouse is over a window, and a drop asks for the last answer
        for (int i = 0; i < 2; i++) { System.Threading.Thread.Sleep(55); await Frames(1); }
        Button(MouseButton.Left, false); await Frames(2);
    }

    /// <summary>Carries out one step (docs: game/tests/behaviour/README.md).</summary>
    async Task Do(string step)
    {
        string verb = step.Split(' ')[0], rest = step[verb.Length..].Trim();
        switch (verb)
        {
            case "over": await To(At(rest), Input.IsMouseButtonPressed(MouseButton.Left) ? MouseButtonMask.Left : 0); break;
            case "out": await To(new Vector2(5, 5), Input.IsMouseButtonPressed(MouseButton.Left) ? MouseButtonMask.Left : 0); break;
            case "click": await To(At(rest)); await Tap(MouseButton.Left); break;
            case "right": await To(At(rest)); await Tap(MouseButton.Right); break;
            case "double": await To(At(rest)); await Tap(MouseButton.Left); await Tap(MouseButton.Left, twice: true); break;
            case "shift-click":
                await To(At(rest));
                await Press(Key.Shift, true); await Tap(MouseButton.Left, shift: true); await Press(Key.Shift, false);
                break;
            case "press": await To(At(rest)); Button(MouseButton.Left, true); await Frames(2); break;
            case "release": Button(MouseButton.Left, false); await Frames(2); break;
            case "drag" when rest.Split("->") is [var a, var b]: await Drag(At(a), b.Trim() == "outside" ? new Vector2(5, 5) : At(b)); break;
            case "pull" when rest.Split(" by ") is [var what, var by]:      // by the window's units
                var d = by.Split(',');
                var p = Place(what);
                await Drag(At(p.X, p.Y), At(p.X + float.Parse(d[0]), p.Y + float.Parse(d[1])));
                break;
            case "wheel":
                int space = rest.LastIndexOf(' '), n = int.Parse(rest[(space + 1)..]);
                await To(At(rest[..space]));
                for (int i = 0; i < Math.Abs(n); i++)
                {
                    var wheel = n > 0 ? MouseButton.WheelDown : MouseButton.WheelUp;
                    Button(wheel, true); Button(wheel, false); await Frames(2);
                }
                break;
            case "type":
                foreach (char ch in rest) { var key = (Key)char.ToUpperInvariant(ch); await Press(key, true, ch); await Press(key, false); }
                break;
            case "key": var k = Enum.Parse<Key>(rest); await Press(k, true); await Press(k, false); break;
            case "server": window.Server(rest); await Frames(1); break;
            default: throw new ArgumentException("no step " + step);
        }
    }
}
