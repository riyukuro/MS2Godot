using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Maple2.PacketLib.Tools;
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
/// Display check (res://tests/board_window.tscn; args after `--`: --window-ui=classic|native, --size WxH, --shot-dir DIR, --phone, --text PERCENT, --scale PERCENT):
/// the limit break and the transfer window of a HudScene without a session; the server's answers are steps. The same steps run in either
/// look, each leaving a shot. Quits with 0 when every step holds. --steps FILE plays the steps of a text file instead.
/// </summary>
public partial class BoardWindowCheck : Node
{
    public override void _Ready()
    {
        var size = new Vector2I(1280, 720);
        if (EnchantWindowCheck.Arg("--size")?.Split('x') is [var w, var h]) size = new Vector2I(int.Parse(w), int.Parse(h));
        if (EnchantWindowCheck.Has("--phone")) (Settings.OriginalInventory, Settings.TouchWindows) = (false, Ms2.Formats.Options.TouchOptions.Mode.On);
        if (EnchantWindowCheck.Arg("--text") is { } text) Settings.TextSize = int.Parse(text);
        if (EnchantWindowCheck.Arg("--scale") is { } scale) Settings.UiScale = int.Parse(scale);
        ScreenMode.ApplyRequest(new Ms2.Formats.Options.WindowRequest(false, false, size.X, size.Y));
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new BoardWindowDriver { Name = "BoardWindowDriver" });
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class BoardWindowDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly int[] LimitBreakIds = { 13100313, 13200308, 13300307, 13400306, 15000312, 15100304, 15200311, 15300307, 15400293, 15500225, 15600227 };
    static bool OnPhone => EnchantWindowCheck.Has("--phone");

    readonly List<string> fails = new(), asked = new();
    readonly List<Item> bag = new();
    string shotDir;
    HudScene hud;
    Vector2 mouse;
    bool limit;
    int sent, talkEnds;
    long picked;

    void Check(bool ok, string what)
    {
        if (ok) return;
        fails.Add(what);
        GD.Print("board window FAIL: " + what);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
    T Field<T>(string name) where T : class => typeof(HudScene).GetField(name, Private)!.GetValue(hud) as T;
    void Call(string name, params object[] args) => typeof(HudScene).GetMethod(name, Private)!.Invoke(hud, args);

    UnlimitedEnchantDialogController Limit => Field<UnlimitedEnchantDialogController>("unlimitedEnchant");
    ItemEnchantTransformDialogController Transfer => Field<ItemEnchantTransformDialogController>("enchantTransform");
    IBoardController Window => limit ? Limit : Transfer;
    MovieDialog Movie => Field<MovieDialog>(limit ? "unlimitedEnchantMovie" : "enchantTransformMovie");
    Ms2.Ui.GameTables Tables => Field<Ms2.Ui.UiModel>("hudModel").Tables;
    PhoneBoardCanvas Drawn => Movie?.View?.Native as PhoneBoardCanvas;
    PhoneBoardWindow Phone => Drawn?.Window;

    async Task Shot(string name)
    {
        await Frames(3);
        if (shotDir == null) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        image?.SavePng(Path.Combine(shotDir, (limit ? "limit-" : "transfer-") + name + ".png"));
    }

    /// <summary>Takes <paramref name="count"/> pictures of what runs now, one every <paramref name="every"/> seconds, and writes them once it is
    /// over; their names have the milliseconds.</summary>
    async Task Roll(string name, int count, double every)
    {
        var taken = new List<(long Ms, Image Picture)>();
        var watch = Stopwatch.StartNew();
        while (taken.Count < count)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (watch.Elapsed.TotalSeconds >= taken.Count * every) taken.Add((watch.ElapsedMilliseconds, GetViewport().GetTexture().GetImage()));
        }
        foreach (var (ms, picture) in taken)
        {
            if (shotDir != null) picture.SavePng(Path.Combine(shotDir, $"{(limit ? "limit-" : "transfer-")}{name}-{ms:0000}.png"));
            picture.Dispose();
        }
    }

