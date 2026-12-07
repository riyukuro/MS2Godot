using System;
using System.Reflection;
using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Shop;
using Ms2Godot.Net;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/system_shop_fishing_count.tscn): the SmartPush auto-fishing hooks (UISmartPush's
/// CSmartPushManager) and the auto-fishing pane (UISystemShopDialog mode 4) read and write the one auto count and the one
/// bait id of CFishingManager (GetAutoCount / SetAutoCount, GetBaitId / SetBaitId, fishingmanager.cpp:1055-1082), held on
/// LiveSession.Fishing; fishing ended (CloseSystemShopDialog, @0x140cdd030) zeroes it for both. Quits 0 on pass, 1 on fail.
/// </summary>
public partial class SystemShopFishingCountCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new SystemShopFishingCountDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class SystemShopFishingCountDriver : Node
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    LiveSession session;
    HudScene hud;
    int stage, wait, failures;
    readonly ulong startMs = Time.GetTicksMsec();

    void Fail(string msg) { failures++; GD.PrintErr("system shop fishing count: FAIL " + msg); }

    void Finish(string summary)
    {
        typeof(LiveSession).GetProperty("Instance")!.SetValue(null, null);
        session?.QueueFree();
        GD.Print($"system shop fishing count: {(failures == 0 ? "OK" : "FAIL")} {summary} (failures={failures})");
        GetTree().Quit(failures == 0 ? 0 : 1);
        SetProcess(false);
    }

    void Same(string step, int want, SmartPushField push, SystemShopController shop)
    {
        int p = push.GetAutoFishingCount(), s = shop.GetAutoFishingCount(), l = session.Fishing.AutoCount;
        if (p != want || s != want || l != want) Fail($"{step}: want {want}, SmartPush {p}, SystemShop {s}, live {l}");
    }

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 60_000) { Fail("timeout"); Finish("timeout"); return; }
        if (wait > 0) { wait--; return; }
        switch (stage)
        {
            case 0:
                if (GetTree().CurrentScene is not HudScene h) return;
                hud = h;
                session = new LiveSession { Name = "LiveSession" };
                typeof(LiveSession).GetProperty("Instance")!.SetValue(null, session);
                wait = 3;
                stage = 1;
                break;

            case 1:
            {
                var manager = typeof(HudScene).GetField("smartPushManager", Any)?.GetValue(hud) as SmartPushManager;
                var push = typeof(SmartPushManager).GetField("field", Any)?.GetValue(manager) as SmartPushField;
                if (push == null) { Fail("no SmartPush field hooks"); Finish("setup"); return; }
                hud.OpenSystemShopDialog(4);
                var shop = typeof(HudScene).GetField("systemShop", Any)?.GetValue(hud) as SystemShopController;
                if (shop == null) { Fail("OpenSystemShopDialog(4) made no controller"); Finish("setup"); return; }

                push.SetAutoFishingCount(7);                       // a SmartPush auto-fishing buy
                Same("SmartPush set 7", 7, push, shop);
                shop.SetAutoFishingCount(3);                       // the pane's count
                Same("SystemShop set 3", 3, push, shop);
                session.Fishing.AutoCount = 5;                     // the fishing manager's own count
                Same("live set 5", 5, push, shop);

                shop.SetBaitId(20000001);
                if (session.Fishing.BaitId != 20000001 || shop.GetBaitId() != 20000001)
                    Fail($"bait: live {session.Fishing.BaitId}, SystemShop {shop.GetBaitId()}");

                hud.CloseSystemShopDialog();                      // fishing ended
                Same("fishing ended", 0, push, shop);
                Finish($"count={session.Fishing.AutoCount} bait={session.Fishing.BaitId}");
                break;
            }
        }
    }
}
