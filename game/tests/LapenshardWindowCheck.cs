using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// Display check (res://tests/lapenshard_window.tscn; args after `--` as in board_window.tscn, and --page 0..1 for one page of the survey): the
/// lapenshard window of a HudScene without a session; the server's answers are steps. Quits with 0 when every step holds.
/// </summary>
public partial class LapenshardWindowCheck : Node
{
    public override void _Ready()
    {
        var size = new Vector2I(1280, 720);
        if (EnchantWindowCheck.Arg("--size")?.Split('x') is [var w, var h]) size = new Vector2I(int.Parse(w), int.Parse(h));
        if (EnchantWindowCheck.Has("--phone")) (Settings.OriginalInventory, Settings.TouchWindows) = (false, Ms2.Formats.Options.TouchOptions.Mode.On);
        if (EnchantWindowCheck.Arg("--text") is { } text) Settings.TextSize = int.Parse(text);
        if (EnchantWindowCheck.Arg("--scale") is { } scale) Settings.UiScale = int.Parse(scale);
        ScreenMode.ApplyRequest(new Ms2.Formats.Options.WindowRequest(false, false, size.X, size.Y));
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new LapenshardWindowDriver { Name = "LapenshardWindowDriver" });
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class LapenshardWindowDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static bool OnPhone => EnchantWindowCheck.Has("--phone");

    readonly List<string> fails = new(), asked = new();
    readonly List<Item> bag = new();
    readonly List<IOutPacket> requests = new();
    readonly List<MessageBoxData> boxes = new();
    string shotDir;
    HudScene hud;
    Vector2 mouse;
    int paid;

