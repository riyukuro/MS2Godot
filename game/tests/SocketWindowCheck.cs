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
/// Display check (res://tests/socket_window.tscn; args after `--` as in board_window.tscn, and --page 0..4 for one page of the survey): the gems
/// and sockets window of a HudScene without a session; the server's answers are steps. Quits with 0 when every step holds.
/// </summary>
public partial class SocketWindowCheck : Node
{
    public override void _Ready()
    {
        var size = new Vector2I(1280, 720);
        if (EnchantWindowCheck.Arg("--size")?.Split('x') is [var w, var h]) size = new Vector2I(int.Parse(w), int.Parse(h));
        if (EnchantWindowCheck.Has("--phone")) (Settings.OriginalInventory, Settings.TouchWindows) = (false, Ms2.Formats.Options.TouchOptions.Mode.On);
        if (EnchantWindowCheck.Arg("--text") is { } text) Settings.TextSize = int.Parse(text);
        if (EnchantWindowCheck.Arg("--scale") is { } scale) Settings.UiScale = int.Parse(scale);
        ScreenMode.ApplyRequest(new Ms2.Formats.Options.WindowRequest(false, false, size.X, size.Y));
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new SocketWindowDriver { Name = "SocketWindowDriver" });
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class SocketWindowDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static bool OnPhone => EnchantWindowCheck.Has("--phone");

    readonly List<string> fails = new(), asked = new();
    readonly List<Item> gear = new(), skins = new(), gems = new();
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
        GD.Print("socket window FAIL: " + what);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
    T Field<T>(string name) where T : class => typeof(HudScene).GetField(name, Private)!.GetValue(hud) as T;
    void Call(string name, params object[] args) => typeof(HudScene).GetMethod(name, Private)!.Invoke(hud, args);

    ItemSocketSystemDialogController Window => Field<ItemSocketSystemDialogController>("itemSocketSystem");
    MovieDialog Movie => Field<MovieDialog>("itemSocketSystemMovie");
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

    Item Make(int id, long uid, int max, int open, int filled)
    {
        var item = Item.Create(Model.Tables.Items, id, 4);
        item.Uid = uid;
        item.Record = new EquipItem { Id = id, Uid = uid, Rarity = item.Rarity, Socket = new ItemSocket { MaxSlot = max }, Transfer = new ItemTransfer { SocketTransferEnabled = true } };
        for (int i = 0; i < open; i++) item.Record.Socket.Gems.Add(i < filled ? new SocketGem { GemId = GemIds[i % GemIds.Count] } : null);
        return item;
    }

    List<int> GemIds;

