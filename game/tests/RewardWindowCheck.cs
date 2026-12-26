using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// Display check (res://tests/reward_window.tscn, phone_reward.tscn; args after `--`: --size WxH, --window-ui=classic|native, --shot-dir DIR, --phone, --text N,
/// --scale N, --steps FILE): the windows of the reward boxes, of a HudScene without a session; the server's answers are steps. The same
/// steps run in either look, each leaving a shot. Quits with 0 when every step holds.
/// </summary>
public partial class RewardWindowCheck : Node
{
    public override void _Ready() => WorkWindowDriver.Start(this, new RewardWindowDriver());
}

public partial class RewardWindowDriver : WorkWindowDriver
{
    SelectItemBoxController select;
    ItemMultiOpenBoxController multi;
    ItemPreviewController preview;
    Ms2.Ui.UiController open;
    int sent;
    long ahead;
    bool? own;

    protected override string What => "reward window";
    protected override object Shown => open;
    protected override MovieDialog Movie => Field<MovieDialog>(open == select ? "selectItemBoxMovie" : open == multi ? "itemMultiOpenMovie" : "itemPreviewMovie");
    protected override PhoneWindow Page => Movie?.View?.Native switch { PhoneSelectBoxCanvas c => c.Window, PhoneMultiOpenCanvas c => c.Window, PhonePreviewCanvas c => c.Window, _ => null };
    private protected override PhoneSet PageSet => typeof(HudScene).GetMethod("PhoneEnchantSet", Private)!.Invoke(Hud, null) as PhoneSet;
    object Drawn => open == select ? select.Native : open == multi ? multi.Native : preview.Native;

    protected override string[] Steps =>
    [
        "cost bare", "open select 1", "wait 0.6", "away", "measure", "shot select0", "pick 1", "pick 8", "wait 0.4", "away", "measure", "shot select1", "cost select",
        "windows other", "wait 0.6", "away", "shot selectother", "windows own", "wait 0.6", "picked 1", "take", "wait 0.6", "sent 1",
        "open select 6", "wait 0.6", "away", "measure", "shot six0", "pick 0", "pick 1", "pick 2", "pick 3", "pick 4", "pick 5", "wait 0.4", "away", "measure", "shot six1", "close", "wait 0.6",
        "open multi", "wait 0.4", "away", "measure", "shot multi0", "later 600", "sent 1", "cost multi", "answer 3", "wait 0.2", "measure", "shot multi1",
        "windows other", "wait 0.6", "away", "shot multiother", "windows own", "wait 0.6", "sent 1", "later 200", "sent 2", "stop", "wait 0.6", "later 900", "sent 2",
        "open preview other", "wait 1", "away", "measure", "shot preview0", "skin 1", "pose 1", "wait 0.8", "away", "shot preview1", "turn 120", "near 1", "wait 0.6", "away", "shot preview2", "cost preview",
        "windows other", "wait 1", "away", "shot previewother", "windows own", "wait 1", "away", "shot preview3", "close", "wait 0.4",
        "open preview cube", "wait 1", "away", "measure", "shot previewcube", "open preview pet", "wait 1", "away", "shot previewpet", "close",
        "twenty select 1", "twenty multi", "twenty preview other",
    ];

    void OpenSelect(int picks)
    {
        var item = Tables.Items.Ids().Select(Tables.Items.Get).Where(static d => d?.FunctionName == "SelectItemBox" && d.SelectItemBoxDropBoxId != 0)
            .Select(d => (Data: d, Rewards: SelectItemBoxController.BoxRewards(Tables, d.SelectItemBoxDropBoxId, 1, 0).Count)).First(b => b.Rewards is >= 20 and < 60 || picks == 1 && b.Rewards == 9).Data;
        // no box of the data lets more than one be taken
        if (picks != 1) (item.FunctionArgs[0], item.FunctionArgs[1]) = (picks.ToString(), item.FunctionArgs[1]);
        var box = Item.Create(Tables.Items, item.Id, 1);
        box.Uid = 1;
        typeof(HudScene).GetMethod("OpenSelectItemBox", Private)!.Invoke(Hud, [box]);
        open = select = Field<SelectItemBoxController>("selectItemBox");
        select.OpenContents = (_, indices) => { sent++; Asked.Add("open " + indices); };
    }

    void OpenPreview(string kind)
    {
        int own = Field<Ms2.Ui.UiModel>("hudModel").Player.Gender;
        var data = Tables.Items.Ids().Select(Tables.Items.Get).First(d => d is { DoNotPreview: 0 } && (kind switch
        {
            "cube" => d.IsInstallItem && string.IsNullOrEmpty(d.InstallPreset), "pet" => d.IsPetItem,
            _ => d.IsEquip && d.IsGenderAllowed(1 - own) && !d.IsGenderAllowed(own) && Tables.ItemModels.ForItem(d) is { Palette: not 0 } m && m.DefaultColor(0) == -1,
        }));
        typeof(HudScene).GetMethod("OpenItemPreview", Private)!.Invoke(Hud, [Item.Create(Tables.Items, data.Id, 1), 1]);
        open = preview = Field<ItemPreviewController>("itemPreview");
        // without a session there is no player whose skin could be the last to choose
        if (preview != null) GD.Print($"   item {data.Id}, {preview.SkinColors.Count} skin colours, {preview.Avatar}");
    }

