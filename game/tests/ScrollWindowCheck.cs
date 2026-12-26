using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Quest;
using Ms2.Ui.Accessibility;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Display check (res://tests/scroll_window.tscn; args after `--`: --size WxH, --window-ui=classic|native, --shot-dir DIR, --phone, --text N,
/// --scale N, --steps FILE): the windows scrolls open, of a HudScene without a session; the server's answers are steps. The same steps run
/// in either look, each leaving a shot. Quits with 0 when every step holds.
/// </summary>
public partial class ScrollWindowCheck : Node
{
    public override void _Ready() => WorkWindowDriver.Start(this, new ScrollWindowDriver());
}

public partial class ScrollWindowDriver : WorkWindowDriver
{
    const long First = 5001, Scroll = 4001;
    readonly Dictionary<long, Item> bag = new();
    ScrollDialogController window;
    object stage;
    int sent;

    protected override string What => "scroll window";
    protected override MovieDialog Movie => stage?.GetType().GetField("Movie")!.GetValue(stage) as MovieDialog;
    protected override object Shown => window;
    Ms2Godot.Ui.Native.PhoneScrollCanvas Phone => Movie?.View?.Native as Ms2Godot.Ui.Native.PhoneScrollCanvas;
    protected override PhoneUpgradeWindow Page => Phone?.Window;
    private protected override PhoneSet PageSet => Phone?.Set;

    protected override string[] Steps => OnPhone ?
    [
        "open takeback", "wait 0.8", "measure", "shot takeback0", "tap items items 1", "wait 0.4", "measure", "shot takeback1", "cost rest", "taptwice materials use", "sent 1", "shot takeback2",
    ] :
    [
        "open takeback", "wait 0.6", "label 39", "shot takeback0", "put 0", "wait 0.6", "label 39", "shot takeback1", "cost rest", "icons takeback 1", "press", "sent 1", "shot takeback2",
    ];

    Item Add(long uid, int id, int rarity)
    {
        var item = Item.Create(Tables.Items, id, 1);
        (item.Uid, item.Rarity) = (uid, rarity);
        item.Record = new EquipItem { Id = id, Uid = uid, Rarity = rarity, Options = new ItemOptions() };
        return bag[uid] = item;
    }

    void Sent(IOutPacket p)
    {
        sent++;
        Asked.Add("sent " + p);
    }

    void Show(object c, string method, object held)
    {
        typeof(HudScene).GetMethod(method, Private)!.Invoke(Hud, new[] { c, held });
        window = (ScrollDialogController)c;
    }

    void OpenTakeBack(ItemMergeRevertDialogController.Held held)
    {
        var c = new ItemMergeRevertDialogController
        {
            TakeOver = held, Send = Sent, Find = uid => bag.GetValueOrDefault(uid), BagItems = () => bag.Values,
            Notice = t => Asked.Add($"notice \"{t}\""), DoneNotice = t => Asked.Add($"done \"{t}\""), Text = key => Tables.Common(key) ?? key,
            ItemName = item => ItemTooltip.FormatName(Tables, item), ModelOf = Tables.ItemModels.Get,
        };
        stage = typeof(HudScene).GetField("itemRevertStage", Private)!.GetValue(Hud);
        Show(c, "ShowItemRevert", (Action<ItemMergeRevertDialogController.Held>)OpenTakeBack);
    }

    void FillTakeBack()
    {
        // the data has none of these scrolls: one that has another use takes theirs
        var scroll = Tables.Items.Ids().Select(Tables.Items.Get).FirstOrDefault(d => d?.FunctionName == "ItemMergeRevert" && d.FunctionArgInt(0, 0) != 0);
        GD.Print($"   the data has {(scroll == null ? "no" : "a")} scroll for this");
        int kind = scroll?.FunctionArgInt(0, 0) ?? 1;
        if (scroll == null)
        {
            scroll = Tables.Items.Ids().Select(Tables.Items.Get).First(d => d?.FunctionName == "ItemExtraction");
            scroll.FunctionArgs.Clear();
            scroll.FunctionArgs.Add("1");
        }
        Add(Scroll, scroll.Id, 4);
        int n = 0;
        foreach (int id in Tables.Items.Ids())
        {
            if (n == 24) break;
            if (string.IsNullOrEmpty(Tables.ItemName(id)) || Tables.Items.Get(id) is not { Fusionable: not 0 } d || d.MergeRevertKind(Tables.ItemModels.Get) != kind) continue;
            var item = Add(First + n, id, bag[Scroll].Rarity);
            item.Record.Options.Stat[ItemOptionReader.Merge][4] = 12 + n++;
        }
        GD.Print($"   scroll {scroll.Id} of rarity {bag[Scroll].Rarity} for {n} items");
    }

    async Task Opened(string kind)
    {
        if (window is { IsClosed: false } before) { before.Close(); await Seconds(0.4); }
        sent = 0;
        bag.Clear();
        long bytes;
        Stopwatch watch;
        switch (kind)
        {
            case "takeback":
                FillTakeBack();
                (bytes, watch) = (GC.GetAllocatedBytesForCurrentThread(), Stopwatch.StartNew());
                OpenTakeBack(new(Scroll, 0, 0));
                break;
            default: Check(false, "no window " + kind); return;
        }
        double ms = watch.Elapsed.TotalMilliseconds;
        await Frames(2);
        Check(window.Native == null == Settings.OriginalInventory, $"opened {(window.Native == null ? "as the movie" : "natively")}");
        GD.Print(FormattableString.Invariant($"   opened in {ms:0.0} ms, {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024} KB, {1 + Movie.View.NodeCount()} nodes"));
        await Seconds(0.4);
        var e = (AsDisplayObject)Movie.Host.Entity;
        GD.Print(FormattableString.Invariant($"   stands at {e.x:0.0} {e.y:0.0}, {e.width:0.0} x {e.height:0.0}"));
    }

    /// <summary>What code has made of the movie's clip: its children with their classes and places.</summary>
    static void Tree(AsDisplayObject o, int depth, int most)
    {
        if (o == null) return;
        string text = o is AsTextField f ? $" \"{f.text}\" color {f.textColor:x}" : "";
        GD.Print(FormattableString.Invariant($"   {new string(' ', 2 * depth)}{o.name} <{o.Class?.Name}> {o.x:0.#},{o.y:0.#} {o.width:0.#}x{o.height:0.#} s{o.scaleX:0.###},{o.scaleY:0.###} a{o.alpha:0.##}{(o.visible ? "" : " hidden")}{text}"));
        if (depth < most && o is AsContainer c) for (int i = 0; i < c.numChildren; i++) Tree(c.getChildAt(i) as AsDisplayObject, depth + 1, most);
    }

    /// <summary>The word on the button, seen on the screen: halfway down the button, and with its middle at <paramref name="middle"/>
    /// across (0: anywhere; larger text is free to move). The original movie has a word that fits its field at 39.</summary>
    async Task Label(int middle)
    {
        const double High = 42, Left = 6, Right = 80, Top = 5, Bottom = 37;   // of the button; its price begins right of that
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        var b = window.Plan.Button;
        Vector2I from = (Vector2I)At(b.X + Left, b.Y + Top), to = (Vector2I)At(b.X + Right, b.Y + Bottom);
        float ground = image.GetPixelv(from).Luminance, darkest = 1;
        for (int y = from.Y; y < to.Y; y++)
            for (int x = from.X; x < to.X; x++) darkest = Math.Min(darkest, image.GetPixel(x, y).Luminance);
        int left = to.X, right = from.X, top = to.Y, bottom = from.Y;
        for (int y = from.Y; y < to.Y; y++)
            for (int x = from.X; x < to.X; x++)
                if (image.GetPixel(x, y).Luminance < (ground + darkest) / 2)
                {
                    (left, right) = (Math.Min(left, x), Math.Max(right, x));
                    (top, bottom) = (Math.Min(top, y), Math.Max(bottom, y));
                }
        double across = Left + (Right - Left) * ((left + right + 1) / 2.0 - from.X) / (to.X - from.X);
        double down = Top + (Bottom - Top) * ((top + bottom + 1) / 2.0 - from.Y) / (to.Y - from.Y);
        GD.Print(FormattableString.Invariant($"the word on the button: {across:0.0} across, {down:0.0} down"));
        if (middle > 0 && Settings.TextSize <= TextSizePolicy.DefaultPercent) Check(Math.Abs(across - middle) < 3, FormattableString.Invariant($"the word on the button stands at {across:0.0}, not at {middle}"));
        Check(Math.Abs(down - High / 2) < 3, FormattableString.Invariant($"the word on the button stands at {down:0.0} of {High} down"));
    }

    protected override async Task<bool> Step(string name, string[] a)
    {
        switch (name)
        {
            case "open": await Opened(a[0]); break;
            case "put": window.Pick(First + Int(a, 0, 0)); break;
            case "press": var b = window.Plan.Button; await Click(b.X + b.Width / 2, b.Y + b.Height / 2, Int(a, 0)); break;
            case "over": var o = window.Plan.Button; Move(At(o.X + o.Width / 2, o.Y + o.Height / 2)); break;
            case "slot": var s = window.Plan.Slots[Int(a, 0, 0)].Box; Move(At(s.X + 30, s.Y + 30)); break;
            case "label": await Label(Int(a, 0, 0)); break;
            case "sent": Check(sent == Int(a, 0), $"{sent} requests were sent"); break;
            case "close": window?.Close(); break;
            case "tree": Tree(a.Length > 0 ? (AsDisplayObject)Movie.Host.Child(a[0]) : (AsDisplayObject)Movie.Host.Entity, 0, a.Length > 0 ? 6 : 1); break;
            default: return false;
        }
        return true;
    }
}