    /// <summary>Accessories and outfits with every kind of socket, and gemstones of the first tiers.</summary>
    void Fill()
    {
        foreach (var list in new[] { gear, skins, gems }) list.Clear();
        var table = Model.Tables.Items;
        var upgrades = Model.Tables.GemstoneUpgrades;
        GemIds = upgrades.ItemIds.OrderBy(i => i).Where(i => (upgrades.Find(i).Mask & 4) != 0 && !upgrades.IsLastTier(upgrades.Find(i)) && table.Get(i) != null).Take(9).ToList();
        int last = upgrades.ItemIds.OrderBy(i => i).FirstOrDefault(i => (upgrades.Find(i).Mask & 4) != 0 && upgrades.IsLastTier(upgrades.Find(i)) && table.Get(i) != null);
        var ids = table.Ids().OrderBy(i => i).ToList();
        List<int> Of(int from, bool skin, int n) => ids.Where(i => i / 100000 == from && table.Get(i) is { IsEquip: true } d && d.HasSkinType == skin && d.SkinType != 99
            && ItemSocketScroll.CanUseSocket(Item.Create(table, i, 4), Model.IsFeatureEnabled)).Take(n).ToList();
        var worn = new[] { 112, 119, 120 }.SelectMany(k => Of(k, false, 3)).ToList();
        var looks = new[] { 113, 114, 115, 116, 117 }.SelectMany(k => Of(k, true, 2)).ToList();
        Check(worn.Count > 0 && GemIds.Count > 0, "the data has items for this window");
        long uid = 1;
        // place 1 and 2 are the same kind with nothing open, then with gemstones; the last has every socket open
        for (int i = 0; i < worn.Count; i++)
            foreach (var (open, filled) in new[] { (1, 1), (1, 0), (1, 0), (3, 3), (0, 0) }) gear.Add(Make(worn[i], uid++, 3, open, filled));
        // two more with as many open sockets as an item of the first kind has after an unlock
        for (int i = 0; i < 2 && worn.Count > 0; i++) gear.Add(Make(worn[0], uid++, 3, 2, 0));
        // and one that can take three gemstones at once
        if (worn.Count > 0) gear.Add(Make(worn[0], uid++, 3, 3, 0));
        uid = 1001;
        for (int i = 0; i < looks.Count; i++)
            foreach (var (open, filled) in new[] { (2, 0), (0, 0), (0, 0) }) skins.Add(Make(looks[i], uid++, 3, open, filled));
        uid = 2001;
        foreach (int id in GemIds.Concat(GemIds).Append(last))
        {
            if (id == 0) continue;
            var gem = Item.Create(table, id, 4);
            gem.Uid = uid++;
            gem.Record = new EquipItem { Id = id, Uid = gem.Uid, Rarity = gem.Rarity };
            gems.Add(gem);
        }
    }

    IEnumerable<Item> All => gear.Concat(skins).Concat(gems);

    void OpenWith(ItemSocketSystemDialogController old, int tab)
    {
        int gemCategory = Model.IsFeatureEnabled(46) ? 6 : 7;
        var c = new ItemSocketSystemDialogController
        {
            Send = p =>
            {
                requests.Add(p);
                if (p is not (ItemSocketStageUnlockRequest or ItemSocketGemUpgradeRequest { Stage: true })) paid++;
                asked.Add("sent " + p);
                return true;
            },
            InventoryItems = cat => cat == 0 ? gear : cat == 1 ? skins : cat == gemCategory ? gems : new List<Item>(),
            FindItem = uid => All.FirstOrDefault(i => i.Uid == uid),
            InInventory = uid => All.Any(i => i.Uid == uid),
            CountByTag = _ => 2500,
            Meso = () => 100_000_000,
            ShowBox = b => { boxes.Add(b); asked.Add($"box {b.Type} \"{b.Msg}\""); },
        };
        if (old != null) c.TakeOver(old); else c.SelectTab(tab);
        c.NoticeText += text => asked.Add($"notice \"{text}\"");
        typeof(HudScene).GetMethod("ShowItemSocketSystem", Private)!.Invoke(hud, new object[] { c, (Action<ItemSocketSystemDialogController>)(o => OpenWith(o, 0)) });
    }

    async Task Open(int tab)
    {
        if (Window is { } before) before.Close();
        await Frames(3);
        paid = 0;
        requests.Clear(); boxes.Clear();
        Fill();
        if (!Settings.OriginalInventory && typeof(HudScene).GetField("socketLook", Private)?.GetValue(hud) is { } look)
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
        GD.Print(FormattableString.Invariant($"   opened in {ms:0.0} ms, {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024} KB, {1 + Movie.View.NodeCount()} nodes"));
    }

    void Looks(string when)
    {
        Check(Window.Native == null == Settings.OriginalInventory, $"{when} {(Window.Native == null ? "as the movie" : "natively")}");
        Check(OnPhone == (Phone != null) || Settings.OriginalInventory, $"{when}: the window for fingers is {(Phone == null ? "not " : "")}there");
    }
    PhoneSocketCanvas Drawn => Movie?.View.Native as PhoneSocketCanvas;
    PhoneSocketWindow Phone => Drawn?.Window;
    bool Fingers => OnPhone && !Settings.OriginalInventory;