    void OpenMulti()
    {
        var data = Tables.Items.Ids().Select(Tables.Items.Get).First(d => d?.FunctionName == "OpenItemBox" && !string.IsNullOrEmpty(Tables.ItemName(d.Id)));
        var box = Item.Create(Tables.Items, data.Id, 1);
        box.Uid = 2;
        ahead = 0;
        var c = new ItemMultiOpenBoxController(3) { NowMs = () => ahead, FindItemById = id => id == data.Id ? box : null, Send = r => { sent++; Asked.Add("request " + r); } };
        c.State.Open(data.Id, 1, "", 1234);
        MovieDialog Shown() => Field<MovieDialog>("itemMultiOpenMovie");
        void Set(string field, object value) => typeof(HudScene).GetField(field, Private)!.SetValue(Hud, value);
        c.Unloaded += () => { Shown()?.Host.Unload(); Shown()?.QueueFree(); Set("itemMultiOpenMovie", null); };
        Set("itemMultiOpen", open = multi = c);
        var view = (MovieDialog)Call("NewMultiOpenView", c);
        Set("itemMultiOpenMovie", view);
        Field<Control>("uiRoot").AddChild(view);
    }

    protected override async Task<bool> Step(string name, string[] a)
    {
        switch (name)
        {
            case "open":
                if (open is { IsClosed: false } && Movie != null) { open.Close(); await Seconds(0.4); }
                sent = 0;
                var (bytes, watch) = (GC.GetAllocatedBytesForCurrentThread(), Stopwatch.StartNew());
                if (a[0] == "select") OpenSelect(Int(a, 1)); else if (a[0] == "multi") OpenMulti(); else OpenPreview(a[1]);
                double ms = watch.Elapsed.TotalMilliseconds;
                await Frames(2);
                Check(Drawn == null == Settings.OriginalInventory, $"opened {(Drawn == null ? "as the movie" : "natively")}");
                GD.Print(FormattableString.Invariant($"   opened in {ms:0.0} ms, {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024} KB, {1 + Movie.View.NodeCount()} nodes"));
                await Seconds(0.4);
                var e = (AsDisplayObject)Movie.Host.Entity;
                GD.Print(FormattableString.Invariant($"   stands at {e.x:0.0} {e.y:0.0}, {e.width:0.0} x {e.height:0.0}"));
                break;
            case "put": break;
            case "skin" or "pose":
                if (OnPhone) await Tap(((PhoneUpgradeWindow)Page).Materials, name + " " + a[0]);
                else await Click(name == "skin" ? 28 + 40 * Int(a, 0) + 19 : 175 + 42 * Int(a, 0) + 20, 655);
                break;
            case "turn":
                float was = preview.AvatarControl.Angle.Z;
                if (Drawn is Ms2.Ui.Hud.PreviewWindow w) { w.RightDown(200, 300); w.MouseMove(200 + Int(a, 0), 300); w.RightUp(200 + Int(a, 0), 300); }
                else if (OnPhone)
                {
                    var f = ((PhonePreviewWindow)Page).Figure;
                    Page.MouseDown(f.X + 100, f.Y + 200); Page.MouseMove(f.X + 100 + Int(a, 0), f.Y + 200); Page.MouseUp(f.X + 100 + Int(a, 0), f.Y + 200, false);
                }
                else preview.AvatarControl.Face(was - Int(a, 0) * AvatarControl.MoveStep);
                Check(preview.AvatarControl.Angle.Z != was, $"the figure turned from {was:0} to {preview.AvatarControl.Angle.Z:0}");
                break;
            case "near": if (OnPhone) await Tap(((PhoneUpgradeWindow)Page).Materials, "nearer"); else preview.OnCallback("OnAvatarMouseWheel", [Int(a, 0)]); break;
            case "pick": await Pick(Int(a, 0, 0)); break;
            case "point": break;
            case "picked":
                if (select.Native != null) Check(select.Picks.Count == Int(a, 0), $"{select.Picks.Count} are picked");
                break;
            case "take": if (OnPhone) await Tap(((PhoneUpgradeWindow)Page).Materials, "take", 2); else await Click(211, 362, 2); break;
            case "stop": if (OnPhone) await Tap(Page.Popup, "cancel"); else await Click(178, 223, 2); break;
            case "later": ahead += Int(a, 0); if (open == multi) multi.Tick(); break;
            case "answer": multi.OnItemBox(new ItemBoxResult(multi.State.BoxId, Int(a, 0), ItemBoxResult.ResultOpened)); break;
            case "sent": Check(sent == Int(a, 0), $"{sent} requests were sent"); break;
            case "windows":
                bool first = own ??= Settings.OriginalInventory;
                Settings.OriginalInventory = first ^ a[0] == "other";
                Call("ShowNativeParts");
                await Frames(2);
                Check(Drawn == null == Settings.OriginalInventory, "the window is drawn as it is set");
                break;
            case "close": if (open is { IsClosed: false }) open.Close(); break;
            default: return false;
        }
        return true;
    }

    /// <summary>A click or a tap on a reward the window shows without scrolling.</summary>
    async Task Pick(int row)
    {
        if (OnPhone) { await Tap(((PhoneUpgradeWindow)Page).Items, "items " + row); return; }
        await Click(9 + row % 6 * 63 + 20, 48 + row / 6 * 63 + 40);
    }
}
