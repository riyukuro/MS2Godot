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
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// Display check (res://tests/break_window.tscn; args after `--` as in board_window.tscn, with --window dismantle|donation): the dismantle and
/// the donation window of a HudScene without a session; the server's answers are steps. The same steps run in either look, each leaving a shot.
/// Quits with 0 when every step holds. --steps FILE plays the steps of a text file instead.
/// </summary>
public partial class BreakWindowCheck : Node
{
    public override void _Ready()
    {
        var size = new Vector2I(1600, 900);
        if (EnchantWindowCheck.Arg("--size")?.Split('x') is [var w, var h]) size = new Vector2I(int.Parse(w), int.Parse(h));
        if (EnchantWindowCheck.Has("--phone")) (Settings.OriginalInventory, Settings.TouchWindows) = (false, Ms2.Formats.Options.TouchOptions.Mode.On);
        if (EnchantWindowCheck.Arg("--text") is { } text) Settings.TextSize = int.Parse(text);
        if (EnchantWindowCheck.Arg("--scale") is { } scale) Settings.UiScale = int.Parse(scale);
        ScreenMode.ApplyRequest(new Ms2.Formats.Options.WindowRequest(false, false, size.X, size.Y));
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new BreakWindowDriver { Name = "BreakWindowDriver" });
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class BreakWindowDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static bool OnPhone => EnchantWindowCheck.Has("--phone");

    readonly List<string> fails = new(), asked = new();
    readonly List<Item> bag = new();
    ItemBreakManager manager;
    string shotDir;
    HudScene hud;
    Vector2 mouse;
    bool donation;
    int started, sends;
    MessageBoxData box;

