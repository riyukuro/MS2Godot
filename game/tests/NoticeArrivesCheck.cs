using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/notice_arrives.tscn, game data) of what comes over the field in a frame nobody can foresee: the talk at the
/// side, a reward, the banner of an alliance, a message box. While the field is at rest nothing is read ahead for them. When one comes the
/// main thread reads no atlas and waits for none; the notice is drawn a few frames later and its own frames start only then. Some time
/// after the talk and the reward are gone their canvases, and so their pictures, are gone too, and the next one comes the same way.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class NoticeArrivesCheck : Node
{
    public override void _Ready()
    {
        Settings.OriginalInventory = false;
        Settings.OriginalRewardToasts = false;
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new NoticeArrivesDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

/// <summary>The check's driver, at the tree root so it outlives the scene change to the HUD.</summary>
public partial class NoticeArrivesDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const int LongestMs = 2000;
    int failures;
    HudScene hud;
    UiAssets assets;

    static object Get(object o, string name)
    {
        for (var t = o?.GetType(); t != null; t = t.BaseType)
        {
            if (t.GetField(name, Private | BindingFlags.DeclaredOnly) is { } f) return f.GetValue(o);
            if (t.GetProperty(name, Private | BindingFlags.DeclaredOnly) is { } p) return p.GetValue(o);
        }
        return null;
    }

    void Is(bool ok, string what)
    {
        if (ok) return;
        failures++;
        GD.Print("notice arrives: FAIL " + what);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    async Task<bool> Until(Func<bool> so, int ms)
    {
        for (ulong from = Time.GetTicksMsec(); !so(); await Frames(1)) if (Time.GetTicksMsec() - from > (ulong)ms) return false;
        return true;
    }

    /// <summary>A notice's pictures, once a worker laid them out.</summary>
    static NativeWindowArt Art(object holder, string art, string started) =>
        Get(holder, art) as NativeWindowArt ?? (Get(holder, started) is Task<NativeWindowArt> { IsCompletedSuccessfully: true } t ? t.Result : null);

    static long Held(NativeWindowArt art) => (Get(art, "reads") as UiAssets.AtlasReads)?.Snapshot().HeldBytes ?? 0;

    static NativeWindowCanvas Canvas<T>(Node root) where T : NativeWindowCanvas => root.FindChildren("*", "", true, false).OfType<T>().FirstOrDefault(static c => !c.IsQueuedForDeletion());

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { Is(false, $"{e.InnerException ?? e}"); }
        GD.Print(failures == 0 ? "notice arrives: ok" : $"notice arrives: {failures} FAILED");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    async Task Run()
    {
        Is(await Until(() => GetTree().CurrentScene is HudScene && Field.LoadComplete, 240_000), "no field");
        hud = (HudScene)GetTree().CurrentScene;
        assets = (UiAssets)Get(hud, "assets");
        var side = (SidePopupTalkController)Get(hud, "sidePopup");
        var reward = (RewardNotifyController)hud.GetType().GetMethod("EnsureRewardNotify", Private).Invoke(hud, null);
        var tables = ((Ms2.Ui.UiModel)Get(hud, "hudModel")).Tables;
        NativeWindowArt SideArt() => Art(hud, "sidePopupArt", "sidePopupArtStarted");
        NativeWindowArt RewardArt() => Art(hud, "rewardNotifyArt", "rewardNotifyArtStarted");
        NativeWindowArt FameArt() => Art(Get(hud, "fameNotifyArt"), "art", "started");
        NativeWindowArt BoxArt() => Art(MessageBoxLayer.Instance, "art", "artStarted");
        Is(await Until(() => SideArt() != null && RewardArt() != null && FameArt() != null && BoxArt() != null, 60_000), "the pictures were not laid out");
        // the readers' queue stands
        (long last, int same) = (-1, 0);
        for (int i = 0; i < 3000 && same < 120; i++)
        {
            await Frames(1);
            long now = assets.ReadAheadBytes;
            same = now == last ? same + 1 : 0;
            last = now;
        }
        GD.Print($"notice arrives: at rest {last} bytes read ahead: side talk {Held(SideArt())}, reward {Held(RewardArt())}, banner {Held(FameArt())}, message box {Held(BoxArt())}");
        foreach (var (name, art) in new[] { ("side talk", SideArt()), ("reward", RewardArt()), ("banner", FameArt()), ("message box", BoxArt()) })
            Is(Held(art) == 0, $"{name}: {Held(art)} bytes read ahead wait while the field is at rest");

        void Talk() => side.ShowPopup(new SidePopupTalkParam(0, "", SidePopupTalkController.FieldWarIcon, 1500, "", "", "The gates are open, hurry!"));
        void Reward() => reward.ShowAchieve("Trophy", "", 1);
        await Comes<SidePopupCanvas>("side talk", Talk, () => side.Native?.Any == true);
        await Comes<RewardNotifyCanvas>("reward", Reward, () => reward.Native?.Shown != null);

        var fame = hud.FameNotify;
        var book = new FameBook();
        foreach (int a in tables.Fame.AllianceIds) book.Apply(new UserEnvMessage.FameByAlliance(false, new Dictionary<ushort, int> { [(ushort)a] = tables.Fame.GetGradePoint(a, tables.Fame.GetMaxGrade(a)) * 3 / 5 }));
        hud.GetType().GetField("offlineFame", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, book);
        fame.QuestAlliance = static id => (int)id;
        await Comes<FameNotifyCanvas>("banner", () => fame.QueueOpening(tables.Fame.AllianceIds.First()), () => fame.Native != null);
        await Comes<MessageBoxCanvas>("message box", static () => MessageBoxQueue.Show(MessageBoxQueue.Create(1, "Leave the party?", null, "tag")), static () => MessageBoxLayer.NativeWindow?.Current != null);
        MessageBoxQueue.Clear(1);

        // gone for a while: what they drew with goes too, and the next one comes as the first did
        Is(await Until(() => side.Native?.Any != true && reward.Native?.Shown == null, 60_000), "the talk or the reward stays");
        Is(await Until(() => Canvas<SidePopupCanvas>(hud) == null, 20_000), "the talk's canvas stays when nothing shows");
        Is(await Until(() => Canvas<RewardNotifyCanvas>(hud) == null, 20_000), "the reward's canvas stays when nothing shows");
        Is(Held(SideArt()) == 0 && Held(RewardArt()) == 0, $"what the talk ({Held(SideArt())}) or the reward ({Held(RewardArt())}) read stays");
        assets.LetGoRecent();
        await Comes<SidePopupCanvas>("next side talk", Talk, () => side.Native?.Any == true);
        await Comes<RewardNotifyCanvas>("next reward", Reward, () => reward.Native?.Shown != null);
    }

    async Task Comes<T>(string name, Action comes, Func<bool> shows) where T : NativeWindowCanvas
    {
        var (reads, waits) = (UiAssets.AtlasMainReads, UiAssets.AtlasWaits);
        double longest = 0;
        int frames = 0;
        ulong from = Time.GetTicksMsec();
        comes();
        NativeWindowCanvas canvas = null;
        long at = System.Diagnostics.Stopwatch.GetTimestamp();
        for (; Time.GetTicksMsec() - from < LongestMs; frames++)
        {
            await Frames(1);
            longest = Math.Max(longest, System.Diagnostics.Stopwatch.GetElapsedTime(at).TotalMilliseconds);
            at = System.Diagnostics.Stopwatch.GetTimestamp();
            canvas = Canvas<T>(GetTree().Root);
            if (canvas != null && canvas.IsVisibleInTree() && Get(canvas, "Filled") is true && canvas.Modulate.A > 0) break;
        }
        ulong took = Time.GetTicksMsec() - from;
        Is(canvas != null && took < LongestMs, $"{name}: not drawn after {took} ms");
        Is(shows(), $"{name}: over before it was seen");
        await Frames(30);       // what it shows in its next frames
        (reads, waits) = (UiAssets.AtlasMainReads - reads, UiAssets.AtlasWaits - waits);
        GD.Print($"notice arrives: {name}: drawn after {frames + 1} frames ({took} ms, the longest {longest:0.0} ms), {reads} atlases read by the main thread, {waits} waited for");
        Is(reads == 0 && waits == 0, $"{name}: the main thread read {reads} atlases and waited for {waits} (last {UiAssets.AtlasMainLast})");
    }
}