    void Lose(long uid) { foreach (var list in new[] { gear, skins, gems }) list.RemoveAll(i => i.Uid == uid); }

    /// <summary>The server's answer to the oldest request; <paramref name="how"/>: ok, fail (it was paid and did not work) or refuse.</summary>
    void Answer(string how)
    {
        if (requests.Count == 0) { Check(false, "no request to answer"); return; }
        var q = requests[0];
        requests.RemoveAt(0);
        bool ok = how == "ok";
        Item Held(long uid) => All.First(i => i.Uid == uid);
        if (how == "refuse") { Window.OnPacket(new ItemSocketSystemPacket(ItemSocketSystemOp.Error) { Result = 1 }); return; }
        switch (q)
        {
            case ItemSocketStageUnlockRequest r:
                Window.OnPacket(new ItemSocketSystemPacket(ItemSocketSystemOp.StageUnlockResult) { ItemUid = r.ItemUid, Rate = 45.5f });
                break;
            case ItemSocketUnlockRequest r:
                foreach (long uid in r.Ingredients) Lose(uid);
                var socket = Held(r.ItemUid).Record.Socket;
                var opened = new ItemSocket { MaxSlot = socket.MaxSlot };
                opened.Gems.AddRange(socket.Gems);
                if (ok) opened.Gems.Add(null);
                Window.OnPacket(new ItemSocketSystemPacket(ItemSocketSystemOp.UnlockResult) { Uid = r.ItemUid, Valid = true, Success = ok, Slot = (byte)(opened.Gems.Count - 1), Socket = opened });
                break;
            case ItemSocketGemUpgradeRequest { Stage: true } r:
                Window.OnPacket(new ItemSocketSystemPacket(ItemSocketSystemOp.StageGemUpgradeResult) { Uid = r.EquipUid, Slot = r.Slot, ItemUid = r.GemUid, Rate = 35.5f });
                break;
            case ItemSocketGemUpgradeRequest r:
                int from = r.EquipUid != 0 ? Held(r.EquipUid).Record.Socket.Gems[r.Slot].GemId : Held(r.GemUid).ItemId;
                int next = ok ? Model.Tables.GemstoneUpgrades.Find(from).NextItemId : from;
                if (r.EquipUid == 0 && ok)
                {
                    int at = gems.FindIndex(g => g.Uid == r.GemUid);
                    var better = Item.Create(Model.Tables.Items, next, 4);
                    better.Uid = r.GemUid;
                    better.Record = new EquipItem { Id = next, Uid = better.Uid, Rarity = better.Rarity };
                    gems[at] = better;
                }
                Window.OnPacket(new ItemSocketSystemPacket(ItemSocketSystemOp.GemUpgradeResult) { Uid = r.EquipUid, Slot = r.Slot, ItemUid = r.GemUid, Success = ok, Gem = new SocketGem { GemId = next } });
                break;
            case ItemSocketEquipGemRequest r:
                var gem = new SocketGem { GemId = Held(r.GemUid).ItemId };
                Lose(r.GemUid);
                Held(r.ItemUid).Record.Socket.SetGemInfo(r.Slot, gem);
                Window.OnPacket(new ItemSocketSystemPacket(ItemSocketSystemOp.EquipGemResult) { Uid = r.ItemUid, Slot = r.Slot, Gem = gem });
                break;
            case ItemSocketUnequipGemRequest r:
                int id = Held(r.ItemUid).Record.Socket.RemoveGem(r.Slot).GemId;
                var back = Item.Create(Model.Tables.Items, id, 4);
                back.Uid = 3000 + r.ItemUid * 10 + r.Slot;
                back.Record = new EquipItem { Id = id, Uid = back.Uid, Rarity = back.Rarity };
                gems.Add(back);
                Window.ItemAdded(back);
                Window.OnPacket(new ItemSocketSystemPacket(ItemSocketSystemOp.UnequipGemResult) { Uid = r.ItemUid, Slot = r.Slot, ItemUid = back.Uid });
                break;
            case ItemSocketTransferRequest r:
                var (a, b) = (Held(r.SourceUid), Held(r.TargetUid));
                Window.OnPacket(new ItemSocketSystemPacket(ItemSocketSystemOp.TransferResult)
                {
                    Uid = r.SourceUid, Socket = b.Record.Socket, TargetUid = r.TargetUid, TargetSocket = a.Record.Socket, Transfer = a.Record.Transfer.Copy(),
                });
                break;
        }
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
        await Click(x, y);
    }

