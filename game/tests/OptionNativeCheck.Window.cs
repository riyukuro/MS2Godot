using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The part with what happens to the desktop's window while it is open, and what its opening costs.</summary>
public partial class OptionNativeDriver
{
    async Task Mouse(Vector2 at, bool down)
    {
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at, ButtonMask = down ? 0 : MouseButtonMask.Left });
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = at, GlobalPosition = at, Pressed = down, ButtonMask = down ? MouseButtonMask.Left : 0 });
        await Frames(2);
    }

    async Task Press(OptionBox b, double along = .5)
    {
        var at = On(b.X + b.Width * along, b.Y + b.Height / 2);
        await Mouse(at, true);
        await Mouse(at, false);
    }

    OptionControl RowOf(string name) => Window?.Rows.FirstOrDefault(c => c.Name == name);

    /// <summary>Opens the page of a row and brings it into the view.</summary>
    async Task<OptionControl> Reach(string name)
    {
        foreach (int n in Numbers())
        {
            if (!Host.ShowTab(n) || Window.OnKeys || RowOf(name) is not { } c) continue;
            Window.Scroll.MoveTo((int)Math.Max(0, c.Y - 200));
            await Frames(3);
            return c;
        }
        Check(false, name + " is on no page");
        return null;
    }

    int PageNow => Host.Movie.Dialog.Tab;

    /// <summary>The button in the search field and that in the filter of the keys are the other windows' (bag, shop, quest journal): most of
    /// it is yellow under the mouse, and none at rest.</summary>
    async Task Magnifiers()
    {
        await Magnifier("search", OptionWindow.GoBox);
        foreach (int n in Numbers())
        {
            if (!Host.ShowTab(n) || !Window.OnKeys) continue;
            await Magnifier("filter", Window.Box(new(OptionSpot.FilterClear)));
            return;
        }
        Check(false, "no page has the keys");
    }

    async Task Magnifier(string what, OptionBox b)
    {
        foreach (bool over in new[] { false, true })
        {
            var at = over ? On(b.X + 3, b.Y + 3) : new Vector2(1, 1);       // the pointer's picture would hide the middle
            Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
            await Seconds(.6);
            if (MouseCursorLayer.Instance is { } cursor) cursor.Visible = false;
            await Frames(2);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            var box = (Rect2I)On(b);
            int yellow = 0;
            for (int y = box.Position.Y; y < box.End.Y; y++)
                for (int x = box.Position.X; x < box.End.X; x++)
                    if (image.GetPixel(x, y) is { R8: > 200, G8: > 140, B8: < 110 }) yellow++;
            double share = yellow / (double)Math.Max(1, box.Area);
            GD.Print(FormattableString.Invariant($"option native: the {what}'s button, mouse over it {over}: {share:0.00} yellow"));
            Check(over ? share > .4 : share < .05, FormattableString.Invariant($"the {what}'s button is not the other windows' one: {share:0.00} yellow with the mouse {(over ? "over it" : "away")}"));
            Save(image, $"{what}-{(over ? "over" : "rest")}");
            if (MouseCursorLayer.Instance is { } shown) shown.Visible = true;
        }
    }

    /// <summary>
    /// The option "Original windows" pressed and applied in the window itself brings the original one, on the same page, and the other way
    /// round; closing and opening in one frame leaves one open window; an open list closes with Escape first; a larger text keeps the place;
    /// ten openings of each window with what they cost.
    /// </summary>
    async Task Switching()
    {
        Settings.OriginalInventory = Settings.ScreenReader = false;     // a run before this one may have saved it
        await Open();
        await Magnifiers();
        if (await Reach("m_originalInventory") is not { } original) return;
        int page = PageNow;
        await Press(Window.BoxOf(original), .05);
        Check(original.Selected && Window.Form.ApplyEnabled, "a click ticks \"Original windows\"");
        Check(Window != null && Native, "nothing changes before Apply");
        await Press(OptionWindow.ApplyBox);
        await Frames(20);
        Check(!Native && View.Movie != null && Window == null && Host is { IsClosed: false }, "Apply brings the original window at once");
        Check(PageNow == page, $"the original window shows page {PageNow}, not {page}");
        await Shot("original");
        await HoldOriginal("m_sliderUI");
        await Reopened("original");
        Host.ShowTab(page);
        await Frames(5);
        Settings.OriginalInventory = false;
        View.DrawingChanged();
        await Frames(20);
        Check(Window != null && Host is { IsClosed: false }, "without the option the new window is back at once");
        Check(PageNow == page, $"the new window shows page {PageNow}, not {page}");
        await Reopened("native");

        // the screen reader reads the movie: ticked in the window itself, as the option above
        Host.ShowTab(page);
        if (await Reach("m_screenReader") is not { } reader) return;
        page = PageNow;
        await Press(Window.BoxOf(reader), .05);
        await Press(OptionWindow.ApplyBox);
        await Frames(20);
        Check(Settings.ScreenReader && Window == null && View.Movie != null && Host is { IsClosed: false }, "with the screen reader the window it can read is there at once");
        Check(PageNow == page, $"it shows page {PageNow}, not {page}");
        await Reopened("original");
        Settings.ScreenReader = false;
        ScreenReaderLayer.Sync();
        View.DrawingChanged();
        await Frames(20);
        Check(Window != null && Host is { IsClosed: false }, "without it the new window is back at once");
        Host.ShowTab(page);
        await Frames(5);

        // a list that is open: its place, and that Escape takes it first
        var (name, number) = Window.Form.Groups.SelectMany(g => g.Sheets).Where(s => s.Listed).Select(s => Host.ShowTab(s.Index) && !Window.OnKeys
            ? (Window.Rows.FirstOrDefault(c => c is { Shown: true, Dimmed: false, Kind: OptionKind.Drop } && c.Items.Count > 1)?.Name, s.Index) : (null, 0)).First(x => x.Item1 != null);
        Host.ShowTab(number);
        var drop = await Reach(name);
        await Press(Window.BoxOf(drop), .3);
        Check(Window.MenuOpen && Window.MenuOwner == drop, "a click opens the list");
        var menu = Window.MenuBox;
        Check(Math.Abs(menu.X - Window.BoxOf(drop).X) < .5 && Math.Abs(menu.Width - Window.BoxOf(drop).Width) < .5, $"the list {menu} stands under its box {Window.BoxOf(drop)}");
        await Shot("list");
        Check(View.Escape() && !Window.MenuOpen && Host is { IsClosed: false }, "Escape closes the list and not the window");
        await Frames(2);

        // the bubble over a slider while it is held
        string slides = Window.Form.Groups.SelectMany(g => g.Sheets).Where(s => s.Listed).Select(s => Host.ShowTab(s.Index) && !Window.OnKeys
            ? Window.Rows.FirstOrDefault(c => c is { Shown: true, Dimmed: false, Kind: OptionKind.Slider })?.Name : null).First(x => x != null);
        var slider = await Reach(slides);
        float before = slider.Value;
        var hold = Window.BoxOf(slider);
        var from = On(hold.X + OptionWindow.ThumbAt(slider) + 11, hold.Y + 10);
        await Mouse(from, true);
        // to the side it is not on, whatever its value is
        var to = On(hold.X + (OptionWindow.ThumbAt(slider) > hold.Width / 2 ? 60 : hold.Width - 60), hold.Y + 10);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = to, GlobalPosition = to, ButtonMask = MouseButtonMask.Left });
        Check(await Until(() => Window.Held == slider && slider.Value != before, 60), "a held slider follows the mouse");
        await Frames(30);
        await Shot("held");
        await Mouse(to, false);
        Check(Window.Held == null, "and is let go");

        // larger letters while the window is open
        var last = await Reach("m_textSize") ?? drop;
        var (sheet, place, size) = (Window.Page, Window.Scroll.First, Settings.TextSize);
        Window.Form.SetSelectedIndex("m_textSize", last.Items.Count - 1);
        if (!Window.Form.ApplyEnabled) Window.Form.SetApplyEnabled(true);
        Window.Form.Apply();
        await Frames(20);
        Check(Settings.TextSize > size, $"the texts are larger after Apply: {Settings.TextSize}, before {size}");
        Check(Window != null && Window.Page == sheet && Window.Scroll.First == place, "the window keeps its page and place with larger texts");
        await Shot("larger");
        Settings.TextSize = size;

        Host.Movie.Close();
        Check(await Until(() => View.Movie == null, 200), "the dialog closes");
        foreach (bool movie in new[] { false, true, false, true }) await Cost(movie);
        Settings.OriginalInventory = false;
    }

    static AsDisplayObject Clip(AsDisplayObject of, string name)
    {
        if (of is not AsContainer c) return null;
        for (int i = 0; i < c.numChildren; i++)
        {
            var k = c.getChildAt(i);
            if (k == null || !k.visible) continue;
            if (k.name == name || (k = Clip(k, name)) != null) return k;
        }
        return null;
    }

    /// <summary>A picture of the original's slider while it is held and drawn along, to lay beside the new window's.</summary>
    async Task HoldOriginal(string name)
    {
        AsDisplayObject slider = null;
        string seen = "";
        foreach (int n in Numbers())
        {
            if (!Host.ShowTab(n)) continue;
            seen += n + " ";
            if (await Until(() => (slider = Clip(View.Movie?.Host.Entity as AsDisplayObject, name)) != null, 10)) break;
        }
        var thumb = Clip(slider, "thumb");
        if (thumb == null) { Check(false, $"the original shows no {name} (pages {seen}, slider {slider?.name})"); return; }
        Vector2 At(double along)
        {
            var (x, y) = thumb.LocalToGlobal(11 + along, 10);
            return View.Movie.View.GetGlobalTransformWithCanvas() * new Vector2((float)x, (float)y);
        }
        Vector2 from = At(0), to = At(60);
        await Mouse(from, true);
        await Frames(10);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = to, GlobalPosition = to, ButtonMask = MouseButtonMask.Left });
        await Frames(30);
        GD.Print($"option native: the original's bubble while held: {(Clip(slider, "m_tooltip") != null ? "shows" : "hidden")}");
        await Shot("original-held");
        await Mouse(to, false);
    }

    int Views() => hud.FindChildren("*", "", true, false).OfType<MovieDialog>().Count(m => !m.IsQueuedForDeletion() && m.Host?.Controller is GameOptionController);

    /// <summary>
    /// Close and open in one frame: a dialog that fades out takes no order to open, so nothing or one window is left, and the next order
    /// opens one that works.
    /// </summary>
    async Task Reopened(string which)
    {
        bool native = Window != null;
        Host.Movie.Close();
        Ask();
        await Frames(90);
        bool open = !Host.IsClosed;
        GD.Print($"option native: {which}, closed and asked for in one frame: {(open ? "open" : "closed")}");
        Check(Views() == (open ? 1 : 0), $"{which}: {Views()} options windows are there, the dialog is {(open ? "open" : "closed")}");
        if (!open) Ask();
        await Frames(40);
        Check(View.Movie != null && Host is { IsClosed: false } && (Window != null) == native, $"{which}: the next order opens it");
        Check(Host.ShowTab(2) && Host.ShowTab(1), $"{which}: its pages open");
        Check(Views() == 1, $"{which}: {Views()} options windows are there");
    }

    void Ask() => typeof(HudScene).GetMethod("OpenGameOption", Private)!.Invoke(hud, new object[] { 0 });

    static (double Textures, double Objects, double Resources) Kept() => (RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TextureMemUsed) / 1048576.0,
        Performance.GetMonitor(Performance.Monitor.ObjectNodeCount), Performance.GetMonitor(Performance.Monitor.ObjectResourceCount));

    /// <summary>What windows closed again leave behind: no picture, no node.</summary>
    void Freed(string which, (double Textures, double Objects, double Resources) first, (double Textures, double Objects, double Resources) last, int times)
    {
        GD.Print($"   {which}, opened and closed {times} times more: textures {last.Textures - first.Textures:+0.0;-0.0;0} MB, nodes {last.Objects - first.Objects:+0;-0;0}, resources {last.Resources - first.Resources:+0;-0;0}");
        Check(last.Textures - first.Textures < 2, $"{which}: closed windows keep {last.Textures - first.Textures:0.0} MB of textures");
        Check(last.Objects - first.Objects < times, $"{which}: closed windows keep {last.Objects - first.Objects} nodes");
    }

    /// <summary>An open window nobody touches: its frames allocate nothing, and what it adds to the frame's draw calls.</summary>
    async Task Idle(string which)
    {
        await Seconds(1);
        double with = Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
        if (View.Movie.View.Native is Node canvas)
        {
            for (int i = 0; i < 60; i++) canvas._Process(1 / 60.0);
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 600; i++) canvas._Process(1 / 60.0);
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            GD.Print($"   {which}: 600 idle frames allocate {bytes} B");
            Check(bytes <= 600 * 48, $"{which}: 600 idle frames of the open window allocate {bytes} B");
        }
        View.Movie.Visible = false;
        await Frames(4);
        double without = Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
        View.Movie.Visible = true;
        await Frames(4);
        GD.Print($"   {which}: {with - without:0} draw calls of its own ({with:0} with it, {without:0} without)");
    }

    async Task Cost(bool movie)
    {
        Settings.OriginalInventory = movie;
        var ms = new double[10];
        var kb = new long[10];
        var kept = new (double Textures, double Objects, double Resources)[10];
        for (int i = 0; i < ms.Length; i++)
        {
            await Seconds(.2);
            var watch = Stopwatch.StartNew();
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            Ask();
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            (ms[i], kb[i]) = (watch.Elapsed.TotalMilliseconds, (GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024);
            await Frames(20);
            if (i == ms.Length - 1) await Idle(movie ? "original" : "native");
            Host.Movie.Close();
            Check(await Until(() => View.Movie == null, 300), "the dialog closes");
            await Frames(10);
            kept[i] = Kept();
        }
        Freed(movie ? "original" : "native", kept[1], kept[^1], ms.Length - 2);
        var again = ms[1..];
        Array.Sort(again);
        GD.Print($"   cost {(movie ? "original" : "native")}: {ms[0]:0.0} ms and {kb[0]} KB first, then {again[again.Length / 2]:0.0} ms (at most {again[^1]:0.0}), {kb[^1]} KB, up to the drawn frame");
    }
}