    /// <summary>The six signs around the ring go on pulsing after the result's burst: each has to grow brighter and darker within a round
    /// of their clip.</summary>
    async Task Signs()
    {
        (double X, double Y, double W, double H)[] places = { (248, 103, 34, 38), (414, 105, 34, 37), (480, 242, 43, 30), (408, 372, 41, 34), (241, 370, 38, 36), (170, 239, 36, 34) };
        var least = new double[places.Length];
        var most = new double[places.Length];
        Array.Fill(least, double.MaxValue);
        for (int n = 0; n < 14; n++)
        {
            await Seconds(0.06);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            for (int i = 0; i < places.Length; i++)
            {
                var (x, y, w, h) = places[i];
                Vector2I from = (Vector2I)At(x, y), to = (Vector2I)At(x + w, y + h);
                double sum = 0;
                for (int py = from.Y; py < to.Y; py++) for (int px = from.X; px < to.X; px++) sum += image.GetPixel(px, py).B8;
                double mean = sum / Math.Max(1, (to.X - from.X) * (to.Y - from.Y));
                (least[i], most[i]) = (Math.Min(least[i], mean), Math.Max(most[i], mean));
            }
        }
        for (int i = 0; i < places.Length; i++)
            Check(most[i] - least[i] > 8, FormattableString.Invariant($"sign {i} is still: its blue stays between {least[i]:0} and {most[i]:0}"));
    }