    static (double X, double Y) Place(int tab, int list, int i) => (408 + 63 * (i % 4) + 30, (tab == 0 ? 89 : list == 0 ? 119 : 404) + 63 * (i / 4) + 30);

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
        GD.Print(fails.Count == 0 ? "socket window: OK" : $"socket window: FAIL ({fails.Count})");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>The steps of each page (--page 0..4).</summary>
    static readonly string[] Survey =
    {
        "0 open 0, wait 1, shot gem-start, item 1, answer ok, wait 1, shot gem-chosen, press, paid 1, answer ok, wait 0.4, shot gem-film, wait 1.5, shot gem-done",
        "0 press, answer ok, wait 1, item 2, answer ok, wait 1, press, answer fail, wait 0.4, shot gem-fail-film, wait 1.5, shot gem-failed",
        "1 open 1, wait 1, shot put-start, item 0, wait 1, shot put-chosen, item 1, wait 1, second 0, yes, answer ok, wait 1, shot put-on",
        "2 open 2, wait 1, shot unlock-start, item 1, answer ok, wait 1, shot unlock-chosen, second 0, second 1, wait 0.5, shot unlock-piece, press, yes, answer ok, wait 0.4, shot unlock-film, wait 1.5, shot unlock-done",
        "3 open 3, wait 1, shot transfer-start, item 0, wait 1, second 0, wait 1, shot transfer-chosen, press, yes, answer ok, wait 0.4, shot transfer-film, wait 1.5, shot transfer-done",
        "4 open 4, wait 1, shot swap-start, item 0, wait 1, second 0, wait 1, shot swap-chosen, press, yes, answer ok, answer ok, wait 1.5, shot swap-done",
        "0 open 0, wait 1, icons gem-list 9",
        "4 open 4, wait 1, item 3, wait 1, second 0, wait 1, press, yes, answer ok, answer ok, answer ok, answer ok, answer ok, answer ok, wait 1, icons swap-full 21, shot swap-full",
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
                    else if (Window.Native != null) await Click(SocketWindow.TabX + SocketWindow.TabStep * (int)Num(1) + 40, SocketWindow.TabY + 15);
                    else Window.SelectTab((int)Num(1));
                    Check(Window.CurrentTab == (int)Num(1), "the page of the tab shows");
                    break;
                case "item": case "second":
                    await Put(a[0] == "item" ? 0 : 1, (int)Num(1));
                    break;
                case "take":            // the gemstone of a socket out again; on the desktop its button is the small one at the slot
                    if (Fingers) await Tap(Phone.Item, "take out " + a[1]);
                    else await Click(SocketWindow.HoleX + SocketWindow.TakeX + 10, SocketWindow.HoleY + SocketWindow.HoleStep * Num(1) + SocketWindow.TakeY + 10);
                    break;
                case "press":
                    if (Fingers) await Tap(Phone.Materials, "submit", (int)Num(1)); else await Click(206, 624, (int)Num(1));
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
                case "members":
                    var set = new List<(string, object)>();
                    GD.Print("MEMBERS " + a[1] + " " + Window.SlotMembers(a[1], set) + " " + string.Join(" ", set.Select(m => m.Item1 + "=" + m.Item2)));
                    break;
                case "language":        // the game's from here on; the window has to be opened again for it
                    Window.Close();
                    await Seconds(0.3);
                    Check(EnchantWindowCheck.Speak((int)Num(1)), "the data has no language " + a[1]);
                    break;
                case "wait": await Seconds(Num(1)); break;
                case "shot": Away(); await Shot(a[1]); break;
                case "icons": Away(); await Frames(3); if (!OnPhone && Window.Native != null) await IconsAgain.Check(Movie, Field<UiAssets>("assets"), a[1], (int)Num(2), Frames, Check); break;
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
        Check(At(0, 0) is { X: >= 0, Y: >= 0 } && At(SocketWindow.Width, SocketWindow.Height) is var end && end.X <= size.X && end.Y <= size.Y, "a part of the window is beyond the screen");
        ISocketController c = Window;
        // before an item is put in and with the result, the page's help stands in the second list's place
        bool second = c.List(1).Count > 0 && (c.Board.Moment == SocketMoment.Chosen || c.CurrentTab == SocketWindowState.Swap && c.Board.Moment == SocketMoment.Success);
        for (int list = 0; list < c.ListCount; list++)
        {
            double top = list == 1 ? SocketWindow.SecondY : c.ListCount == 1 ? SocketWindow.TallY : SocketWindow.FirstY;
            int shown = SocketWindow.Columns * (c.ListCount == 1 ? SocketWindow.TallRows : SocketWindow.ShortRows);
            Rect2? kept = null;
            for (int i = Math.Min(c.List(list).Count, shown); i < shown && (list == 0 || second); i++)
            {
                double x = SocketWindow.ListX + i % SocketWindow.Columns * SocketWindow.SlotStep, y = top + i / SocketWindow.Columns * SocketWindow.SlotStep;
                var ground = Ink($"list {list} slot {i}", x - 1, y - 1, SocketWindow.SlotSize + 2, SocketWindow.SlotSize + 2, 12);
                var shift = new Rect2(ground.Position - new Vector2((float)x, (float)y), ground.Size);
                kept ??= shift;
                Same($"list {list} slot {i}, left", shift.Position.X, kept.Value.Position.X);
                Same($"list {list} slot {i}, top", shift.Position.Y, kept.Value.Position.Y);
            }
        }
        for (int i = 0; c.Board.Moment == SocketMoment.Chosen && c.CurrentTab is SocketWindowState.Upgrade or SocketWindowState.Unlock && i < c.Board.Lines.Count; i++)
        {
            bool beside = c.Board.EquipNeed > 0;
            double x = beside ? SocketWindow.BesideEquipX : SocketWindow.LinesMiddle - SocketWindow.SlotSize / 2 + SocketWindow.LineStep * (i - (c.Board.Lines.Count - 1) / 2.0);
            var at = At(x + 4, c.CurrentTab == SocketWindowState.Unlock ? SocketWindow.UnlockLinesY + 4 : SocketWindow.LinesY + 4);
            float light = image.GetPixel((int)at.X, (int)at.Y).Luminance;
            GD.Print(FormattableString.Invariant($"   ground material {i}: {light:0.000}"));
            Check(light < 0.12f, FormattableString.Invariant($"material {i} stands on a ground as light as {light:0.000}, the original's is dark"));
        }
        if (c.CurrentTab == SocketWindowState.Equip || c.Board.Moment == SocketMoment.Start) return;      // no button
        var label = Ink("button text", SocketWindow.ButtonX + 12, SocketWindow.ButtonY + 12, SocketWindow.ButtonWidth - 24, SocketWindow.ButtonHeight - 24, 25);
        Same("button text, middle", label.GetCenter().X, SocketWindow.ButtonX + SocketWindow.ButtonWidth / 2.0, 1);
        Check(label.Position.X > SocketWindow.ButtonX + 6.5 && label.End.X < SocketWindow.ButtonX + SocketWindow.ButtonWidth - 6.5, "button text touches the edge of its field");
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
