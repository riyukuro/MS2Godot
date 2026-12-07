using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/observer_review.tscn) of HUD-level PvP observer, StateObserver camera, HideAndSeek
/// SwapField guard, and live CContentShutdown hooks on res://ui/hud.tscn. Quits with 0 when all hold, else 1.
/// </summary>
public partial class ObserverReviewCheck : Node
{
    public override void _Ready()
    {
        FieldContents.ShowInputGuide = false;
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new ObserverReviewDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class ObserverReviewDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<string> fails = new();
    HudScene hud;
    int wait;

    static object Get(object o, string name) => o?.GetType().GetField(name, Private)?.GetValue(o);
    static MethodInfo Method(object o, string name) => o?.GetType().GetMethod(name, Private);
    void Expect(bool ok, string what) { if (!ok) { fails.Add(what); GD.Print("observer review: FAIL " + what); } }

    public override void _Process(double delta)
    {
        if (hud == null)
        {
            hud = GetTree().CurrentScene as HudScene;
            return;
        }
        if (!Field.LoadComplete || ++wait < 15) return;
        SetProcess(false);
        try
        {
            CheckObserverPendingLocalCamera();
            CheckObserverReviveFromDead();
            CheckHideAndSeekSwapFieldGuard();
            CheckDamageTextObserverReset();
        }
        catch (Exception e)
        {
            fails.Add(e.ToString());
        }
        GD.Print($"observer review: {(fails.Count == 0 ? "ok" : "FAIL")}, {fails.Count} failures");
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void CheckObserverPendingLocalCamera()
    {
        var f = Get(hud, "field") as Field ?? GetTree().GetFirstNodeInGroup(Field.Group) as Field;
        Expect(f?.TriggerCamera != null, "Field.TriggerCamera missing");
        if (f?.TriggerCamera is not { } cam) return;

        // Add synthetic LocalCameraSetup id=100 (Operate=2, trigger-operated, camera.cpp:1152)
        cam.Setups.Add(new Ms2.Ui.LocalCameraSetup
        {
            Operate = 2,
            LocalCameraId = Ms2.Ui.Hud.StateObserverController.PendingCameraId,
            TargetDistance = 600f,
            InterpolationTime = 0f,
            Setting = new Ms2.Ui.LocalCameraSetting(34f, 250f, 18000f,
                new System.Numerics.Vector3(0, 0, 500), new System.Numerics.Vector3(0, 0, 0)),
        });
        f.ObjectPose = id => id == 4242 ? (new System.Numerics.Vector3(100, 200, 50), 90f) : null;
        Method(hud, "WireStateObserverCallbacks")?.Invoke(hud, null);

        var obs = hud.StateObserver;
        var savedLookup = obs.FindLivePcObjectId;
        obs.FindLivePcObjectId = charId => charId == 55 ? 4242 : 0;
        obs.Enter(55);
        obs.PendingCameraTargetId = 55;
        obs.Tick(ownerBodyVisible: false);

        Expect(cam.ModeType == TriggerCamera.LocalTarget && cam.NpcTargetId == 4242,
            $"StateObserver pending camera did not enter TriggerCamera.EnterLocal(100, 4242, true): ModeType={cam.ModeType}, NpcTargetId={cam.NpcTargetId}");

        obs.ForceLeave();
        obs.FindLivePcObjectId = savedLookup;
        Expect(cam.ModeType == TriggerCamera.Target && cam.NpcTargetId == 0,
            $"StateObserver exit did not clear TriggerCamera local camera: ModeType={cam.ModeType}, NpcTargetId={cam.NpcTargetId}");
    }

    void CheckObserverReviveFromDead()
    {
        var pc = Get(hud, "player") as Player ?? GetTree().GetFirstNodeInGroup(Player.Group) as Player;
        Expect(pc != null, "Player missing on HudScene");
        if (pc == null) return;
        var shadow = pc.GetNodeOrNull<BlobShadow>(FieldShadows.ShadowNode);
        if (shadow == null)
        {
            BlobShadow.Load(Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir));
            shadow = BlobShadow.Add(pc, 50f, 1f);
        }
        Expect(shadow != null, "BlobShadow missing on Player");
        if (shadow == null) return;

        Method(hud, "WireStateObserverCallbacks")?.Invoke(hud, null);
        Method(hud, "BindObserverPlayer")?.Invoke(hud, null);
        var obs = hud.StateObserver;

        // Packet order 1: Inbound.Revival before PlayerStat -> DeadFlag stays true across 0x3f -> 0x18 (OnPlayerObserverExited)
        pc.DeadFlag = true;
        pc.EnterDead(false, 1);
        pc.EnterObserver(55);
        obs.Enter(55);
        Expect(obs.Active && !pc.BodyVisible && !shadow.Enabled && pc.HidesNameTag,
            $"dead observer entry mismatch: active={obs.Active}, body={pc.BodyVisible}, shadow={shadow.Enabled}, hideTag={pc.HidesNameTag}");

        pc.EnterRevival();
        Expect(!obs.Active && pc.State == Player.MoveState.Revival && pc.BodyVisible && shadow.Enabled && pc.ShadowShown && !pc.HidesNameTag,
            $"HudScene 0x3f -> 0x18 revive with DeadFlag true clobbered visibility: active={obs.Active}, state={pc.State}, body={pc.BodyVisible}, shadowEn={shadow.Enabled}, shadowVis={pc.ShadowShown}, hideTag={pc.HidesNameTag}");

        var enter = Method(pc, "Enter");
        Expect(enter != null, "Player.Enter missing");
        if (enter == null) return;

        pc.DeadFlag = false;
        enter.Invoke(pc, new object[] { Player.MoveState.Idle });
        Expect(pc.State == Player.MoveState.Idle && pc.BodyVisible && shadow.Enabled && pc.ShadowShown && !pc.HidesNameTag,
            $"HudScene post-revive Idle (Revival-before-Stat) visibility mismatch: state={pc.State}, body={pc.BodyVisible}, shadowEn={shadow.Enabled}, shadowVis={pc.ShadowShown}, hideTag={pc.HidesNameTag}");

        // Packet order 2: PlayerStat cleared DeadFlag before Inbound.Revival -> 0x3f -> 0x18
        pc.DeadFlag = true;
        pc.EnterDead(false, 1);
        pc.EnterObserver(55);
        obs.Enter(55);
        pc.DeadFlag = false;
        pc.EnterRevival();
        Expect(!obs.Active && pc.BodyVisible && shadow.Enabled && pc.ShadowShown && !pc.HidesNameTag,
            $"HudScene 0x3f -> 0x18 revive with DeadFlag false mismatch: active={obs.Active}, state={pc.State}, body={pc.BodyVisible}, shadowEn={shadow.Enabled}, shadowVis={pc.ShadowShown}, hideTag={pc.HidesNameTag}");
        enter.Invoke(pc, new object[] { Player.MoveState.Idle });
        Expect(pc.State == Player.MoveState.Idle && pc.BodyVisible && shadow.Enabled && pc.ShadowShown && !pc.HidesNameTag,
            $"HudScene post-revive Idle (Stat-before-Revival) visibility mismatch: state={pc.State}, body={pc.BodyVisible}, shadowEn={shadow.Enabled}, shadowVis={pc.ShadowShown}, hideTag={pc.HidesNameTag}");
    }

    void CheckHideAndSeekSwapFieldGuard()
    {
        var info = Get(hud, "playerInfo") as Ms2.Ui.Hud.MainPlayerInfoController;
        var model = Get(hud, "hudModel") as Ms2.Ui.UiModel;
        Expect(info != null && model != null, "playerInfo or hudModel missing on HudScene");
        if (info == null || model == null) return;

        // Mounted with useRidingUI (not in HideAndSeek): SwapField must NOT clear SlotMode
        model.Player.Riding = true;
        model.Player.Ridee = new Ms2.Ui.RideeRow(99910090, 0, true, true, false, false, false);
        model.Notify(Ms2.Ui.StatusEvent.Riding);
        Expect(info.SlotMode == 1, $"riding useRidingUI did not set SlotMode=1 (got {info.SlotMode})");

        hud.SwapField();
        Expect(info.SlotMode == 1,
            $"SwapField clobbered mounted useRidingUI SlotMode: expected 1, got {info.SlotMode}");

        // Dismount, then enter HideAndSeek seeker mode (type 2): SwapField MUST restore SlotMode=0
        model.Player.Riding = false;
        model.Player.Ridee = null;
        model.Notify(Ms2.Ui.StatusEvent.Riding);
        Expect(info.SlotMode == 0, $"dismount did not restore SlotMode=0 (got {info.SlotMode})");

        Method(hud, "OnHideAndSeekLifeBar")?.Invoke(hud, new object[] { new Ms2.Net.Packets.HideAndSeekLifeBar(1, 2, 1, 5, 5) });
        Expect(info.SlotMode == 1, $"HideAndSeek seeker did not set SlotMode=1 (got {info.SlotMode})");

        hud.SwapField();
        Expect(info.SlotMode == 0,
            $"SwapField did not restore HideAndSeek SlotMode=0 after mode 2: got {info.SlotMode}");
    }
    void CheckDamageTextObserverReset()
    {
        var dmg = Get(hud, "damageText") as DamageText;
        Expect(dmg != null, "damageText missing on HudScene");
        if (dmg == null) return;

        // SwapField must reset Observer and ObservedId (UIPvPObserverDialog::vfunc_67, uipvpobserverdialog.cpp:108-115)
        dmg.SetObserver(true);
        dmg.SetObservedId(777);
        hud.SwapField();
        Expect(!dmg.Observer && dmg.ObservedId == 0,
            $"SwapField leaked DamageText observer state: Observer={dmg.Observer}, ObservedId={dmg.ObservedId}");

        // HUD teardown (PvpObserverUnwatch) must also reset Observer and ObservedId
        dmg.SetObserver(true);
        dmg.SetObservedId(888);
        Method(hud, "PvpObserverUnwatch")?.Invoke(hud, null);
        Expect(!dmg.Observer && dmg.ObservedId == 0,
            $"PvpObserverUnwatch leaked DamageText observer state: Observer={dmg.Observer}, ObservedId={dmg.ObservedId}");
    }
}