    /// <summary>The dark band behind the chosen item's three lines reaches below the last one: beside the ring it is darker than the board
    /// under it.</summary>
    async Task Band()
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        double Light(double y)
        {
            Vector2I from = (Vector2I)At(150, y), to = (Vector2I)At(185, y + 35);
            double sum = 0;
            for (int py = from.Y; py < to.Y; py++) for (int px = from.X; px < to.X; px++) sum += image.GetPixel(px, py).Luminance * 255;
            return sum / ((to.X - from.X) * (to.Y - from.Y));
        }
        var (band, board) = (Light(293), Light(355));
        Check(band < board - 3, FormattableString.Invariant($"no dark band behind the chosen item's lines: {band:0.0}, the board {board:0.0}"));
    }

    // ---- the windows and the server's answers

    void Fill(int count)
    {
        bag.Clear();
        var kinds = new List<(int Id, int Rank, int Enchant)>();
        if (limit)
            foreach (int id in LimitBreakIds)
            {
                var d = Tables.Items.Get(id);
                if (d?.UnlimitedEnchantMaxGrade > 0 && Tables.ItemOptions.EnchantLimitOf(d) is { } l) kinds.Add((id, 4, l.MaxGrade));
            }
        else
            foreach (int id in Tables.EnchantTransform.ItemIds.OrderBy(i => i))
            {
                if (Tables.Items.Get(id) is not { } d) continue;
                for (int rank = 1; rank <= 6; rank++)
                    for (int e = 0; e <= 20; e++)
                        if (kinds.Count < 12 && !kinds.Any(k => k.Id == id) && Tables.EnchantTransform.Find(id, rank, d.LevelLimit, e, d.EquipSubtype) != null) kinds.Add((id, rank, e));
                if (kinds.Count >= 12) break;
            }
        Check(kinds.Count > 0, "the data has items for this window");
        for (int i = 0; i < count && kinds.Count > 0; i++)
        {
            var (id, rank, enchant) = kinds[i % kinds.Count];
            var item = Item.Create(Tables.Items, id, 1);
            (item.Uid, item.Rarity, item.EnchantLevel) = (1 + i, rank, enchant);
            item.Record = new EquipItem { Id = id, Uid = item.Uid, Rarity = rank };
            item.Record.Enchant.Level = enchant;
            foreach (int stat in new[] { 1, 26, 27, 28 }) item.Record.Options.Stat[0][stat] = 200;
            bag.Add(item);
        }
    }

    void OpenLimit(UnlimitedEnchantDialogController.Held held, long first)
    {
        var c = new UnlimitedEnchantDialogController
        {
            FirstItem = first, TakeOver = held, FindItem = uid => bag.Find(i => i.Uid == uid), BagItems = cat => cat == 0 ? bag : new List<Item>(),
            WornItems = () => Array.Empty<Item>(), CountByTag = _ => 2500, Send = Sent,
        };
        c.NoticeText += Said;
        c.TalkEnd += () => talkEnds++;
        typeof(HudScene).GetMethod("ShowUnlimitedEnchant", Private)!.Invoke(hud, new object[] { c, (Action<UnlimitedEnchantDialogController.Held, long>)OpenLimit });
    }

    void OpenTransfer(ItemEnchantTransformDialogController.Held held, long first)
    {
        var c = new ItemEnchantTransformDialogController
        {
            FirstItem = first, TakeOver = held, GearItems = () => bag, Now = () => 1_000_000, Money = () => long.MaxValue, Send = Sent,
        };
        c.NoticeText += Said;
        c.ShowData = d => asked.Add($"box {d.Type} \"{d.Msg}\"");
        typeof(HudScene).GetMethod("ShowEnchantTransform", Private)!.Invoke(hud, new object[] { c, (Action<ItemEnchantTransformDialogController.Held, long>)OpenTransfer });
    }

    void Said(string text) => asked.Add($"notice \"{text}\"");
    void Sent(IOutPacket p)
    {
        if (p is not LimitBreakRequest { Mode: 0 }) sent++;      // the movie asks for a price of its own accord too
        asked.Add("sent " + p);
        picked = p switch { LimitBreakRequest r => r.Uid, TransferEnchantRequest r => r.Uid, _ => picked };
    }

    async Task Open(string kind, int count)
    {
        if (Window is { } before) before.Close();
        await Frames(3);
        limit = kind == "limit";
        (picked, sent, talkEnds) = (0, 0, 0);
        Fill(count);
        if (!Settings.OriginalInventory)
        {
            Call("PrepareBoardArts");
            var look = typeof(HudScene).GetField(limit ? "limitBreakLook" : "transferLook", Private)!.GetValue(hud);
            if (look!.GetType().GetField("Started")!.GetValue(look) is Task started) await started;
        }
        if (OnPhone)        // in the game the shared pictures of the phone's windows are made long before one is opened
        {
            PhoneUi.Prepare(Field<UiAssets>("assets"), GetWindow());
            for (int i = 0; i < 6000 && PhoneUi.Working; i++) await Frames(1);
            Check(!PhoneUi.Working, "a worker is still preparing the phone windows");
        }
        var watch = Stopwatch.StartNew();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        if (limit) OpenLimit(null, 0); else OpenTransfer(null, 0);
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

    /// <summary>The price of the chosen item, or with <paramref name="mode"/> 1 the item after the break. With global data the answer is
    /// the global server's: its own price before the materials, and its numbers for their kinds.</summary>
    void Answer(byte mode, int materials = 4)
    {
        bool global = !Field<UiAssets>("assets").Packs.Exists("Xml", "string/kr/stringcommon.xml");
        var profile = Limit.Profile = global ? Ms2.Net.ProtocolProfile.Gms2 : Ms2.Net.ProtocolProfile.Kms2525;
        int Wire(int tag) => global ? Enumerable.Range(1, 400).First(t => ItemTags.FromWire(t, true) == tag) : tag;
        var w = new ByteWriter();
        w.WriteByte(mode); w.WriteLong(picked);
        if (mode == 0)
        {
            if (global) w.WriteLong(1_171_000);
            var tags = new List<int>();
            foreach (string tag in new[] { "Onix", "ChaosOnix", "CrystalPiece" }) tags.Add(ItemTags.ByName(tag));
            tags.Add(UnlimitedEnchantDialogController.MesoTag);
            tags = tags.TakeLast(materials).ToList();
            w.WriteByte((byte)tags.Count);
            foreach (int tag in tags) { w.WriteInt(0); w.WriteInt(Wire(tag)); w.WriteInt(tag == UnlimitedEnchantDialogController.MesoTag ? 4000 : 1200 + tag % 7); }
        }
        w.WriteBytes(new byte[600]);   // an item without values
        var r = new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray());
        Limit.OnPacket(LimitBreakPacket.Read(r, profile), r);
    }

    void Refuse()
    {
        var w = new ByteWriter();
        w.WriteByte(2); w.WriteShort(1);
        var r = new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray());
        Limit.OnPacket(LimitBreakPacket.Read(r), r);
    }

    // ---- the mouse and the finger

    /// <summary>A point of the window (its own coordinates) on the screen.</summary>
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

    async Task Put(int place)
    {
        if (OnPhone && !Settings.OriginalInventory) { await Tap(Phone.Items, "items " + (place + 1)); return; }
        var (x, y) = BoardWindow.SlotPlace(place);
        await Click(x + 30, y + 30);
    }

    Task Press(int times) => OnPhone && !Settings.OriginalInventory ? Tap(Phone.Materials, "submit", times)
        : Click(BoardWindow.ButtonX + BoardWindow.ButtonWidth / 2, BoardWindow.ButtonY + BoardWindow.ButtonHeight / 2, times);

    void Away() => Move(OnPhone ? new Vector2(3, GetViewport().GetVisibleRect().Size.Y - 2) : new Vector2(3, 3));

    // ---- steps

    public override async void _Ready()
    {
        shotDir = EnchantWindowCheck.Arg("--shot-dir");
        if (shotDir != null) Directory.CreateDirectory(shotDir);
        try
        {
            for (int i = 0; i < 600 && hud == null; i++) { await Frames(1); hud = GetTree().CurrentScene as HudScene; }
            await Seconds(3);
            await RunSteps(EnchantWindowCheck.Arg("--steps") is { } file ? File.ReadAllLines(file) : Survey.Where(l => l[0] == (EnchantWindowCheck.Arg("--window") ?? "limit")[0]).SelectMany(l => l[2..].Split(", ")).ToArray());
        }
        catch (Exception e) { Check(false, e.ToString()); }
        GD.Print(fails.Count == 0 ? "board window: OK" : $"board window: FAIL ({fails.Count})");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>The steps of the two windows, l and t (--window limit|transfer).</summary>
    static readonly string[] Survey =
    {
        "l open limit 22, away, wait 0.6, shot empty, align, cost empty",
        "l item 2, paid 0, wait 0.2, shot asked, price 4, away, wait 1, shot chosen, align, cost chosen, icons limit 20",
        "l press 2, paid 1, wait 0.3, shot paid, item 3, paid 1, result, wait 0.3, away, shot film-a, wait 0.3, shot film-b, wait 1.5, away, wait 0.4, shot done, signs, align, cost done",
        "l press 2, paid 1, price 2, wait 1, away, wait 0.4, shot again, align, press, paid 2, refuse, wait 0.5, press, paid 3, result, wait 2",
        "l item 1, price 4, wait 1, press, looks, paid 4, wait 0.3, result, wait 2, shot taken-over, twice, over",
        "t open transfer 22, away, wait 0.6, shot empty, align, cost empty",
        "t item 2, wait 0.2, shot asked, away, wait 1, shot chosen, band, align, cost chosen, icons transfer 20",
        "t press 2, paid 1, wait 0.3, shot paid, item 3, paid 1, done, wait 0.3, away, shot film-a, wait 0.3, shot film-b, wait 1.5, away, wait 0.4, shot done, signs, align, cost done",
        "t press 2, wait 0.5, paid 1, item 1, wait 1, press, looks, paid 2, wait 0.3, done, wait 2, shot taken-over, twice",
        "t open transfer 60, wait 0.5, wheel 2, away, wait 0.4, shot scrolled, item 1, over",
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
                case "open": await Open(a[1], (int)Num(2)); break;
                case "item": await Put((int)Num(1)); break;
                case "price": Answer(0, (int)Num(1)); break;
                case "result": Answer(1); break;
                case "refuse": Refuse(); break;
                case "done": bag.RemoveAll(i => i.Uid == picked); Transfer.OnTransformResult(); break;
                case "press": await Press((int)Num(1)); break;
                case "paid": Check(sent == (int)Num(1), $"{a[1]} payments are out by now, not {sent}"); break;
                case "looks":           // "Original windows" on and off again with a request out
                    var chosen = Settings.OriginalInventory;
                    foreach (bool classic in new[] { !chosen, chosen })
                    {
                        Settings.OriginalInventory = classic;
                        Call("ShowNativeParts");
                        await Frames(4);
                        Looks("switched");
                    }
                    Check(talkEnds == 0, "another look does not end the talk");
                    break;
                case "twice":
                    var old = Movie;
                    Window.Close();
                    if (limit) OpenLimit(null, 0); else OpenTransfer(null, 0);
                    Check(Movie != old, "opened again in the same frame");
                    Looks("opened again");
                    await Frames(3);
                    Check(!IsInstanceValid(old) || old.Released, "the closed one is gone");
                    Check(Movie.IsVisibleInTree(), "the new one is there");
                    break;
                case "icons": Away(); await Frames(3); if (!OnPhone && Window.Native != null) await IconsAgain.Check(Movie, Field<UiAssets>("assets"), a[1], (int)Num(2), Frames, Check); break;
                case "over": Window.Close(); await Seconds(0.5); Check(Movie == null, "the closed window is gone"); break;
                case "away": Away(); break;
                case "click": await Click(Num(1), Num(2)); break;
                case "wheel":
                    if (OnPhone) break;
                    Move(At(BoardWindow.BagX + 100, BoardWindow.BagY + 100)); await Frames(2);
                    for (int n = 0; n < Num(1); n++) { Button(MouseButton.WheelDown, true); Button(MouseButton.WheelDown, false); await Frames(2); }
                    break;
                case "language":        // the game's from here on; the window has to be opened again for it
                    Window.Close();
                    await Seconds(0.3);
                    Check(EnchantWindowCheck.Speak((int)Num(1)), "the data has no language " + a[1]);
                    break;
                case "wait": await Seconds(Num(1)); break;
                case "shot": await Shot(a[1]); break;
                case "roll": await Roll(a[1], (int)Num(2, 24), Num(3, 0.08)); break;
                case "band": if (!OnPhone) await Band(); break;
                case "signs": if (!OnPhone) await Signs(); break;
                case "align": if (OnPhone) await Measured(); else await Align(); break;
                case "cost": if (!OnPhone) await Cost(a[1]); break;
                default: Check(false, "unknown step " + line); break;
            }
            if (a[0] is not ("wait" or "result" or "done" or "shot")) await Frames(6);
            GD.Print("STEP " + line + (asked.Count > 0 ? "   " + string.Join("; ", asked) : ""));
        }
    }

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

    /// <summary>Measures by the drawn pixels where slots and texts stand, prints each box from its part's corner in the window's units, and
    /// checks that the slots stand in even rows and columns, that the button's label is in its middle, that each count stands under the
    /// middle of its material and that no text touches the edge of its field. A run in each look gives two lists to compare.</summary>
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
        void Inside(string what, Rect2 box, double x, double w) =>
            Check(box.Position.X > x + 0.5 && box.End.X < x + w - 0.5, $"{what} touches the edge of its field");

        var size = GetViewport().GetVisibleRect().Size;
        Check(At(BoardWindow.PanelX, BoardWindow.PanelY).X >= 0 && At(BoardWindow.ScrollX + BoardWindow.ScrollWidth, 0).X <= size.X
            && At(0, BoardWindow.ButtonY + BoardWindow.ButtonHeight).Y <= size.Y, "a part of the window is beyond the screen");
        // the slots without an item show the ground, which is what the grid is made of
        Rect2? kept = null;
        for (int i = Math.Min(bag.Count, BoardWindow.ShownSlots); i < BoardWindow.ShownSlots; i++)
        {
            var (x, y) = BoardWindow.SlotPlace(i);
            var ground = Ink($"slot {i}", x - 1, y - 1, BoardWindow.SlotSize + 2, BoardWindow.SlotSize + 2, 12);
            var shift = new Rect2(ground.Position - new Vector2((float)x, (float)y), ground.Size);
            kept ??= shift;
            Same($"slot {i}, left", shift.Position.X, kept.Value.Position.X);
            Same($"slot {i}, top", shift.Position.Y, kept.Value.Position.Y);
            Same($"slot {i}, width", shift.Size.X, kept.Value.Size.X, 1 / pixel);
            Same($"slot {i}, height", shift.Size.Y, kept.Value.Size.Y, 1 / pixel);
        }
        var title = Ink("title", 639, 106, 300, 21, 140);
        Inside("title", title, 638, 302);
        Inside("notice", Ink("notice", 620, 128, 340, 20, 70), 619, 342);
        if (limit && picked == 0) return;      // it has no button yet
        var label = Ink("button text", BoardWindow.ButtonX + 12, BoardWindow.ButtonY + 12, BoardWindow.ButtonWidth - 24, BoardWindow.ButtonHeight - 24, 25);
        Same("button text, middle", label.GetCenter().X, BoardWindow.ButtonX + BoardWindow.ButtonWidth / 2.0, 1);
        Inside("button text", label, BoardWindow.ButtonX + 6, BoardWindow.ButtonWidth - 12);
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
