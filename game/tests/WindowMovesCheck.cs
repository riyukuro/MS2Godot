using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Drags every window the game opens without a server with the mouse, as a player does (res://tests/window_moves.tscn; no display
/// needed). Each is opened by the HUD's own route, taken by its title bar and pulled to all four edges and to a free place, let go
/// half below the lower edge, closed while the mouse holds it and opened again: it has to stop where <see cref="WindowDragPolicy"/> says, stay where it was let
/// go and come back there. One the original does not let the player move has to stay in its place. What can be moved is measured
/// against the movies by the unit suite's MovablePartsTests; this is the same through the real window, its scale and its input.
/// The pointer has to show its four arrows from the press to the release: the type alone does not say so, the move cursor at rest looks as
/// the plain hand. On a display the picture on the screen is measured too.
/// <para>Args after `--`: --size WxH (1920x1080); --part K/N, every Nth route from the Kth; --only NAME, a part of a route's or
/// controller's name, or "letgo" for the last step alone; --route NAME,NAME, no other route is opened; --window-ui=native|classic; --shot-dir DIR, the measured pictures of the pointer. Runs with --fixed-fps 60: its waits count frames.</para>
/// </summary>
public partial class WindowMovesCheck : Node
{
    public override void _Ready()
    {
        Ms2.Avm2.Flash.Player.TestClock = p => () => p.RT.TimerMs;
        var size = (WindowMovesDriver.Arg("--size") ?? "1920x1080").Split('x');
        GetTree().Root.Size = new Vector2I(int.Parse(size[0]), int.Parse(size[1]));
        CharacterFolder.Shot = new CharacterFolder(1, 1);     // the places are kept in a character's folder
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new WindowMovesDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class WindowMovesDriver : Node
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    const int OpenFrames = 45, CloseFrames = 40;

    internal static string Arg(string name)
    {
        var args = OS.GetCmdlineUserArgs();
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    HudScene hud;
    int failures;
    readonly HashSet<Type> seen = new();
    readonly List<string> moved = new(), stayed = new(), unopened = new(), pointers = new();

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    void Fail(string what) { failures++; GD.Print("window moves: FAIL " + what); }

    public override void _Ready() => _ = Guarded();

    async Task Guarded()
    {
        try { await Run(); }
        catch (Exception e) { Fail(e.ToString()); }
        GD.Print($"window moves: dragged {moved.Count}: {string.Join(" ", moved)}");
        GD.Print($"window moves: stayed {stayed.Count}: {string.Join(" ", stayed)}");
        GD.Print($"window moves: pointer over the bar/while dragged: {string.Join(" ", pointers)}");
        GD.Print($"window moves: opened nothing: {string.Join(" ", unopened)}");
        if (moved.Count == 0 && Arg("--only") == null) Fail("no window was dragged");
        GD.Print("window moves: " + (failures == 0 ? "OK" : $"FAIL ({failures})"));
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    /// <summary>How each moves (tests/Ms2.Ui.Tests/MovableParts.tsv).</summary>
    readonly Dictionary<string, string> rules = System.IO.File.ReadLines(ProjectSettings.GlobalizePath("res://") + "../tests/Ms2.Ui.Tests/MovableParts.tsv")
        .Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')).GroupBy(p => p[0]).ToDictionary(g => g.Key, g => g.First()[2]);

    static (double X, double Y) At(MovieDialog m) => (Rt.ToNumber(m.Host.Get(m.Host.Entity, "x")), Rt.ToNumber(m.Host.Get(m.Host.Entity, "y")));

    /// <summary>The newest shown dialogs of the tree that were not there before.</summary>
    List<MovieDialog> Shown()
    {
        var all = new List<MovieDialog>();
        void Walk(Node n)
        {
            if (n is MovieDialog m)
            {
                if (!m.Released && m.Host?.Entity != null && m.Host.Controller is { IsDialogEntity: true, IsClosed: false, EntityShown: true }) all.Add(m);
                return;
            }
            for (int i = 0, c = n.GetChildCount(); i < c; i++) Walk(n.GetChild(i));
        }
        Walk(GetTree().Root);
        return all;
    }

    // ---- the mouse

    /// <summary>The real pointer goes along: every 50 ms the windows ask the display where it is, and one that lay over another window
    /// there took the arrows of the title bar the check's own mouse was on.</summary>
    void Mouse(Vector2 at, bool? press = null)
    {
        if (OnScreen) GetViewport().WarpMouse(at);
        at = GetTree().Root.GetFinalTransform() * at;
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at, ButtonMask = held || press == false ? MouseButtonMask.Left : 0 });
        if (press is not { } down) return;
        held = down;
        Input.ParseInputEvent(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = down, ButtonMask = down ? MouseButtonMask.Left : 0 });
    }
    bool held;
    /// <summary>The pointer over the place a window is taken by, and while it is dragged.</summary>
    int pointerOver, pointerHeld;
    /// <summary>While it is held: the pictures without the arrows; on a display how wide the pointer is on the screen before and then, in units of the interface.</summary>
    readonly List<string> restHeld = new();
    float wideOver, wideHeld;
    static bool OnScreen => DisplayServer.GetName() != "headless";
    int shots;
    /// <summary>The move cursor with its arrows is 60 units wide, every hand at most 47.</summary>
    const float ArrowsFrom = 50;

    /// <summary>How wide the pointer is on the screen, from a picture of it over one plain colour.</summary>
    async Task<float> PointerWidth()
    {
        float unit = UiScale.For(GetViewport().GetVisibleRect().Size) * GetTree().Root.GetFinalTransform().Scale.X;
        int back = (int)(12 * unit), room = (int)(78 * unit);
        var at = (Vector2I)(GetTree().Root.GetFinalTransform() * MouseCursorLayer.Instance.PointerAt) - new Vector2I(back, back);
        var ground = new CanvasLayer { Layer = UiCanvasOrder.MouseCursor - 1 };
        ground.AddChild(new ColorRect { Color = new Color(0.32f, 0.45f, 0.36f), Size = GetViewport().GetVisibleRect().Size, MouseFilter = Control.MouseFilterEnum.Ignore });
        GetTree().Root.AddChild(ground);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var all = GetTree().Root.GetTexture().GetImage();
        ground.QueueFree();
        using var picture = all.GetRegion(new Rect2I(at, new Vector2I(room, room)).Intersection(new Rect2I(Vector2I.Zero, all.GetSize())));
        if (Arg("--shot-dir") is { } dir) picture.SavePng($"{dir}/pointer-{shots++:00}.png");
        var plain = picture.GetPixel(0, 0);
        int left = int.MaxValue, right = -1;
        for (int y = 0; y < picture.GetHeight(); y++)
            for (int x = 0; x < picture.GetWidth(); x++)
            {
                var c = picture.GetPixel(x, y);
                if (Math.Abs(c.R - plain.R) + Math.Abs(c.G - plain.G) + Math.Abs(c.B - plain.B) > .15f) (left, right) = (Math.Min(left, x), Math.Max(right, x));
            }
        return right < 0 ? 0 : (right - left + 1) / unit;
    }

    /// <summary>Takes a window at a place of its stage and lets it go this far from there, in units of the stage.</summary>
    async Task Drag(MovieDialog m, double x, double y, double dx, double dy, bool look = false)
    {
        var scale = GetViewport().GetVisibleRect().Size / new Vector2((float)m.Player.StageW, (float)m.Player.StageH);
        Vector2 Pixel(double sx, double sy) => new Vector2((float)sx, (float)sy) * scale;
        Mouse(Pixel(x, y));
        await Frames(2);
        pointerOver = MouseCursorLayer.Cursor?.GetCursorType() ?? -1;
        restHeld.Clear();
        (wideOver, wideHeld) = (0, 0);
        void Looks(string when) { if (MouseCursorLayer.Cursor?.Pressed != true) restHeld.Add(when); }
        if (look && OnScreen) wideOver = await PointerWidth();
        Mouse(Pixel(x, y), true);
        await Frames(2);
        pointerHeld = MouseCursorLayer.Cursor?.GetCursorType() ?? -1;
        Looks("pressed");
        for (int i = 1; i <= 4; i++)
        {
            Mouse(Pixel(x + dx * i / 4, y + dy * i / 4));
            await Frames(1);
            if (MouseCursorLayer.Cursor?.GetCursorType() is { } now && now != pointerHeld) pointerHeld = now;
            Looks($"step {i}");
        }
        await Frames(8);     // a movie takes the mouse at its own rate, which can be lower than ours
        Looks("held");
        if (look && OnScreen) wideHeld = await PointerWidth();
        Mouse(Pixel(x + dx, y + dy), false);
        await Frames(3);
    }

    // ---- the windows

    IEnumerable<(string Name, Action Open)> Routes()
    {
        foreach (int id in GameMenuBindings.BoundUiIds.OrderBy(i => i))
            yield return ($"0x{id:x}", () => typeof(HudScene).GetMethod("GameMenuToggle", Any)!.Invoke(hud, new object[] { id }));
        foreach (var x in typeof(HudScene).GetMethods(Any)
                     .Where(x => x.DeclaringType == typeof(HudScene) && x.GetParameters().Length == 0 && !x.IsSpecialName && (x.ReturnType == typeof(void) || x.ReturnType == typeof(bool))
                         && (x.Name.StartsWith("Open", StringComparison.Ordinal) || x.Name.StartsWith("Toggle", StringComparison.Ordinal))
                         && !x.Name.EndsWith("Shot", StringComparison.Ordinal) && !DialogCloseAllDriver.NotWindows.Contains(x.Name))
                     .OrderBy(x => x.Name, StringComparer.Ordinal))
            yield return (x.Name, () => x.Invoke(hud, null));
        // what an item or the server opens
        var tables = (UiModel)typeof(HudScene).GetField("hudModel", Any)!.GetValue(hud);
        if (tables.Tables.StoryBooks.Ids.Order().FirstOrDefault() is var book and not 0) yield return ("StoryBook", () => Call("StoryBookPacket", book));
        yield return ("ChangeJob", () => Call("ShowChangeJob", Call("NewChangeJob")));
        yield return ("OpenGameOption", () => typeof(HudScene).GetMethod("OpenGameOption", Any)!.Invoke(hud, new object[] { 0 }));
        // only a server opens it: the board the other checks show
        yield return ("ServerWindow", () => typeof(HudScene).GetMethod("ServerWindowShot", Any)!.Invoke(hud, null));
        object Call(string method, params object[] args) => typeof(HudScene).GetMethod(method, Any)!.Invoke(hud, args);
        // the battles' too, with fighters of the checks' own
        void Battle(string host, object shown) => typeof(HudScene).GetMethod(host, Any, [shown.GetType()])!.Invoke(hud, [shown]);
        var model = (UiModel)typeof(HudScene).GetField("hudModel", Any)!.GetValue(hud);
        yield return ("BattleRanking", () => Battle("HostPvpRanking", PvpStock.RankingOf(PvpStock.Ranking(6))));
        yield return ("BattleResult", () => Battle("HostPvpResult", PvpStock.ResultOf(PvpStock.Ranking(6), model)));
        yield return ("BattleTeamScore", () => Battle("HostTeamScore", PvpStock.ScoreOf(PvpStock.Teams(4))));
        yield return ("BattleTeamResult", () => Battle("HostTeamResult", PvpStock.TeamResultOf(PvpStock.Teams(4), model)));
        yield return ("BattleGuildResult", () => Battle("HostGuildTeamResult", PvpStock.GuildResultOf(model)));
        yield return ("WorldChampion", () => ((WorldChampionRewardDialogController)typeof(HudScene).GetMethod("EnsureWorldChampion", Any)!.Invoke(hud, null))!.OnPacket(PvpStock.Season(model, 25, 4)));
        yield return ("PrizeMoney", () => Battle("OnUgcOxStage", new Ms2.Net.Packets.UgcOxStage(Ms2.Net.Packets.UgcOxStage.First, 1, 1, 1, 1_250_000, 125_000)));
    }

    async Task Run()
    {
        while ((hud = GetTree().CurrentScene as HudScene) == null || !Field.LoadComplete) await Frames(1);
        await Frames(30);
        var part = (Arg("--part") ?? "1/1").Split('/').Select(int.Parse).ToArray();
        string only = Arg("--only");
        var routes = Arg("--route")?.Split(',');
        int n = 0;
        foreach (var (name, open) in only == "letgo" ? [] : Routes())
        {
            if (routes?.Contains(name) == false || n++ % part[1] != part[0] - 1) continue;
            CloseAll();
            await Frames(2);
            var before = Shown();
            try { open(); } catch (Exception) { }
            await Frames(OpenFrames);
            var opened = Shown().Except(before).ToList();
            if (opened.Count == 0) { unopened.Add(name); continue; }
            foreach (var m in opened)
            {
                if (!IsInstanceValid(m) || m.Released || m.Host?.Entity == null) continue;
                var type = m.Host.Controller.GetType();
                if (only != null && !name.Contains(only, StringComparison.OrdinalIgnoreCase) && !type.Name.Contains(only, StringComparison.OrdinalIgnoreCase)) continue;
                if (!seen.Add(type)) continue;
                try { await Check($"{type.Name} ({name})", m, open, before, opened.Count == 1); }
                catch (Exception e) { Fail($"{type.Name} ({name}): {e.GetBaseException()}"); }
            }
        }
        CloseAll();
        await Frames(CloseFrames);
        if (part[0] == 1 && routes == null && only is null or "letgo") await LetGoOverOthers();
    }

    // ---- let go over another window

    /// <summary>A window let go while another one lies over the mouse stays there: each kind over each kind, both ways, the chat's
    /// text field with its cursor in it too.</summary>
    async Task LetGoOverOthers()
    {
        MovieDialog Chat() => ((System.Collections.IList)typeof(HudScene).GetField("messengers", Any)!.GetValue(hud))![0] is { } c ? (MovieDialog)c.GetType().GetField("Item1")!.GetValue(c) : null;
        int tried = 0;
        foreach (var (what, first, second) in new[]
                 {
                     ("one the engine draws over one the engine draws", typeof(AchieveController), typeof(InventoryController)),
                     ("the bag over the trophies", typeof(InventoryController), typeof(AchieveController)),
                     ("one the engine draws over a movie", typeof(InventoryController), null),
                     ("a movie over one the engine draws", null, typeof(InventoryController)),
                     ("a window over the chat's text field", typeof(InventoryController), typeof(MessengerController)),
                     ("a movie over the chat's text field", null, typeof(MessengerController)),
                     ("the chat over a window", typeof(MessengerController), typeof(InventoryController)),
                 })
        {
            CloseAll();
            await Frames(4);
            async Task<MovieDialog> Get(Type type)
            {
                if (type == typeof(MessengerController)) return Chat();
                var names = type == null ? MovieRoutes : new[] { type == typeof(AchieveController) ? "OpenAchieve" : "OpenInventory" };
                foreach (var (_, open) in names.Select(n => Routes().FirstOrDefault(r => r.Name == n)).Where(r => r.Open != null))
                {
                    var before = Shown();
                    try { open(); } catch (Exception) { }
                    await Frames(2);
                    var got = Shown().Except(before).ToList();
                    if (got.FirstOrDefault(m => type == null ? !Drawn(m) && m.Host.Controller.IsDraggable : m.Host.Controller.GetType() == type) is { } found) { await Frames(OpenFrames); return found; }
                    foreach (var m in got) try { m.Host.Controller.CloseAtOnce(); } catch (Exception) { }
                }
                return null;
            }
            var a = await Get(first);
            var b = await Get(second);
            if (a?.Host?.Entity == null || b?.Host?.Entity == null) { Fail($"{what}: no window to try it with ({first?.Name ?? "a movie"}, {second?.Name ?? "a movie"})"); continue; }
            if (await LetGoOver(what, a, b)) tried++;
        }
        CloseAll();
        GD.Print($"window moves: let go over another window: {tried} of 7");
    }

    async Task<bool> LetGoOver(string what, MovieDialog a, MovieDialog b)
    {
        double sw = a.Player.StageW, sh = a.Player.StageH;
        // the chat comes back where an earlier run let it go, there the other window would cover its text field or its bar: into its corner first
        foreach (var m in new[] { a, b })
            if (ChatOf(m) is { } corner) { m.Host.Set(m.Host.Entity, "x", 0.0); m.Host.Set(m.Host.Entity, "y", sh - corner.Height - 40); }
        if (a.Host.Controller is not MessengerController) { a.Host.Set(a.Host.Entity, "x", sw * .55); a.Host.Set(a.Host.Entity, "y", 60.0); }
        // beside the chat, whose bar it would cover
        bool aside = a.Host.Controller is MessengerController;
        if (b.Host.Controller is not MessengerController) { b.Host.Set(b.Host.Entity, "x", aside ? sw * .5 : 20.0); b.Host.Set(b.Host.Entity, "y", 60.0); }
        await Frames(4);
        var scale = GetViewport().GetVisibleRect().Size / new Vector2((float)sw, (float)sh);
        Vector2 end = default;
        if (b.Host.Controller is MessengerController)
        {
            if (ChatOf(b) is not { } field) { Fail($"{what}: the chat is not drawn by the engine"); return false; }
            var (cx, cy) = At(b);
            end = new Vector2((float)(cx + field.FieldRect.X + field.FieldRect.W / 2), (float)(cy + field.FieldRect.Y + field.FieldRect.H / 2)) * scale;
            Mouse(end, true); await Frames(1); Mouse(end, false); await Frames(4);
            if (field.Field?.Focused != true) { Fail($"{what}: the text field has no cursor"); return false; }
        }
        else
        {
            var size = GetViewport().GetVisibleRect().Size;
            for (float y = size.Y * .3f; y < size.Y && end == default; y += 20)
                for (float x = aside ? size.X * .5f : 60; x < size.X * (aside ? 1 : .4f) && end == default; x += 20)
                    if (b.View.HitsShapesAt(new(x, y)) && b.View.HitsShapesAt(new(x + 30, y + 30))) end = new(x + 15, y + 15);
        }
        if (end == default || !b.View.HitsShapesAt(end)) { Fail($"{what}: the other window is not under the mouse"); return false; }
        // where the first is taken: along its bar, or for one without a bar along its top and its lower edge
        var box = (a.Host.Child("m_dragBar") as AsDisplayObject ?? (AsDisplayObject)a.Host.Entity).GetBounds(null);
        if (ChatOf(a) is { } chat) { var (cx, cy) = At(a); box = new(cx + chat.BarRect.X, cy + chat.BarRect.Y, chat.BarRect.W, chat.BarRect.H); }
        foreach (double down in new[] { Math.Min(box.H / 2, 20), 6, 14, box.H - 6 })
            foreach (double share in new[] { 0.5, 0.35, 0.65, 0.2, 0.8, 0.95 })
            {
                var from = new Vector2((float)(box.X + box.W * share), (float)(box.Y + down)) * scale;
                if (!a.View.HitsShapesAt(from)) continue;
                // a message box over the window would take the press
                if (MessageBoxQueue.Current() is { } asks) { GD.Print($"window moves: {what}: put away the box \"{asks.Msg}\""); MessageBoxQueue.Clear(1); await Frames(CloseFrames); }
                var home = At(a);
                Mouse(from); await Frames(2);
                Mouse(from, true); await Frames(2);
                Mouse(from + new Vector2(6, 6)); await Frames(4);
                b.Host.Player.External.Invoke(b.Host.Id, new object[] { "OnTopMostLayer" });      // the press has lifted the first; the other one comes over it
                await Frames(2);
                if (!(bool)typeof(As3View).GetMethod("DrawnOver", Any)!.Invoke(b.View, new object[] { a.View })!) { Mouse(from, false); Fail($"{what}: the other window does not come over it"); return false; }
                for (int i = 1; i <= 6; i++) { Mouse(from.Lerp(end, i / 6f)); await Frames(2); }
                await Frames(6);
                if (At(a) == home) { Mouse(end, false); await Frames(2); continue; }
                Mouse(end, false);
                await Frames(8);
                var left = At(a);
                foreach (var on in new[] { new Vector2(.5f, .5f), new Vector2(.7f, .3f) }) { Mouse(GetViewport().GetVisibleRect().Size * on); await Frames(8); }
                var now = At(a);
                GD.Print($"window moves: {what}: {a.Host.Controller.GetType().Name} {home.X:0},{home.Y:0} -> {left.X:0},{left.Y:0} over {b.Host.Controller.GetType().Name}, then {now.X:0},{now.Y:0}");
                if (now != left) Fail($"{what}: let go at {left.X:0},{left.Y:0}, it still follows the mouse to {now.X:0},{now.Y:0}");
                Mouse(GetViewport().GetVisibleRect().Size * .5f, false);
                await Frames(2);
                return true;
            }
        Fail($"{what}: {a.Host.Controller.GetType().Name} is not taken along{(MessageBoxQueue.Current() is { } over ? $", the box \"{over.Msg}\" is over it" : "")}");
        return false;
    }

    static ChatWindow ChatOf(MovieDialog m) => (m.Host.Controller as MessengerController)?.Native as ChatWindow;

    /// <summary>Windows only their movies draw, for what is tried with one.</summary>
    static readonly string[] MovieRoutes = { "ToggleCloset", "OpenVip", "OpenMentoring", "OpenGameRanking", "OpenStampEvent" };
    static bool Drawn(MovieDialog m) => m.View.Native != null;

    void CloseAll()
    {
        foreach (var m in Shown()) if (m.Host.Controller is { AlwaysOn: false } c) try { c.CloseAtOnce(); } catch (Exception) { }
        MessageBoxQueue.Clear(1);
    }

    async Task Check(string name, MovieDialog m, Action open, List<MovieDialog> before, bool alone)
    {
        var c = m.Host.Controller;
        await Frames(2);
        bool Gone() => !IsInstanceValid(m) || m.Released || m.Host?.Entity == null || c.IsClosed;
        void Same(string what, (double X, double Y) wanted)
        {
            if (Gone()) { Fail($"{name}: {what}: the window is gone"); return; }
            var at = At(m);
            if (Math.Abs(at.X - wanted.X) > 3 || Math.Abs(at.Y - wanted.Y) > 3) Fail($"{name}: {what}: at {at.X:0.#},{at.Y:0.#}, wanted {wanted.X:0.#},{wanted.Y:0.#}");
        }

        string rule = rules.GetValueOrDefault(c.GetType().Name.Replace("Controller", "")) ?? "no row";
        if (rule == "part") return;      // docks, by rules of its own: DockedPartsTests
        if ((rule is "bar" or "kept" or "forgets") != c.IsDraggable) Fail($"{name}: MovableParts.tsv says {rule}, the window {(c.IsDraggable ? "can" : "cannot")} be dragged");
        var home = At(m);
        // a window without a bar of that name is held anywhere
        if (!c.IsDraggable || (m.Host.Child("m_dragBar") ?? m.Host.Entity) is not AsDisplayObject bar)
        {
            var b = ((AsDisplayObject)m.Host.Entity).GetBounds(null);
            await Drag(m, Math.Clamp(b.X + b.W / 2, 2, m.Player.StageW - 2), Math.Clamp(b.Y + 14, 2, m.Player.StageH - 2), 40, 30);
            if (!Gone()) Same("dragged, but it is fixed", home);
            stayed.Add(c.GetType().Name);
            return;
        }

        // where the bar lies under the mouse: other parts can lie over its middle
        var r = bar.GetBounds(null);
        (double X, double Y)? grip = null;
        foreach (double share in new[] { 0.5, 0.35, 0.65, 0.2, 0.8, 0.1 })
        {
            var at = At(m);
            double x = r.X + r.W * share, y = r.Y + Math.Min(r.H / 2, 20);
            await Drag(m, x, y, home.X > 60 ? -40 : 40, home.Y > 60 ? -30 : 30, look: true);
            if (Gone()) { Fail($"{name}: a press on its title bar closed it"); return; }
            var now = At(m);
            if (now == at) continue;
            grip = (x - at.X, y - at.Y);
            pointers.Add($"{c.GetType().Name}={pointerOver}/{pointerHeld}");
            if (pointerOver != CursorDelegate.Move || pointerHeld != CursorDelegate.Move) Fail($"{name}: the pointer over its title bar is of type {pointerOver}, dragged {pointerHeld}: not the four arrows");
            else if (restHeld.Count > 0) Fail($"{name}: the pointer has no arrows ({string.Join(", ", restHeld)})");
            else if (OnScreen && (wideHeld < ArrowsFrom || wideOver >= ArrowsFrom)) Fail($"{name}: the pointer on the screen is {wideOver:0.#} wide over the bar and {wideHeld:0.#} while dragged: no arrows are drawn");
            if (OnScreen) GD.Print($"window moves: {name}: the pointer is {wideOver:0.#} wide over the bar, {wideHeld:0.#} while dragged");
            break;
        }
        if (grip is not { } g) { Fail($"{name}: cannot be dragged by its title bar"); return; }

        async Task To(double x, double y) { var at = At(m); await Drag(m, at.X + g.X, at.Y + g.Y, x - at.X, y - at.Y); }
        double sw = m.Player.StageW, sh = m.Player.StageH;
        var box = c.DialogBounds();
        var (minX, minY, maxX, maxY) = WindowDragPolicy.ClampBounds(sw, sh, (float)box.Width, (float)box.Height, (float)typeof(UiController).GetMethod("WindowTitleBarHeight", Any)!.Invoke(c, null)!,
            counted: (float?)typeof(UiController).GetProperty("CountedHeight", Any)!.GetValue(c));
        (double, double) Held(double x, double y) => (Math.Clamp(x, minX, maxX), Math.Clamp(y, minY, maxY));
        await To(Held(80, 60).Item1, Held(80, 60).Item2); Same("a free place", Held(80, 60));
        await To(-sw, 60); Same("the left edge", Held(-sw, 60));
        await To(2 * sw, 60); Same("the right edge", Held(2 * sw, 60));
        await To(50, -sh); Same("the upper edge", Held(50, -sh));
        await To(50, 2 * sh); Same("the lower edge", Held(50, 2 * sh));
        if (Gone()) return;
        var left = At(m);
        if (Arg("--only") != null) GD.Print($"window moves: {name}: {box}, bar {r.Y - home.Y:0.#}+{r.H:0.#}, stage {sw}x{sh}; now {c.DialogBounds()}, may go to {maxX:0.#},{maxY:0.#}");
        // Escape while it is held: neither the window nor its arrows stay
        var scale = GetViewport().GetVisibleRect().Size / new Vector2((float)sw, (float)sh);
        var on = new Vector2((float)(left.X + g.X), (float)(left.Y + g.Y)) * scale;
        Mouse(on); await Frames(2);
        Mouse(on, true); await Frames(2);
        c.Close();
        await Frames(CloseFrames);
        if (!Gone()) c.CloseAtOnce();
        await Frames(2);
        int stays = MouseCursorLayer.Cursor?.GetCursorType() ?? -1;
        Mouse(on, false); await Frames(2);
        Mouse(on + new Vector2(1, 0)); await Frames(2);
        // what lies under it can have the arrows of its own, as the chat's bar
        if (stays == CursorDelegate.Move && MouseCursorLayer.Cursor?.GetCursorType() != stays) Fail($"{name}: closed while it was dragged, its arrows stay");
        CloseAll();
        await Frames(2);
        try { open(); } catch (Exception) { }
        await Frames(OpenFrames);
        if (Shown().Except(before).FirstOrDefault(o => o.Host.Controller.GetType() == c.GetType()) is not { } again) { Fail($"{name}: does not open again"); return; }
        (m, c) = (again, again.Host.Controller);
        if (alone) Same("opened again", rule == "forgets" ? home : left);
        moved.Add(c.GetType().Name);
    }
}
