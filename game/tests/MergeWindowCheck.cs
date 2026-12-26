using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Display check (res://tests/merge_window.tscn; args after `--`: --size WxH, --window-ui=classic|native, --shot-dir DIR, --phone, --text N,
/// --scale N, --steps FILE): the item merge window of a HudScene without a session; the server's answers are steps. The same steps run in
/// either look, each leaving a shot. Quits with 0 when every step holds.
/// </summary>
public partial class MergeWindowCheck : Node
{
    public override void _Ready() => WorkWindowDriver.Start(this, new MergeWindowDriver());
}

public partial class MergeWindowDriver : WorkWindowDriver
{
    const long First = 5001, Crystals = 6001;
    readonly List<Item> bag = new(), crystals = new();
    MessageBoxData box;
    int merges, picks, previews;
    long meso = 9_000_000;
    int have = 500;

    protected override string What => "merge window";
    protected override MovieDialog Movie => Field<MovieDialog>("itemMergeMovie");
    ItemMergeOptionDialogController Window => Field<ItemMergeOptionDialogController>("itemMerge");
    protected override object Shown => Window;
    bool Global => crystals.Count > 0 && crystals[0].Data.Subtype > 2;       // the global game's crystals have kinds of their own

    Ms2Godot.Ui.Native.PhoneMergeCanvas Phone => Movie?.View?.Native as Ms2Godot.Ui.Native.PhoneMergeCanvas;
    protected override PhoneUpgradeWindow Page => Phone?.Window;
    private protected override PhoneSet PageSet => Phone?.Set;

    protected override string[] Steps => OnPhone ?
    [
        "have 5000", "open", "info", "wait 0.8", "measure", "shot empty", "tap items items 8", "materials 6", "wait 1", "measure", "shot picked", "tap materials materials 1", "preview", "wait 1", "measure",
        "shot crystal", "cost rest", "taptwice materials merge", "merges 1", "wait 0.2", "result", "series film 12 12", "wait 3", "away", "measure", "shot result", "cost result", "tap materials merge", "materials 6", "wait 1", "shot again",
        "merges 1", "korean", "tap items items 0", "materials 6", "tap materials materials 0", "preview 2", "wait 1", "tap materials merge", "yes", "merges 2", "choice", "wait 7", "away", "measure", "shot choice",
        "tap items value 1", "wait 0.3", "shot chosen", "taptwice materials merge", "result", "wait 3", "shot kept",
    ] :
    [
        "open", "shot empty", "second 0", "info", "wait 0.8", "second 0", "shot ready", "pick 0", "materials 6", "wait 1", "second 1", "shot picked", "crystal 0", "preview", "wait 1", "shot crystal",
        "cost rest", "icons crystal 10", "merge", "series merge 12 4", "result 0", "series result 30 6", "shot result",
    ];

    void Fill()
    {
        bag.Clear();
        crystals.Clear();
        var stones = Tables.Items.Ids().Where(i => Tables.Items.Get(i) is { Type: 0x13 } d
            && d.Subtype is 1 or 2 or 21 or 22).Take(20).ToArray();
        GD.Print($"   {Tables.Items.Ids().Count()} items, crystal ids " + string.Join(' ', stones));
        Check(stones.Length > 0, "the data has crystals for this window");
        GD.Print($"   global {Global}, {stones.Length} crystals, the first is item {stones.FirstOrDefault()}");
        for (int i = 0; i < stones.Length; i++)
        {
            var item = Item.Create(Tables.Items, stones[i], 1);
            (item.Uid, item.Rarity) = (Crystals + i, Math.Max(1, Tables.Items.Get(stones[i]).Rank));
            item.Record = new EquipItem { Id = stones[i], Uid = item.Uid, Rarity = item.Rarity, Amount = 3 };
            crystals.Add(item);
        }
        var ids = Enumerable.Range(11300002, 4000).Concat(Enumerable.Range(15000002, 600)).Concat(Enumerable.Range(13000002, 600))
            .Where(i => !string.IsNullOrEmpty(Tables.ItemName(i)) && Tables.Items.Get(i) is { Fusionable: not 0 }).Take(30).ToArray();
        Check(ids.Length == 30, $"the data has items for this window ({ids.Length})");
        for (int i = 0; i < ids.Length; i++)
        {
            var item = Item.Create(Tables.Items, ids[i], 1);
            (item.Uid, item.Rarity) = (First + i, 4 + i % 2);
            item.Record = new EquipItem { Id = ids[i], Uid = item.Uid, Rarity = item.Rarity, Options = Global ? ItemOptions.ForGms2() : new ItemOptions() };
            if (i % 5 == 4) SetOption(item, 4, 12 + i);
            bag.Add(item);
        }
    }

    static void SetOption(Item item, int stat, int value)
    {
        item.Record.Options.Stat[ItemOptionReader.Merge].Clear();
        item.Record.Options.Stat[ItemOptionReader.Merge][stat] = value;
    }

    void Open(ItemMergeOptionDialogController.Held held)
    {
        var all = bag.Concat(crystals).ToDictionary(i => i.Uid);
        var c = new ItemMergeOptionDialogController
        {
            TakeOver = held, IsGms2 = Global, Send = Sent, Find = uid => all.GetValueOrDefault(uid), BagItems = () => bag,
            Meso = () => meso, CountById = _ => have, CountByTag = _ => have, Notice = t => Asked.Add($"notice \"{t}\""), MissingBox = t => Asked.Add($"box \"{t}\""),
            Text = key => Tables.Common(key) ?? key, ItemName = id => Tables.ItemName(id) ?? "",
            ShowData = b => { Asked.Add($"box {b.Type} \"{b.Msg}\""); box = b; },
        };
        typeof(HudScene).GetMethod("ShowItemMerge", Private)!.Invoke(Hud, new object[] { c, (Action<ItemMergeOptionDialogController.Held>)Open });
    }

    void Sent(IOutPacket p)
    {
        if (p is ItemMergeRequest m)
        {
            if (m.Mode == 1) picks++;
            if (m.Mode == 2) previews++;
            if (m.Mode == 3) merges++;
        }
        Asked.Add("sent " + p);
        GD.Print($"SENT {Time.GetTicksMsec()} {p}");
    }

    async Task Opened()
    {
        UiSound.Requested = static (key, arg) => GD.Print($"SND {Time.GetTicksMsec()} {key} {arg}");
        if (Window is { IsClosed: false } before) { before.Close(); await Seconds(0.4); }
        (merges, picks, previews) = (0, 0, 0);
        Fill();
        var watch = Stopwatch.StartNew();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        Open(null);
        double ms = watch.Elapsed.TotalMilliseconds;
        await Frames(2);
        Check(Window.Native == null == Settings.OriginalInventory, $"opened {(Window.Native == null ? "as the movie" : "natively")}");
        GD.Print(FormattableString.Invariant($"   opened in {ms:0.0} ms, {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024} KB, {1 + Movie.View.NodeCount()} nodes"));
        await Seconds(0.4);
        var e = (AsDisplayObject)Movie.Host.Entity;
        GD.Print(FormattableString.Invariant($"   stands at {e.x:0.0} {e.y:0.0}, {e.width:0.0} x {e.height:0.0}"));
    }

    MergeOptionProxy Offer(int ingredients)
    {
        var parts = Enumerable.Range(40100001, 3000).Where(i => !string.IsNullOrEmpty(Tables.ItemName(i))).Take(ingredients).Select((id, n) => new MergeIngredient(id, 0, 40 + 1200 * n)).ToArray();
        MergeOptionRange Range(ushort key, int min, int max, bool rate) => !Global ? new(key, min, max) : rate ? new(key, 0, 0, min / 1000f, max / 1000f) : new(key, min, max);
        return new MergeOptionProxy(1_234_567, parts, Array.Empty<int>(),
            [Range(4, 30, 60, false), Range(7, 12, 40, false), Range(10, 10, 20, false), Range(0, 5, 9, false), Range(1, 5, 9, false), Range(14, 5, 9, false), Range(27, 2, 5, false)],
            [Range(26, 8, 24, true), Range(27, 8, 24, true), Range(18, 8, 24, true)]);
    }

    void Answer(ItemMergePacket p) => Window.OnPacket(p with { IsGms2 = Global });

    /// <summary>The global game keeps the new value without asking.</summary>
    protected override bool Ends(string step) => step == "korean" && Global;

    protected override async Task<bool> Step(string name, string[] a)
    {
        switch (name)
        {
            case "open": await Opened(); break;
            case "info": if (!Global) Answer(new ItemMergePacket(0)); break;
            case "pending": Answer(new ItemMergePacket(0) { Sub = 1, ItemId = bag[4].Record.Id, Uid = bag[4].Uid, Normal = 4, Value = 55 }); break;
            case "pick": Window.ClickBagTile(bag[Int(a, 0, 0)].Uid, false); break;
            case "materials": Answer(new ItemMergePacket(Global ? (byte)0 : (byte)1) { Materials = crystals.Take(Int(a, 0)).Select(c => c.Uid).ToArray() }); break;
            case "crystal": Check(Window.ClickBagTile(crystals[Int(a, 0, 0)].Uid, true), "the crystal is listed"); break;
            case "preview": Answer(new ItemMergePacket(Global ? (byte)1 : (byte)2) { Proxy = Offer(Int(a, 0, 3)) }); break;
            case "korean": break;
            case "have": have = Int(a, 0); break;
            case "meso": meso = Int(a, 0); break;
            case "merge": if (OnPhone) await Tap(Page.Materials, "merge"); else await Click(Movie_Merge.X, Movie_Merge.Y); break;
            case "yes": box.Callback(0, box); break;
            case "no": box.Callback(1, box); break;
            case "newopt": if (OnPhone) await Tap(Page.Items, "value 1"); else await Click(313, 580); break;
            case "trace": await Trace(Int(a, 0, 60)); break;
            case "choice": Answer(new ItemMergePacket(4) { Normal = 4, Value = 58 }); break;
            case "result":
                var made = a.Length > 0 ? bag[Int(a, 0)] : bag.Find(i => i.Uid == Window.ItemUid);
                SetOption(made, 4, 57);
                Window.ShowMergeResult(made);
                break;
            case "error": Window.ShowMergeError(Int(a, 0)); break;
            case "second": await SecondList(Int(a, 0) != 0); break;
            case "merges": Check(merges == Int(a, 0), $"{merges} merges were sent"); break;
            case "close": Window?.Close(); break;
            default: return false;
        }
        return true;
    }

    /// <summary>The cells and the bar of the second list are only there while an item is picked: a corner of its last cell and the
    /// bar's track are darker than the ground they are on.</summary>
    async Task SecondList(bool shown)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        foreach (var (what, x, y) in new[] { ("cells", 838.0, 483.0), ("bar", 860.0, 400.0) })
        {
            float light = image.GetPixelv((Vector2I)At(x, y)).Luminance;
            Check(light < 0.32f == shown, FormattableString.Invariant($"the second list's {what} {(shown ? "are drawn" : "stay away")} ({light:0.00})"));
        }
    }

    /// <summary>The frames the movie's clips are at, when one of them changes its place in its story.</summary>
    async Task Trace(int frames)
    {
        var h = Movie.Host;
        string last = "";
        double At(object clip) => clip == null ? -1 : Ms2.Avm2.Rt.ToNumber(h.Get(clip, "currentFrame"));
        double See(object clip) => clip == null ? -1 : Ms2.Avm2.Rt.ToNumber(h.Get(clip, "alpha")) * (Ms2.Avm2.Rt.ToBoolean(h.Get(clip, "visible")) ? 1 : 0);
        for (int i = 0; i < frames; i++)
        {
            await Frames(1);
            var e = h.Entity;
            object C(object of, string n) => of == null ? null : h.Get(of, n) is { } c && !Ms2.Avm2.Rt.IsNullish(c) ? c : null;
            var (mold, slot, ing, prev, bg) = (C(e, "m_mold"), C(e, "m_mergeSlot"), C(e, "m_ingredient"), C(e, "m_optionPreview"), C(e, "m_movie"));
            string now = FormattableString.Invariant($"mold {At(mold)} res {At(C(mold, "fusionResult"))} sel {At(C(mold, "fusionOptionSelect"))} icon {At(C(mold, "iconLayer"))} eff {At(C(mold, "m_eff1"))} | slot {At(slot)}/{See(slot):0.0} m {At(C(slot, "mold"))} | ing {At(ing)}/{See(ing):0.0} prev {At(prev)} bg {At(bg)} notify {At(C(e, "m_notify"))} close {See(C(e, "m_closeMsg")):0} mat {See(C(e, "m_ingredientBag")):0} btn {Ms2.Avm2.Rt.ToString(h.Get(C(e, "m_merge"), "enabled"))} {Ms2.Avm2.Rt.ToString(h.Get(C(e, "m_merge"), "label"))}");
            if (now != last) GD.Print($"TR {Time.GetTicksMsec()} {now}");
            last = now;
        }
    }

    /// <summary>The middle of the window's button.</summary>
    static readonly Vector2 Movie_Merge = new(713, 627);
}