    void Check(bool ok, string what)
    {
        if (ok) return;
        fails.Add(what);
        GD.Print("lapenshard window FAIL: " + what);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
    T Field<T>(string name) where T : class => typeof(HudScene).GetField(name, Private)!.GetValue(hud) as T;
    void Call(string name, params object[] args) => typeof(HudScene).GetMethod(name, Private)!.Invoke(hud, args);

    LapenshardSystemController Window => Field<LapenshardSystemController>("lapenshard");
    MovieDialog Movie => Field<MovieDialog>("lapenshardMovie");
    Ms2.Ui.UiModel Model => Field<Ms2.Ui.UiModel>("hudModel");

    async Task Shot(string name)
    {
        await Frames(3);
        if (shotDir == null) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        image?.SavePng(Path.Combine(shotDir, name + ".png"));
    }

    // ---- the items and the server's answers

    int source, fodder;
    LapenshardTable.Row row;

    /// <summary>Lapenshards to fuse: 1 to 3 with what goes into them, one of the last tier but one, one of each colour, and enough for the lists to scroll.</summary>
    void Fill()
    {
        bag.Clear();
        (Model.Player.Level, Model.Player.JobGroup) = (99, 10);
        var (table, shards) = (Model.Tables.Items, Model.Tables.Lapenshards);
        var ids = shards.ItemIds().Where(i => table.Get(i) is { IsLapenshard: true }).OrderBy(i => i).ToList();
        source = ids.FirstOrDefault(i => shards.Get(i) is { Next: not 0, MinCount: > 0, Meso: >= 1000 } r && shards.FirstItem(r.Group) is var f && f != i && table.Get(f) is { IsLapenshard: true });
        Check(source != 0, "the data has a lapenshard to fuse");
        row = shards.Get(source);
        fodder = shards.FirstItem(row.Group);
        long uid = 1;
        void Give(int id, int count = 1)
        {
            var it = Item.Create(table, id, 0);
            (it.Uid, it.Count) = (uid++, (uint)count);
            bag.Add(it);
        }
        Give(source);
        Give(fodder, row.MinCount + 3);
        Give(fodder, row.MinCount);
        int beforeLast = ids.FirstOrDefault(i => shards.Get(i) is { Next: not 0 } r && shards.Get(r.Next) is { Next: 0 } && r.Group == row.Group);
        Give(beforeLast != 0 ? beforeLast : source);
        if (beforeLast != 0) Give(fodder, shards.Get(beforeLast).MinCount);
        foreach (int kind in new[] { 1, 2, 4 })
            foreach (int id in ids.Where(i => shards.Mask(i) == kind && table.Get(i).IsJobAllowed(10) && table.Get(i).IsLevelAllowed(99)).Take(3)) Give(id);
        foreach (int id in ids.Take(EnchantWindowCheck.Has("--few") ? 0 : 40)) Give(id, 1 + id % 3);
    }

    void OpenWith(LapenshardSystemController old, int tab)
    {
        var c = new LapenshardSystemController
        {
            Send = p =>
            {
                requests.Add(p);
                if (p is LapenshardUpgrade) paid++;
                asked.Add("sent " + p);
                return true;
            },
            InventoryItems = cat => cat == 0xd ? bag : new List<Item>(),
            CanUseItem = _ => true,
            ShowBox = b => { boxes.Add(b); asked.Add($"box {b.Type} \"{b.Msg}\""); },
            CloseBox = b => { boxes.Remove(b); asked.Add("box gone"); },
        };
        c.AddTab(new LapenshardEquipTabPage());
        c.AddTab(new LapenshardUpgradeTabPage { Mesos = () => 1_000_000_000, CountItems = (_, _) => 46000, CountByTag = _ => 46000 });
        if (old != null) c.TakeOver(old);
        c.NoticeText += text => asked.Add($"notice \"{text}\"");
        typeof(HudScene).GetMethod("ShowLapenshard", Private)!.Invoke(hud, new object[] { c, (Action<LapenshardSystemController>)(o => OpenWith(o, 0)) });
        if (old == null && tab != 0) TurnTo(tab);
    }

    /// <summary>Turns the page without the mouse; the movie turns by its bar of buttons.</summary>
    void TurnTo(int tab)
    {
        if (Window.Native != null) { Window.ChooseTab(tab); return; }
        var h = Movie.Host;
        h.Set(h.Child("m_buttonBar"), "selectedIndex", tab);
    }

    /// <summary>Lapenshards worn in these slots (1 to 6), one of the slot's colour each.</summary>
    void Wear(params int[] slots)
    {
        var shards = Model.Tables.Lapenshards;
        var worn = slots.Select(s => (s, bag.First(i => shards.Mask(i.ItemId) == LapenshardWindowState.KindOfSlot(s - 1)).ItemId)).ToArray();
        var m = new LapenshardMessage.Worn(worn);
        Model.Player.Lapenshards.Apply(m);
        Window.OnPacket(m);
    }

    async Task Open(int tab)
    {
        if (Window is { } before) before.Close();
        await Frames(3);
        paid = 0;
        requests.Clear(); boxes.Clear();
        Fill();
        if (!Settings.OriginalInventory && typeof(HudScene).GetField("lapenshardLook", Private)?.GetValue(hud) is { } look)
        {
            Call("PrepareBoardArts");
            if (look.GetType().GetField("Started")!.GetValue(look) is Task started) await started;
        }
        if (OnPhone)        // in the game the shared pictures of the phone's windows are made long before one is opened
        {
            PhoneUi.Prepare(Field<UiAssets>("assets"), GetWindow());
            for (int i = 0; i < 6000 && PhoneUi.Working; i++) await Frames(1);
            Check(!PhoneUi.Working, "a worker is still preparing the phone windows");
        }
        var watch = Stopwatch.StartNew();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        OpenWith(null, tab);
        double ms = watch.Elapsed.TotalMilliseconds;
        await Frames(2);
        Looks("opened");
        if (tab == 0) Wear();
        GD.Print(FormattableString.Invariant($"   opened in {ms:0.0} ms, {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024} KB, {1 + Movie.View.NodeCount()} nodes"));
    }

    void Looks(string when)
    {
        Check(Window.Native == null == Settings.OriginalInventory, $"{when} {(Window.Native == null ? "as the movie" : "natively")}");
        Check(OnPhone == (Phone != null) || Settings.OriginalInventory, $"{when}: the window for fingers is {(Phone == null ? "not " : "")}there");
    }
    PhoneLapenshardCanvas Drawn => Movie?.View.Native as PhoneLapenshardCanvas;
    PhoneLapenshardWindow Phone => Drawn?.Window;
    bool Fingers => OnPhone && !Settings.OriginalInventory;

    void Lose(long uid, int count)
    {
        int i = bag.FindIndex(b => b.Uid == uid);
        int id = bag[i].ItemId;
        if (bag[i].Count > count) bag[i].Count -= (uint)count; else bag.RemoveAt(i);
        Window.OnBagChanged(id);
    }

    /// <summary>The server's answer to the oldest request; <paramref name="how"/>: ok, fail (it was paid and did not work) or last (the top tier).</summary>
    void Answer(string how)
    {
        if (requests.Count == 0) { Check(false, "no request to answer"); return; }
        var q = requests[0];
        requests.RemoveAt(0);
        switch (q)
        {
            case LapenshardPreviewRequest: Window.OnPacket(new LapenshardMessage.Preview(4250)); break;
            case LapenshardAddFodder: Answer(how); break;
            case LapenshardUpgrade r:
                foreach (var (uid, amount) in r.Fodder) Lose(uid, amount);
                int next = Model.Tables.Lapenshards.Get(r.ItemId).Next;
                if (how != "fail")
                {
                    int at = bag.FindIndex(b => b.Uid == r.Uid);
                    var better = Item.Create(Model.Tables.Items, next, 0);
                    better.Uid = r.Uid;
                    if (at >= 0) bag[at] = better;
                    Window.OnBagChanged(next);
                }
                Window.OnPacket(new LapenshardMessage.UpgradeResult(r.Uid, r.ItemId, r.Slot, how != "fail"));
                break;
            case LapenshardEquip r:
                Tell(new LapenshardMessage.Equipped(r.Slot, bag.First(b => b.Uid == r.Uid).ItemId));
                Lose(r.Uid, 1);
                break;
            case LapenshardUnequip r: Tell(new LapenshardMessage.Unequipped(r.Slot)); break;
        }
    }

    /// <summary>What is worn changes first, as in the game.</summary>
    void Tell(LapenshardMessage m)
    {
        Model.Player.Lapenshards.Apply(m);
        Window.OnPacket(m);
    }

    void Box(int button)
    {
        if (boxes.Count == 0) { Check(false, "no question to answer"); return; }
        var b = boxes[^1];
        boxes.RemoveAt(boxes.Count - 1);
        b.Callback?.Invoke(button, b);
    }

    // ---- the mouse

    Vector2 At(double x, double y)
    {
        var e = (AsDisplayObject)Movie.Host.Entity;
        return Movie.View.GetGlobalTransformWithCanvas() * new Vector2((float)(e.x + x), (float)(e.y + y));
    }

    void Move(Vector2 p)
    {
        GetViewport().WarpMouse(p);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = p, GlobalPosition = p, Relative = p - mouse });
        mouse = p;
    }

    void Button(MouseButton b, bool down) => Input.ParseInputEvent(new InputEventMouseButton
    {
        Position = mouse, GlobalPosition = mouse, ButtonIndex = b, Pressed = down, ButtonMask = down && b == MouseButton.Left ? MouseButtonMask.Left : 0,
    });

    async Task Click(double x, double y, int times = 1)
    {
        Move(At(x, y)); await Frames(3);
        for (int i = 0; i < times; i++) { Button(MouseButton.Left, true); await Frames(2); Button(MouseButton.Left, false); await Frames(2); }
    }

    async Task Tap(PhoneArea area, string name, int times = 1)
    {
        Phone.Settle();
        if (area.Find(name) is not { } p) { Check(false, name + " is not there"); return; }
        bool still = area.Parts.Contains(p);
        if (!still) { area.List.Show(p); Phone.Mark(area); await Frames(2); }
        var b = still ? p.Box : p.Box.Moved(area.List.View.X, area.List.View.Y - area.List.Scroll.Offset);
        Move(GetWindow().GetFinalTransform().AffineInverse() * new Vector2(b.X + b.W / 2f, b.Y + b.H / 2f)); await Frames(3);
        for (int i = 0; i < times; i++) { Button(MouseButton.Left, true); Button(MouseButton.Left, false); await Frames(2); }
    }

    async Task Put(int list, int place)
    {
        if (Fingers)
        {
            Phone.Settle();
            if (Phone.List != list) { await Tap(Phone.Items, "list " + list); await Frames(3); }
            await Tap(Phone.Items, "items " + place);
            return;
        }
        var (x, y) = Place(Window.CurrentTab, list, place);
        if (Window.CurrentTab == 0) await RightClick(x, y); else await Click(x, y);
    }

    async Task RightClick(double x, double y)
    {
        Move(At(x, y)); await Frames(3);
        Button(MouseButton.Right, true); await Frames(2); Button(MouseButton.Right, false); await Frames(2);
    }

    static (double X, double Y) Place(int tab, int list, int i) => (LapenshardWindow.ListX + 63 * (i % 4) + 30,
        (tab == 0 ? LapenshardWindow.TallY : list == 0 ? LapenshardWindow.FirstY : LapenshardWindow.SecondY) + 63 * (i / 4) + 30);

    // ---- the frames of the movie

    /// <summary>Every clip of the shown page that has more than one frame, by its path, and the frame it stands at.</summary>
    static void Clips(AsContainer at, string path, int deep, List<(string, int)> into)
    {
        for (int i = 0; i < at.numChildren; i++)
        {
            if (at.getChildAt(i) is not AsContainer { visible: true } c) continue;
            string name = path + "/" + (string.IsNullOrEmpty(c.name) || c.name.StartsWith("instance") ? "#" + i : c.name);
            if (c is AsMovieClip { totalFrames: > 1 } m) into.Add((name, m.currentFrame));
            if (deep > 0) Clips(c, name, deep - 1, into);
        }
    }

    /// <summary>What stands under the clip of this name (to look into the movie).</summary>
    static void Tree(AsContainer at, string name, string pad, int deep)
    {
        for (int i = 0; i < at.numChildren; i++)
        {
            var c = at.getChildAt(i);
            bool here = pad.Length > 0 || c.name == name;
            if (here) GD.Print(FormattableString.Invariant($"   tree {pad}{c.name} {c.GetType().Name} {c.visible} {c.alpha} at {c.x},{c.y} size {c.width}x{c.height} frame {(c as AsMovieClip)?.currentFrame} {(c is AsTextField t ? $"text {t.textHeight} " + t.text : "")}"));
            if (c is AsContainer box && (!here || deep > 0)) Tree(box, name, here ? pad + "  " : pad, here ? deep - 1 : deep);
        }
    }

    async Task Film(string page, double seconds)
    {
        if (Movie.Host.Entity is not AsContainer root) { await Seconds(seconds); return; }
        var last = new Dictionary<string, int>();
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed.TotalSeconds < seconds)
        {
            var now = new List<(string Name, int Frame)>();
            Clips(root, "", 3, now);
            var line = now.Where(n => n.Name.Contains(page, StringComparison.OrdinalIgnoreCase) && !n.Name.Contains("scroll") && (!last.TryGetValue(n.Name, out int f) || f != n.Frame)).ToList();
            foreach (var (name, frame) in line) last[name] = frame;
            if (line.Count > 0) GD.Print(FormattableString.Invariant($"   film {watch.ElapsedMilliseconds,5} ") + string.Join(" ", line.Select(n => $"{n.Name}={n.Frame}")));
            await Frames(1);
        }
    }

    // ---- steps

    public override async void _Ready()
    {
        shotDir = EnchantWindowCheck.Arg("--shot-dir");
        if (shotDir != null) Directory.CreateDirectory(shotDir);
        try
        {
            for (int i = 0; i < 600 && hud == null; i++) { await Frames(1); hud = GetTree().CurrentScene as HudScene; }
            await Seconds(3);
            await RunSteps(EnchantWindowCheck.Arg("--steps") is { } file ? File.ReadAllLines(file)
                : Survey.Where(l => EnchantWindowCheck.Arg("--page") is not { } p || l[0] == p[0]).SelectMany(l => l[2..].Split(",")).ToArray());
        }
        catch (Exception e) { Check(false, e.ToString()); }
        GD.Print(fails.Count == 0 ? "lapenshard window: OK" : $"lapenshard window: FAIL ({fails.Count})");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>The steps of each page (--page 0..1).</summary>
    static readonly string[] Survey =
    {
        "0 open 0, wait 1, shot equip-empty, wear 3 5, wait 1, shot equip-worn, icons worn 10, item 4, puton, answer ok, wait 0.5, shot equip-put, take 0, answer ok, wait 0.5, looks, twice, over",
        "1 open 1, wait 1, shot fuse-start, item 0, answer ok, wait 1, shot fuse-chosen, second 0, wait 0.5, shot fuse-ready, icons fuse 10, press, paid 1, answer ok, wait 0.6, shot fuse-film, wait 0.9, shot fuse-light, wait 2.5, shot fuse-done, named",
        "1 open 1, wait 1, item 0, answer ok, wait 1, second 0, press, answer fail, wait 0.6, shot fuse-fail-film, wait 3, shot fuse-failed, looks, over",
    };

    async Task RunSteps(string[] lines)
    {
        foreach (var line in lines.Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#'))
        {
            var a = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            double Num(int i, double none = 1) => a.Length > i ? double.Parse(a[i], CultureInfo.InvariantCulture) : none;
            asked.Clear();
            switch (a[0])
            {
                case "open": await Open((int)Num(1)); break;
                case "tab":
                    if (Fingers) await Tap(Phone.Bar, "page " + a[1]);
                    else await Click(LapenshardWindow.TabX + LapenshardWindow.TabStep * (int)Num(1) + 40, LapenshardWindow.TabY + 15);
                    Check(Window.CurrentTab == (int)Num(1), "the page of the tab shows");
                    break;
                case "wear": Wear(a.Skip(1).Select(int.Parse).ToArray()); break;
                case "item": case "second":
                    await Put(a[0] == "item" ? 0 : 1, (int)Num(1));
                    break;
                case "take":            // the lapenshard of a slot (from 0) off again
                    if (Fingers) { await Tap(Phone.Item, "worn " + a[1]); await Tap(Phone.Materials, "take off"); }
                    else
                    {
                        var (wx, wy) = LapenshardWindow.WornPlace((int)Num(1));
                        await Click(wx + LapenshardWindow.TakeX + 8, wy + LapenshardWindow.TakeY + 8);
                    }
                    break;
                case "puton": if (Fingers) await Tap(Phone.Materials, "equip"); break;      // on a phone the item picked is put on by a button
                case "press":
                    if (Fingers) await Tap(Phone.Materials, "submit", (int)Num(1));
                    else await Click(LapenshardWindow.ButtonX + 84, LapenshardWindow.ButtonY + 27, (int)Num(1));
                    break;
                case "looks":           // "Original windows" on and off again
                    var chosen = Settings.OriginalInventory;
                    foreach (bool classic in new[] { !chosen, chosen })
                    {
                        Settings.OriginalInventory = classic;
                        Call("ShowNativeParts");
                        await Frames(4);
                        Looks("switched");
                    }
                    break;
                case "leak": await WindowLeak.Run(GetTree().Root, Seconds, () => Open((int)Num(1)), () => Window?.Close(), () => [Window, Movie, Movie?.View?.Native], Check); break;
                case "twice":
                    var old = Movie;
                    int page = Window.CurrentTab;
                    Window.Close();
                    OpenWith(null, page);
                    Check(Movie != old, "opened again in the same frame");
                    Looks("opened again");
                    await Frames(3);
                    Check(!IsInstanceValid(old) || old.Released, "the closed one is gone");
                    Check(Movie.IsVisibleInTree(), "the new one is there");
                    break;
                case "align": Away(); await Frames(3); if (OnPhone) await Measured(); else await Align(); break;
                case "cost": if (!OnPhone) await Cost(a[1]); break;
                case "icons": Away(); await Frames(3); if (!OnPhone && !Settings.OriginalInventory) await IconsAgain.Check(Movie, Field<UiAssets>("assets"), a[1], (int)Num(2), Frames, Check); break;
                case "yes": Box(0); break;
                case "no": Box(1); break;
                case "answer": Answer(a[1]); break;
                case "paid": Check(paid == (int)Num(1), $"{a[1]} payments are out by now, not {paid}"); break;
                case "film": await Film(a[1], Num(2)); break;
                case "click": await Click(Num(1), Num(2)); break;
                case "tree": Tree((AsContainer)Movie.Host.Entity, a[1], "", (int)Num(2, 3)); break;
                case "place":
                    var h = Movie.Host;
                    GD.Print("PLACE " + string.Join(" ", new[] { "x", "y", "width", "height", "scaleX" }.Select(n => $"{n}={h.Get(h.Entity, n)}")));
                    break;
                case "away": Away(); break;
                case "hover": Move(At(Num(1), Num(2))); break;
                case "members":
                    var set = new List<(string, object)>();
                    GD.Print("MEMBERS " + a[1] + " " + Window.SlotMembers(a[1], set) + " " + string.Join(" ", set.Select(m => m.Item1 + "=" + m.Item2)));
                    break;
                case "language":        // the game's from here on; the window has to be opened again for it
                    Window?.Close();
                    await Seconds(0.3);
                    Check(EnchantWindowCheck.Speak((int)Num(1)), "the data has no language " + a[1]);
                    break;
                case "wait": await Seconds(Num(1)); break;
                case "shot": if (a.Length < 3) Away(); await Shot(a[1]); break;     // "shot x here": the mouse stays
                case "named": if (Fingers) await Named(); break;
                case "over": Window.Close(); await Seconds(0.5); Check(Movie == null, "the closed window is gone"); break;
                default: Check(false, "unknown step " + line); break;
            }
            if (a[0] is not ("wait" or "answer" or "yes" or "shot" or "film")) await Frames(6);
            GD.Print("STEP " + line + (asked.Count > 0 ? "   " + string.Join("; ", asked) : ""));
        }
    }

    void Away() => Move(OnPhone ? new Vector2(3, GetViewport().GetVisibleRect().Size.Y - 2) : new Vector2(3, 3));

    // ---- measuring the drawn picture

    async Task Measured()
    {
        for (int i = 0; i < 300 && Phone.Counting && Phone.Note.Hidden; i++) await Frames(1);
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        var c = PhoneMeasure.Of(Phone, Drawn.Set.Ink, Drawn.Set.Art, image);
        GD.Print($"   {c.Buttons} buttons, {c.Texts} texts, {c.Pictures} pictures, {c.Rows} rows, {c.Faults.Count} faults");
        foreach (var fault in c.Faults) Check(false, fault);
    }

    /// <summary>The name of what came out, in the film: its letters are no smaller than any text of the phone, and it stands in the film's middle.</summary>
    async Task Named()
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        const double NameY = 279, Half = 17;       // its line in the film, between the slot and the words below
        var (box, _, y, scale) = Phone.FilmPlace;
        var strip = new Rect2(box.X + 4, (float)(y + (NameY - Half) * scale), box.W - 8, (float)(2 * Half * scale));
        var drawn = new DrawnInk(image).Box(strip);
        Check(drawn != null, "the film shows no name");
        if (drawn is not { } ink) return;
        double least = Phone.Kit.Width(PhoneMarkup.Text(Phone.State.ResultName), Phone.M.Least);
        GD.Print(FormattableString.Invariant($"   film name {ink.Position.X - strip.Position.X:0} to {ink.End.X - strip.Position.X:0} of {strip.Size.X:0}, {ink.Size.Y:0} of {strip.Size.Y:0} high, the least is {least:0} wide"));
        Check(ink.Size.X >= least - 2, "the name in the film is smaller than any text may be");
        Check(ink.Position.X > strip.Position.X + 1 && ink.End.X < strip.End.X - 1, "the name in the film is cut");
        Check(Math.Abs(ink.GetCenter().X - strip.GetCenter().X) <= 2 + strip.Size.X / 100, "the name in the film is not in the middle");
    }

    /// <summary>Measures by the drawn pixels where the empty slots, the tabs' texts and the button's text stand: slots in even rows and columns, texts in
    /// the middle and off the edges, everything on the screen. A run in each look gives two lists to compare.</summary>
    async Task Align()
    {
        Away();
        await Seconds(1);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        var ink = new DrawnInk(image);
        float pixel = At(1, 0).X - At(0, 0).X;
        double near = Math.Max(1, 1 / pixel) + 0.01;
        Rect2 Ink(string what, double x, double y, double w, double h, int step = 60)
        {
            Vector2 from = At(x, y), corner = At(0, 0);
            var box = ink.Box(new Rect2(from, At(x + w, y + h) - from), step);
            Check(box != null, $"{what}: nothing is drawn");
            var b = box is { } d ? new Rect2((d.Position - corner) / pixel, d.Size / pixel) : new Rect2((float)x, (float)y, (float)w, (float)h);
            GD.Print(FormattableString.Invariant($"   ink {what}: {b.Position.X - x:0.0} {b.Position.Y - y:0.0} {b.End.X - x:0.0} {b.End.Y - y:0.0}"));
            return b;
        }
        void Same(string what, double a, double b, double by = 0) =>
            Check(Math.Abs(a - b) <= near + by, FormattableString.Invariant($"{what}: {a:0.0} and {b:0.0} are more than a pixel apart"));

        var size = GetViewport().GetVisibleRect().Size;
        Check(At(0, 0) is { X: >= 0, Y: >= 0 } && At(LapenshardWindow.Width, LapenshardWindow.Height) is var end && end.X <= size.X && end.Y <= size.Y, "a part of the window is beyond the screen");
        ILapenshardController c = Window;
        for (int list = 0; list < c.ListCount; list++)
        {
            double top = list == 1 ? LapenshardWindow.SecondY : c.ListCount == 1 ? LapenshardWindow.TallY : LapenshardWindow.FirstY;
            int shown = LapenshardWindow.Columns * (c.ListCount == 1 ? LapenshardWindow.TallRows : list == 0 ? LapenshardWindow.FirstRows : LapenshardWindow.SecondRows);
            Rect2? kept = null;
            for (int i = Math.Min(c.List(list).Count, shown); i < shown; i++)
            {
                double x = LapenshardWindow.ListX + i % LapenshardWindow.Columns * LapenshardWindow.SlotStep, y = top + i / LapenshardWindow.Columns * LapenshardWindow.SlotStep;
                var ground = Ink($"list {list} slot {i}", x - 1, y - 1, LapenshardWindow.SlotSize + 2, LapenshardWindow.SlotSize + 2, 12);
                var shift = new Rect2(ground.Position - new Vector2((float)x, (float)y), ground.Size);
                kept ??= shift;
                Same($"list {list} slot {i}, left", shift.Position.X, kept.Value.Position.X);
                Same($"list {list} slot {i}, top", shift.Position.Y, kept.Value.Position.Y);
            }
        }
        if (c.CurrentTab == LapenshardWindowState.Equip || c.Board.Moment == LapenMoment.Start) return;      // no button
        var label = Ink("button text", LapenshardWindow.ButtonX + 12, LapenshardWindow.ButtonY + 12, LapenshardWindow.ButtonWidth - 24, LapenshardWindow.ButtonHeight - 24, 25);
        Same("button text, middle", label.GetCenter().X, LapenshardWindow.ButtonX + LapenshardWindow.ButtonWidth / 2.0, 1);
        Check(label.Position.X > LapenshardWindow.ButtonX + 6.5 && label.End.X < LapenshardWindow.ButtonX + LapenshardWindow.ButtonWidth - 6.5, "button text touches the edge of its field");
    }

    /// <summary>What 240 frames cost with the window as it is: in how many its canvas runs and what the main thread allocates in one.</summary>
    async Task Cost(string name)
    {
        for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); await Seconds(0.3); }
        var canvas = Movie.View.Native as Node;
        int ran = 0;
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 240; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (canvas?.IsProcessing() == true) ran++;
        }
        GD.Print($"   cost {name}: {(canvas == null ? "the original window" : $"ran in {ran} of 240 frames")}, {(GC.GetAllocatedBytesForCurrentThread() - start) / 240} B a frame");
        if (canvas != null) Check(ran == 0, $"the resting window ran in {ran} of 240 frames");
    }
}