    void Check(bool ok, string what)
    {
        if (ok) return;
        fails.Add(what);
        GD.Print("break window FAIL: " + what);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
    T Field<T>(string name) where T : class => typeof(HudScene).GetField(name, Private)!.GetValue(hud) as T;
    void Call(string name, params object[] args) => typeof(HudScene).GetMethod(name, Private)!.Invoke(hud, args);

    ItemBreakDialogController Window => Field<ItemBreakDialogController>("itemBreak");
    MovieDialog Movie => Field<MovieDialog>("itemBreakMovie");
    Ms2.Ui.GameTables Tables => Field<Ms2.Ui.UiModel>("hudModel").Tables;
    BreakWindow Desk => Window?.Native as BreakWindow;
    PhoneBreakCanvas Drawn => Movie?.View?.Native as PhoneBreakCanvas;
    PhoneBreakWindow Phone => Drawn?.Window;
    const long First = 5001;        // the first item's number, after those of the bag that is there already

    async Task Shot(string name)
    {
        await Frames(3);
        if (shotDir == null) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        image?.SavePng(Path.Combine(shotDir, (donation ? "donation-" : "dismantle-") + name + ".png"));
    }

    // ---- the window and the server's answers

    void Fill()
    {
        bag.Clear();
        var ids = Enumerable.Range(11300002, 4000).Concat(Enumerable.Range(15000002, 600))
            .Where(i => !string.IsNullOrEmpty(Tables.ItemName(i)) && Tables.Items.Get(i) is { EnableBreak: not 0, HasSkinType: false }).Take(40).ToArray();
        Check(ids.Length == 40, "the data has items for this window");
        for (int i = 0; i < ids.Length; i++)
        {
            var item = Item.Create(Tables.Items, ids[i], 1);
            (item.Uid, item.Rarity) = (First + i, 1 + i % 4);
            item.Record = new EquipItem { Id = ids[i], Uid = item.Uid, Rarity = item.Rarity };
            bag.Add(item);
        }
        int stack = Enumerable.Range(20000001, 400000).Concat(Enumerable.Range(30000001, 2000000)).Concat(Enumerable.Range(40000001, 3000000)).FirstOrDefault(i => Tables.Items.Get(i) is { EnableBreak: not 0, IsStackable: true, HasSkinType: false } && !string.IsNullOrEmpty(Tables.ItemName(i)));
        if (stack != 0)
        {
            var many = Item.Create(Tables.Items, stack, 1);
            (many.Uid, many.Rarity, many.Count, many.Record) = (First + 40, 1, 60, new EquipItem { Id = stack, Uid = First + 40, Rarity = 1, Amount = 60 });
            bag.Add(many);
        }
        GD.Print($"   the stack is item {stack}");
        if (!OnPhone) return;
        Call("OfflineInventory");
        foreach (var item in bag)
        {
            var book = Field<ItemBook>("offlineBook");
            item.Record.Amount = Math.Max(1, item.Record.Amount);
            int free = 0;
            while (free < 200 && book.Get(item.Uid) == null) { item.Record.InventorySlot = (short)free++; book.Apply(new ItemMessage.Add(item.Record)); }
        }
    }

    void Manage()
    {
        manager = new ItemBreakManager
        {
            Send = Sent, Find = uid => bag.Find(i => i.Uid == uid), ShowBox = b => asked.Add($"box \"{b.Msg}\""), Text = key => Tables.Common(key) ?? key,
            Common = id => Tables.Common(id) ?? "", ItemName = i => ItemTooltip.FormatName(Tables, i), TextColor = Tables.Items.TextColor,
            NoticeId = (id, _) => asked.Add($"notice {id:x}"), NoticeKey = key => asked.Add("notice " + key),
        };
    }

    void Open(ItemBreakDialogController.Held held)
    {
        var c = new ItemBreakDialogController(donation) { Mgr = manager, TakeOver = held, ChatLine = (t, _) => asked.Add($"line \"{t}\""), ShowData = b => { asked.Add($"box {b.Type} \"{b.Msg}\""); box = b; } };
        typeof(HudScene).GetMethod("ShowItemBreak", Private)!.Invoke(hud, new object[] { c, (Action)(() => { }), (Action<ItemBreakDialogController.Held>)Open });
    }

    void Sent(IOutPacket p)
    {
        if (p is ItemDismantleRequest { Mode: 3 }) started++;
        sends++;
        asked.Add("sent " + p);
    }

    async Task Open(string kind)
    {
        if (Window is { IsClosed: false } before) { before.Close(); await Seconds(0.6); }
        donation = kind == "donation";
        started = 0;
        Fill();
        Manage();
        if (!Settings.OriginalInventory)
        {
            Call("PrepareBoardArts");
            var look = typeof(HudScene).GetField(donation ? "donationLook" : "dismantleLook", Private)!.GetValue(hud);
            if (look!.GetType().GetField("Started")!.GetValue(look) is Task start) await start;
        }
        var watch = Stopwatch.StartNew();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        Open((ItemBreakDialogController.Held)null);
        double ms = watch.Elapsed.TotalMilliseconds;
        await Frames(2);
        Looks("opened");
        GD.Print(FormattableString.Invariant($"   opened in {ms:0.0} ms, {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024} KB, {1 + Movie.View.NodeCount()} nodes"));
        await Seconds(0.6);
        var e = (AsDisplayObject)Movie.Host.Entity;
        GD.Print(FormattableString.Invariant($"   stands at {e.x:0.0} {e.y:0.0}, {e.width:0.0} x {e.height:0.0}, drawn at {Movie.View.GetGlobalTransformWithCanvas() * Vector2.Zero}"));
    }

    void Looks(string when)
    {
        Check(Window.Native == null == Settings.OriginalInventory, $"{when} {(Window.Native == null ? "as the movie" : "natively")}");
        Check(OnPhone == (Phone is { Bag: not null }) || Settings.OriginalInventory, $"{when}: the page for fingers with the bag is {(Phone == null ? "not " : "")}there");
    }

    int[] Goods(int n) => Enumerable.Range(40100001, 400).Where(i => !string.IsNullOrEmpty(Tables.ItemName(i))).Take(n).ToArray();

    void List(int from, int count)
    {
        for (int i = from; i < from + count; i++) manager.OnPacket(new ItemDismantlePacket(1) { Uid = First + i, Slots = new[] { new DismantleSlot((ushort)i, First + i, 1) } });
    }

    // ---- the mouse

    Vector2 At(double x, double y)
    {
        var e = (AsDisplayObject)Movie.Host.Entity;
        double scale = Desk?.Fit ?? 1;
        return Movie.View.GetGlobalTransformWithCanvas() * new Vector2((float)(e.x + x * scale), (float)(e.y + y * scale));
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

    async Task Click(double x, double y, int times = 1, MouseButton with = MouseButton.Left)
    {
        Move(At(x, y)); await Frames(3);
        for (int i = 0; i < times; i++) { Button(with, true); await Frames(2); Button(with, false); await Frames(2); }
    }

    static BreakWindow.Rect BoxOf(bool donation, BreakPart part) => new BreakWindow(donation ? BreakKind.Donation : BreakKind.Dismantle).BoxOf(part);
    Vector2 Middle(BreakPart part) { var b = BoxOf(donation, part); return new Vector2((float)(b.X + b.Width / 2), (float)(b.Y + b.Height / 2)); }
    Task Press(BreakPart part, int times = 1)
    {
        if (Phone != null) return Tap(Phone.Materials, part switch { BreakPart.Many => "many", BreakPart.Type => "type", BreakPart.Rank => "rank", _ => "submit" }, times);
        var m = Middle(part);
        return Click(m.X, m.Y, times);
    }

    void Away() => Move(OnPhone ? new Vector2(3, GetViewport().GetVisibleRect().Size.Y - 2) : new Vector2(3, 3));

    // ---- the finger

    async Task Tap(PhoneArea area, string name, int times = 1)
    {
        Phone.Settle();
        if (area.Find(name) is not { } p) { Check(false, name + " is not there"); return; }
        bool still = area.Parts.Contains(p);
        if (!still) { area.List.Show(p); Phone.Mark(area); await Frames(2); }
        var b = still ? p.Box : p.Box.Moved(area.List.View.X, area.List.View.Y - area.List.Scroll.Offset);
        Move(GetWindow().GetFinalTransform().AffineInverse() * new Vector2(b.X + b.W / 2f, b.Y + b.H / 2f)); await Frames(3);
        for (int i = 0; i < times; i++) { Button(MouseButton.Left, true); await Frames(1); Button(MouseButton.Left, false); await Frames(2); }
    }

    /// <summary>A tap on an item of the bag, on the tab where it is.</summary>
    async Task TapItem(long uid, int times, bool hold)
    {
        int slot = -1;
        for (int t = -1; t < Phone.Bag.Tabs.Count && slot < 0; t++)
        {
            if (t >= 0) { Phone.Bag.Pick(t); await Seconds(0.3); }
            for (int i = 0; i < Phone.Bag.Slots && slot < 0; i++) if (Phone.Bag.Controller.ShownUidAt(i) == uid) slot = i;
        }
        if (slot < 0) { Check(false, $"the bag shows item {uid}"); return; }
        if (!hold) { await Tap(Phone.Items, "slot " + slot, times); return; }
        Phone.Settle();
        Phone.Items.Find("slot " + slot).Hold();
    }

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

    // ---- steps

    public override async void _Ready()
    {
        shotDir = EnchantWindowCheck.Arg("--shot-dir");
        if (shotDir != null) Directory.CreateDirectory(shotDir);
        try
        {
            for (int i = 0; i < 600 && hud == null; i++) { await Frames(1); hud = GetTree().CurrentScene as HudScene; }
            await Seconds(3);
            await RunSteps(EnchantWindowCheck.Arg("--steps") is { } file ? File.ReadAllLines(file) : (EnchantWindowCheck.Arg("--window") == "donation", OnPhone) switch { (true, false) => Donation, (true, true) => PhoneDonation, (_, true) => PhoneDismantle, _ => Dismantle });
        }
        catch (Exception e) { Check(false, e.ToString()); }
        GD.Print(fails.Count == 0 ? "break window: OK" : $"break window: FAIL ({fails.Count})");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static readonly string[] Dismantle =
    {
        "open dismantle, away, wait 0.5, shot empty, align, press 1, started 0, cost empty",
        "list 0 22, expect 5, away, wait 0.4, shot listed, align, cost listed, icons listed 10, wheel 1, away, wait 0.3, shot scrolled",
        "type, wait 0.4, shot types, choice 1, rank, wait 0.4, shot ranks, choice 3, wait 0.5, shot chosen, many",
        "press 2, yes, wait 0.4, shot film-a, wait 0.4, shot film-b, wait 1, away, shot film-c, started 1, result 5, wait 0.1, shot done-a, wait 0.3, shot done-b, wait 1, away, wait 0.4, shot done, align, cost done",
        "press 1, wait 0.6, away, wait 0.3, shot again, started 1",
        "list 0 3, expect 2, press 1, wait 1.5, started 2, looks, started 2, wait 0.5, refuse, wait 0.5, shot refused",
        "press 1, wait 1.5, started 3, result 2, wait 1, looks, away, wait 0.4, shot taken-over, twice, over",
    };
    static readonly string[] Donation =
    {
        "open donation, away, wait 0.5, shot empty, align, press 1, started 0, cost empty",
        "list 0 22, away, wait 0.4, shot listed, icons listed 10, wheel 1, away, wait 0.3, shot scrolled",
        "press 2, yes, wait 0.4, shot film-a, wait 0.6, shot film-b, wait 1, away, shot film-c, started 1, looks, started 1, result 0, wait 0.2, shot done-a, wait 1.2, away, wait 0.4, shot done, cost done",
        "press 1, wait 1, gone",
    };

    static readonly string[] PhoneDismantle =
    {
        "open dismantle, away, wait 5, shot empty, align, press 1, started 0, wait 3.2, cost empty",
        "put 3, sends 1, put 4 2, sends 1, list 0 9, expect 2, away, wait 0.4, shot listed, align, list 9 17, expect 7, away, wait 0.4, shot many, align, cost many",
        "put 3, sends 1, take 5 2, sends 1, hold 3, away, wait 0.4, shot details, align, close, stack 1, away, wait 0.4, shot count, align, popup yes 2, sends 1",
        "type, wait 0.4, shot types, align, choice 1, rank, wait 0.4, shot ranks, align, choice 3, wait 0.5, shot chosen, many, sends 1",
        "press 2, yes, wait 0.4, shot film-a, wait 0.4, shot film-b, wait 1, shot film-c, started 1, put 2, sends 0, result 5, wait 0.1, shot done-a, wait 1.6, away, shot done, align, cost done",
        "press 1, wait 0.6, away, wait 0.3, shot again, align, started 1",
        "list 0 3, expect 2, press 1, wait 1.5, started 2, looks, started 2, relayout, started 2, wait 0.5, refuse, wait 0.5, shot refused",
        "press 1, wait 1.5, started 3, result 2, wait 1, looks, away, wait 0.4, shot taken-over, bag, wait 0.4, shot no-bag, align, twice, over",
    };
    static readonly string[] PhoneDonation =
    {
        "open donation, away, wait 5, shot empty, align, press 1, started 0, wait 3.2, cost empty",
        "put 3, sends 1, list 0 22, away, wait 0.4, shot listed, align",
        "press 2, yes, wait 0.4, shot film-a, wait 0.6, shot film-b, wait 1, shot film-c, started 1, relayout, started 1, result 0, wait 0.2, shot done-a, wait 1.2, away, wait 0.4, shot done, cost done",
        "press 1, wait 1, gone",
    };

    async Task RunSteps(string[] lines)
    {
        foreach (var line in lines.SelectMany(l => l.Split(',')).Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#'))
        {
            var a = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            double Num(int i, double none = 1) => a.Length > i ? double.Parse(a[i], CultureInfo.InvariantCulture) : none;
            asked.Clear();
            if (a[0] is not ("sends" or "wait")) sends = 0;
            switch (a[0])
            {
                case "open": await Open(a[1]); break;
                case "list": List((int)Num(1), (int)Num(2)); break;
                case "expect": manager.OnPacket(new ItemDismantlePacket(5) { Previews = Goods((int)Num(1)).Select((id, i) => new DismantlePreview(id, 1 + i, 1 + i * 1200)).ToArray() }); break;
                case "result":
                    manager.OnPacket(new ItemDismantlePacket(3) { Type = (byte)(donation ? 2 : 1), Rewards = Goods((int)Num(1)).Select((id, i) => new DismantleReward(id, 1 + i * 1300)).ToArray() });
                    break;
                case "refuse": manager.OnPacket(new ItemDismantlePacket(4) { Result = 3 }); break;
                case "press": await Press(BreakPart.Submit, (int)Num(1)); break;
                case "yes": Check(box != null, "a question is out"); var answered = box; box = null; answered?.Callback?.Invoke(0, answered); break;
                case "type": await Press(BreakPart.Type); break;
                case "rank": await Press(BreakPart.Rank); break;
                case "choice" when Phone != null: await Tap(Phone.Popup, Phone.PopupName + " " + a[1]); break;
                case "put": await TapItem(First + (int)Num(1), (int)Num(2), false); break;
                case "take": await Tap(Phone.Item, "item " + a[1], (int)Num(2)); break;
                case "hold": await TapItem(First + (int)Num(1), 1, true); break;
                case "stack": if (bag.Count > 40) await TapItem(First + 40, (int)Num(1), false); break;
                case "popup": if (Phone.PopupName != null) await Tap(Phone.Popup, a[1], (int)Num(2)); break;
                case "close": Phone.ClosePopup(); break;
                case "sends": Check(sends == (int)Num(1), $"{sends} requests are sent, not {a[1]}"); break;
                case "bag": Call("ToggleInventory"); break;
                case "relayout": Call("RelayoutPhoneBoards"); await Seconds(0.6); Looks("laid out again"); break;
                case "choice": var from = opened; await Click(from.X, from.Y + 15 + 1 + BreakWindow.ChoiceRow * (Num(1) + 0.5)); break;
                case "many": await Press(BreakPart.Many); break;
                case "started": Check(started == (int)Num(1), $"{started} starts are out, not {a[1]}"); break;
                case "gone": Check(Window.IsClosed && Movie == null, "the window is closed"); break;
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
                case "leak": await WindowLeak.Run(GetTree().Root, Seconds, () => Open(a[1]), () => Window?.Close(), () => [Window, Movie, Movie?.View?.Native], Check); break;
                case "twice":
                    var old = Movie;
                    Window.Close();
                    var watch = Stopwatch.StartNew();
                    long bytes = GC.GetAllocatedBytesForCurrentThread();
                    Open((ItemBreakDialogController.Held)null);
                    GD.Print(FormattableString.Invariant($"   opened again in {watch.Elapsed.TotalMilliseconds:0.0} ms, {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024} KB"));
                    Check(Movie != old, "opened again in the same frame");
                    Looks("opened again");
                    await Seconds(0.6);
                    Check(!IsInstanceValid(old) || old.Released, "the closed one is gone");
                    Check(Movie.IsVisibleInTree(), "the new one is there");
                    break;
                case "over": Window.Close(); await Seconds(0.8); Check(Movie == null, "the closed window is gone"); break;
                case "away": Away(); break;
                case "click": await Click(Num(1), Num(2)); break;
                case "point": Move(At(Num(1), Num(2))); break;
                case "wheel":
                    var bagMiddle = Middle(BreakPart.Item);
                    Move(At(bagMiddle.X, bagMiddle.Y)); await Frames(2);
                    for (int n = 0; n < Num(1); n++) { Button(MouseButton.WheelDown, true); Button(MouseButton.WheelDown, false); await Frames(2); }
                    break;
                case "language":        // the game's from here on; the window has to be opened again for it
                    Window?.Close();
                    await Seconds(0.6);
                    Check(EnchantWindowCheck.Speak((int)Num(1)), "the data has no language " + a[1]);
                    break;
                case "wait": await Seconds(Num(1)); break;
                case "warm":            // what of the first open is making the pictures
                    var made = Stopwatch.StartNew();
                    PhoneUi.For(Field<UiAssets>("assets"), GetWindow(), PhoneWorkWindow.LayoutWidth);
                    GD.Print(FormattableString.Invariant($"   the page's pictures took {made.Elapsed.TotalMilliseconds:0.0} ms"));
                    Call("CreateShopBag");
                    GD.Print(FormattableString.Invariant($"   and the bag's controller to {made.Elapsed.TotalMilliseconds:0.0} ms"));
                    break;
                case "shot": await Shot(a[1]); break;
                case "series": await Series(a[1], (int)Num(2), (int)Num(3)); break;
                case "lights":          // when the lights over the result's rows begin, by the film's frame
                    for (int n = 0; n < Num(1); n++, await Frames(1))
                        GD.Print($"   lights: film {(Desk?.Frame ?? (Movie.Host.Child("m_breakMovie") as AsMovieClip)?.currentFrame ?? 0)}: " + string.Join(" ", Lights(Movie.Host.Entity as AsContainer)));
                    break;
                case "align": if (Phone != null) { Away(); await Frames(3); await Measured(); } else await Align(); break;
                case "cost": await Cost(a[1]); break;
                case "icons": Away(); await Frames(3); if (!OnPhone && !Settings.OriginalInventory) await IconsAgain.Check(Movie, Field<UiAssets>("assets"), a[1], (int)Num(2), Frames, Check); break;
                default: Check(false, "unknown step " + line); break;
            }
            if (a[0] is "type" or "rank") opened = Middle(a[0] == "type" ? BreakPart.Type : BreakPart.Rank);
            if (a[0] is not ("wait" or "result" or "shot")) await Frames(4);
            GD.Print("STEP " + line + (asked.Count > 0 ? "   " + string.Join("; ", asked) : ""));
        }
    }
    Vector2 opened;

    static IEnumerable<int> Lights(AsContainer of)
    {
        for (int i = 0; of != null && i < of.numChildren; i++)
        {
            var c = of.getChildAt(i) as AsDisplayObject;
            if (c?.name == "m_eff" && c is AsMovieClip lit) yield return lit.visible ? lit.currentFrame : -lit.currentFrame;
            else foreach (int f in Lights(c as AsContainer)) yield return f;
        }
    }

    /// <summary>Shots of a film, one every so many frames, saved when all are taken; says how far the film is in each.</summary>
    async Task Series(string name, int count, int every)
    {
        var shots = new List<(Image Picture, string At)>();
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < count; i++)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            string at = (Desk?.Frame ?? (Movie.Host.Child("m_breakMovie") as AsMovieClip)?.currentFrame ?? 0).ToString(CultureInfo.InvariantCulture);
            shots.Add((GetViewport().GetTexture().GetImage(), $"{at} ({watch.ElapsedMilliseconds} ms)"));
            await Frames(every);
        }
        GD.Print($"   {name}: frames " + string.Join(", ", shots.Select(s => s.At)));
        for (int i = 0; i < count; i++)
        {
            if (shotDir != null) shots[i].Picture.SavePng(Path.Combine(shotDir, $"{(donation ? "donation" : "dismantle")}-{name}{i:00}.png"));
            shots[i].Picture.Dispose();
        }
    }

    // ---- measuring the drawn picture

    /// <summary>Measures by the drawn pixels where slots and texts stand, prints each box from its part's corner in the window's units, and
    /// checks that the slots stand in even rows and columns, that each label is in its button's middle and that no text touches the edge of
    /// its field. A run in each look gives two lists to compare.</summary>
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
            Check(box != null || Desk == null || what == "button text", $"{what}: nothing is drawn");
            var b = box is { } d ? new Rect2((d.Position - corner) / pixel, d.Size / pixel) : new Rect2((float)x, (float)y, (float)w, (float)h);
            GD.Print(FormattableString.Invariant($"   ink {what}: {b.Position.X - x:0.0} {b.Position.Y - y:0.0} {b.End.X - x:0.0} {b.End.Y - y:0.0}"));
            return b;
        }
        // the movie's places are only printed, to compare
        void Same(string what, double a, double b, double by = 0) =>
            Check(Desk == null || Math.Abs(a - b) <= near + by, FormattableString.Invariant($"{what}: {a:0.0} and {b:0.0} are more than a pixel apart"));
        void Inside(string what, Rect2 box, double x, double w) =>
            Check(box.Position.X > x + 0.5 && box.End.X < x + w - 0.5, $"{what} touches the edge of its field");

        var size = GetViewport().GetVisibleRect().Size;
        var win = Desk ?? new BreakWindow(donation ? BreakKind.Donation : BreakKind.Dismantle);
        if (Desk != null) Check(At(0, 0) is { X: >= 0, Y: >= 0 } && At(BreakWindow.Width, win.Height) is var end && end.X <= size.X && end.Y <= size.Y, "the whole window is on the screen");
        if (Desk == null || Desk.BagShown)
        {
            Rect2? kept = null;
            var bagBox = win.BoxOf(BreakPart.Item);
            for (int i = 0; i < BreakWindowState.Columns * BreakWindowState.ShownRows; i++)
            {
                if (Window.ItemAt(Window.SlotNames[i]) != 0) continue;      // the ground shows only where nothing lies
                double x = bagBox.X + i % 5 * BreakWindow.SlotStep, y = bagBox.Y + i / 5 * BreakWindow.SlotStep;
                var slot = Ink($"slot {i}", x - 2, y - 2, 64, 64, 5);
                var shift = new Rect2(slot.Position - new Vector2((float)x, (float)y), slot.Size);
                kept ??= shift;
                Same($"slot {i}, left", shift.Position.X, kept.Value.Position.X);
                Same($"slot {i}, top", shift.Position.Y, kept.Value.Position.Y);
            }
        }
        Inside("title", Ink("title", 80, 21, 272, 22, 100), 78, 275);      // it begins at 80, its black line a little before
        var desc = donation ? new Rect2(62, 93, 316, 100) : new Rect2(14, 62, 400, 84);
        Inside("what to do", Ink("what to do", desc.Position.X, desc.Position.Y, desc.Size.X, desc.Size.Y, 50), desc.Position.X - 1, desc.Size.X + 2);
        if (Desk is { ButtonShown: false }) return;
        var button = win.BoxOf(BreakPart.Submit);
        var label = Ink("button text", button.X + 14, button.Y + 12, button.Width - 28, button.Height - 24, 40);
        if (Desk is not { ButtonOn: false }) Same("button text, middle", label.GetCenter().X, button.X + button.Width / 2, 1);
        if (donation) return;
        var many = win.BoxOf(BreakPart.Many);
        Same("add many, middle", Ink("add many", many.X + 5, many.Y + 5, many.Width - 10, many.Height - 10, 70).GetCenter().X, many.X + many.Width / 2, 1);
        foreach (var part in new[] { BreakPart.Type, BreakPart.Rank })
        {
            var b = win.BoxOf(part);
            Inside(part + " text", Ink(part + " text", b.X + 6, b.Y + 5, b.Width - 34, b.Height - 10, 60), b.X + 5, b.Width - 32);
        }
        Inside("heading", Ink("heading", 60, 587, 336, 22, 50), 59, 338);
    }

    /// <summary>What 240 frames cost with the window as it is: in how many its canvas runs and what the main thread allocates in one.</summary>
    async Task Cost(string name)
    {
        Away();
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
