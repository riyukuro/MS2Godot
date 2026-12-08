using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2Godot.Movement;
using Ms2Godot.Net;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/dye_workshop_pose.tscn) of the own PC's StateWaitingSelect (state 0xe,
/// PlayerWaitingSelect.cs; statewaitingselect.cpp:52-238; uiitemcoloringdialog.cpp:636-664, 820-848, 978-984):
/// <list type="bullet">
/// <item>entering state 0xe sets MoveState.WaitingSelect (0xe), sub 0x4d (Equip_Change_Idle_A), adds state flag 0x10,
/// blocks move input, and emits state 0xe in sync records;</item>
/// <item>each Equip_Change_* sub-state (0x4c, 0x4e, 0x4f, 0x50, 0x51, 0x52, 0x53) plays its matching clip and returns
/// to 0x4d (Equip_Change_Idle_A) on EndOfSequence;</item>
/// <item>sub 0x55 enables battle stance and weapon holding (StateAllowsWeapons);</item>
/// <item>normal/forced leave (LeaveWaitingSelect), field reset (ResetMotion), and death (EnterDead) all leave state 0xe
/// and clear state flag 0x10, and a dead PC cannot enter state 0xe.</item>
/// </list>
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when all checks pass, else 1.
/// </summary>
public partial class DyeWorkshopPoseCheck : Node3D
{
    readonly NxController.FaceGrids faceGrids = new();
    readonly List<string> fails = new();
    readonly List<StateSync> sent = new();
    PackSet packsRef;
    Player pc;
    MethodInfo step;
    int frames;
    const float Dt = 1f / 60f;

    sealed class FakeColoringCustomize : IItemColoringCustomize
    {
        public bool HasEditItem => EditItemId != 0;
        public long EditItemUid { get; set; }
        public int EditItemId { get; set; }
        public bool HasChanges => false;
        public bool IsEditItemColorChanged => false;
        public void SelectUid(long uid) => EditItemUid = uid;
        public void RestoreUid(long uid) { }
        public void ApplyPalette(uint palette, uint color) { }
        public void SetColors(int palette, int color) { }
        public void ResetEdit() { }
        public void RestoreAll() { }
        public BeautyColorItem GetModifiedAndSelect(long uid) => null;
        public bool TryGetEditSlotColor(out uint palette, out uint color) { palette = color = 0; return false; }
    }

    static int FindEquipSubtypeItem(ItemDataTable items, int equipSubtype, int prefix)
    {
        for (int i = 1; i < 400; i++)
        {
            int id = prefix * 100000 + i;
            if (items.Get(id) is { } d && d.EquipSubtype == equipSubtype) return id;
        }
        return 0;
    }

    void RunBeautyTeardownAndDisconnectChecks(PackSet packs)
    {
        const BindingFlags Priv = BindingFlags.Instance | BindingFlags.NonPublic;
        var tables = new GameTables(packs, "en");
        var model = new UiModel(tables) { HasLocalPlayer = true };
        var movies = new MovieSource(n => packs.FindByFileName("Resource/Gfx", n + ".gfx") is { } e ? packs.Read("Resource/Gfx", e) : null);
        int capId = FindEquipSubtypeItem(tables.Items, 0xd, 113);
        int shoesId = FindEquipSubtypeItem(tables.Items, 0x11, 117);
        Expect(capId > 0 && shoesId > 0, $"missing cap/shoes item in data: cap={capId}, shoes={shoesId}");

        var live = new LiveSession();
        var instProp = typeof(LiveSession).GetProperty("Instance", BindingFlags.Static | BindingFlags.Public);
        var prevLive = instProp!.GetValue(null);
        instProp.SetValue(null, live);
        var hud = new HudScene();
        try
        {
            typeof(HudScene).GetField("player", Priv)!.SetValue(hud, pc);
            var beautyScene = (BeautyShopScene)typeof(HudScene).GetField("beautyScene", Priv)!.GetValue(hud)!;
            var coloringFlow = (ItemColoringFlow)typeof(HudScene).GetField("itemColoringFlow", Priv)!.GetValue(hud)!;
            var watchBeauty = typeof(HudScene).GetMethod("WatchBeauty", Priv)!;
            var unwatchField = typeof(HudScene).GetField("unwatchBeauty", Priv)!;

            void SetupWatch(int editItemId)
            {
                watchBeauty.Invoke(hud, null);
                beautyScene.OnEnterPositionAndCamera = (_, _) => pc.EnterWaitingSelect();
                beautyScene.OnLeavePositionAndCamera = () => pc.LeaveWaitingSelect();
                coloringFlow.CreateCustomize = () => new FakeColoringCustomize { EditItemUid = 1, EditItemId = editItemId };
                coloringFlow.CreateController = () =>
                {
                    var ctrl = new ItemColoringDialogController
                    {
                        EnsurePoseSub = sub => pc.EnsureWaitingSelectAndSub(sub),
                        SetPoseSub = sub => pc.SetWaitingSelectSub(sub),
                    };
                    var (_, sp) = movies.Open(ctrl.Movie, r => r.Budget = 20_000_000);
                    _ = new UiHost(sp, ctrl, model);
                    return ctrl;
                };
                coloringFlow.Show = c =>
                {
                    MovieLayerHost.Layers.EnterSubScene(SubSceneId.BeautyShop);
                    beautyScene.OnMessage("openDialog", ItemColoringDialogController.UiId);
                    beautyScene.Enter();
                    c.Closed += () =>
                    {
                        MovieLayerHost.Layers.LeaveSubScene(SubSceneId.BeautyShop);
                        beautyScene.Leave();
                    };
                };
                coloringFlow.Open();
                coloringFlow.OnPacket(new BeautyColoringPacket(1)
                {
                    Kind = 3,
                    Shop = new BeautyShopData(7, 5, 0, false, 0, 0, false, new BeautyPayment(0, 0, 5000, ""), new BeautyPayment(0, 0, 700, "")),
                });
            }

            // 8a. unwatchBeauty teardown order: Shutdown() must run before beautyScene.Leave() so Close()->PlayDyePose() cannot leave WaitingSelect/flag 0x10 stuck
            SetupWatch(capId);
            Expect(coloringFlow.IsOpen && beautyScene.Active && pc.State == Player.MoveState.WaitingSelect,
                $"8a open failed: flow={coloringFlow.IsOpen} scene={beautyScene.Active} state={pc.State}");
            var unwatch = (Action)unwatchField.GetValue(hud);
            Expect(unwatch != null, "8a unwatchBeauty was null");
            unwatch?.Invoke();
            Expect(!coloringFlow.IsOpen && !beautyScene.Active,
                $"8a after unwatchBeauty: flow={coloringFlow.IsOpen} scene={beautyScene.Active}");
            Expect(pc.State == Player.MoveState.Idle && (pc.StateFlags & WaitingSelectState.StateFlag) == 0 && pc.CanAct && !pc.WaitingSelect.Active,
                $"8a unwatchBeauty left player stuck in WaitingSelect: state={pc.State} sub=0x{pc.MoveSubStateId:x} flags=0x{pc.StateFlags:x} canAct={pc.CanAct} active={pc.WaitingSelect.Active}");
            if (pc.State != Player.MoveState.Idle) pc.LeaveWaitingSelect();

            // 8b. GameLinkLost (clean disconnect): closes beauty flows and leaves state 0xe + flag 0x10
            SetupWatch(shoesId);
            Expect(coloringFlow.IsOpen && beautyScene.Active && pc.State == Player.MoveState.WaitingSelect,
                $"8b open failed: flow={coloringFlow.IsOpen} scene={beautyScene.Active} state={pc.State}");
            var linkLost = (Action)typeof(LiveSession).GetField("GameLinkLost", Priv)!.GetValue(live);
            linkLost?.Invoke();
            Expect(!coloringFlow.IsOpen && !beautyScene.Active,
                $"8b GameLinkLost did not close beauty flow/scene: flow={coloringFlow.IsOpen} scene={beautyScene.Active}");
            Expect(pc.State == Player.MoveState.Idle && (pc.StateFlags & WaitingSelectState.StateFlag) == 0 && pc.CanAct && !pc.WaitingSelect.Active,
                $"8b GameLinkLost left player in WaitingSelect: state={pc.State} sub=0x{pc.MoveSubStateId:x} flags=0x{pc.StateFlags:x} canAct={pc.CanAct} active={pc.WaitingSelect.Active}");
            ((Action)unwatchField.GetValue(hud))?.Invoke();
        }
        finally
        {
            MovieLayerHost.Layers.LeaveSubScene(SubSceneId.BeautyShop);
            instProp.SetValue(null, prevLive);
            hud.Free();
            live.Free();
        }
    }

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        packsRef = packs;
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        builder.TextureArchives = new[] { Ms2Godot.Net.EquipApplier.ItemArchive, ModelBuilder.ModelArchive, ModelBuilder.TextureArchive };
        var sb = new StaticBody3D { Position = new Vector3(0, -50, 0) };
        sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(4000, 100, 4000) } });
        AddChild(sb);
        var (visual, anim, md, bodyDir) = Ms2Godot.Look.PlayerLook.Build(builder, packs);
        pc = Player.Create(visual, anim, faceGrids);
        pc.Weapons = Ms2Godot.Net.EquipApplier.RigOf(visual);
        pc.Anims = ActionAnims.Load(packs, builder, md, anim, bodyDir);
        AddChild(pc);
        pc.SetProcess(false);
        pc.SetPhysicsProcess(false);
        pc.ScriptDriven = true;
        pc.Live = true;
        pc.BoundsMin = new Vector3(-2000, -2000, -1000);
        pc.BoundsMax = new Vector3(2000, 2000, 1000);
        pc.StateSyncOut += list => { foreach (var (r, _) in list) sent.Add(r); };
        pc.GlobalPosition = new Vector3(0, 5, 0);
        step = typeof(Player).GetMethod("Step", BindingFlags.Instance | BindingFlags.NonPublic);
    }

    void Steps(int n)
    {
        for (int i = 0; i < n; i++)
        {
            step.Invoke(pc, new object[] { (double)Dt });
            pc.Anim.Advance(Dt);
        }
    }

    void Expect(bool ok, string what) { if (!ok) fails.Add(what); }

    public override void _Process(double delta)
    {
        if (++frames != 5) return;
        try { RunAll(); }
        catch (Exception e) { fails.Add($"{e.InnerException ?? e}"); }
        SetProcess(false);
        GD.Print($"dye workshop pose: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void RunAll()
    {
        Steps(30);
        sent.Clear();
        var at = pc.GlobalPosition;

        // 1. Enter state 0xe (open Dye Workshop / Beauty Shop)
        Expect(pc.EnterWaitingSelect(), "enter state 0xe returned false");
        Expect(pc.State == Player.MoveState.WaitingSelect, $"state={pc.State}, want WaitingSelect");
        Expect(pc.MoveStateId == WaitingSelectState.StateId, $"stateId=0x{pc.MoveStateId:x}, want 0xe");
        Expect(pc.MoveSubStateId == WaitingSelectState.SubIdle, $"sub=0x{pc.MoveSubStateId:x}, want 0x4d");
        Expect((pc.StateFlags & WaitingSelectState.StateFlag) != 0, $"state flags=0x{pc.StateFlags:x}, want 0x10 bit set");
        Expect(!pc.CanAct, "CanAct should be false while flag 0x10 is held");
        Expect(pc.CurrentAnim.Equals("equip_change_idle_a", StringComparison.OrdinalIgnoreCase),
            $"enter anim={pc.CurrentAnim}, want equip_change_idle_a");

        // Move input must not move the player while in state 0xe; sync carries state 0xe
        pc.Input2 = new Vector2(0, 1);
        Steps(30);
        pc.Input2 = Vector2.Zero;
        Expect(pc.GlobalPosition.DistanceTo(at) < 0.01f, $"moved in state 0xe: {at} -> {pc.GlobalPosition}");
        Expect(sent.Exists(r => r.State == WaitingSelectState.StateId && r.SubState == WaitingSelectState.SubIdle),
            $"no sync record with state 0xe sub 0x4d (saw {sent.Count} records)");

        // 2. Test every Equip_Change_* sub anim + EndOfSequence return to 0x4d
        var subs = new (int Sub, string Anim)[]
        {
            (WaitingSelectState.SubCap, "equip_change_cap_a"),
            (WaitingSelectState.SubBody, "equip_change_body_a"),
            (WaitingSelectState.SubHead, "equip_change_head_a"),
            (WaitingSelectState.SubHair, "equip_change_hair_a"),
            (WaitingSelectState.SubGlove, "equip_change_glove_a"),
            (WaitingSelectState.SubMantle, "equip_change_mantle_a"),
            (WaitingSelectState.SubShoes, "equip_change_shoes_a"),
        };
        foreach (var (sub, wantAnim) in subs)
        {
            Expect(pc.SetWaitingSelectSub(sub), $"SetWaitingSelectSub(0x{sub:x}) returned false");
            Expect(pc.MoveSubStateId == sub, $"sub=0x{pc.MoveSubStateId:x}, want 0x{sub:x}");
            Expect(pc.CurrentAnim.Equals(wantAnim, StringComparison.OrdinalIgnoreCase),
                $"sub 0x{sub:x} anim={pc.CurrentAnim}, want {wantAnim}");
            Expect(!pc.SetWaitingSelectSub(sub), $"duplicate sub 0x{sub:x} should be ignored");

            // Advance until clip finishes and EndOfSequence returns to 0x4d
            int guard = 0;
            while (pc.MoveSubStateId == sub && guard < 600) { Steps(1); guard++; }
            Expect(pc.MoveSubStateId == WaitingSelectState.SubIdle,
                $"sub 0x{sub:x} did not return to 0x4d on EndOfSequence after {guard} frames (still 0x{pc.MoveSubStateId:x})");
            Expect(pc.CurrentAnim.Equals("equip_change_idle_a", StringComparison.OrdinalIgnoreCase),
                $"after 0x{sub:x} end: anim={pc.CurrentAnim}, want equip_change_idle_a");
        }

        // 3. Weapon preview sub 0x55: battle stance on, weapons held
        Expect(pc.SetWaitingSelectSub(WaitingSelectState.SubWeapon), "SetWaitingSelectSub(0x55) returned false");
        Expect(pc.MoveSubStateId == WaitingSelectState.SubWeapon, $"sub=0x{pc.MoveSubStateId:x}, want 0x55");
        Expect(pc.InBattle && pc.StateAllowsWeapons, $"0x55 battle={pc.InBattle} allowsWeapons={pc.StateAllowsWeapons}");

        // 4. Normal / forced close -> back to Idle, flag 0x10 cleared, battle stance cleared
        pc.LeaveWaitingSelect();
        Expect(pc.State == Player.MoveState.Idle, $"after LeaveWaitingSelect: state={pc.State}");
        Expect((pc.StateFlags & WaitingSelectState.StateFlag) == 0, $"after LeaveWaitingSelect: flags=0x{pc.StateFlags:x}");
        Expect(pc.CanAct && !pc.InBattle && !pc.WaitingSelect.Active,
            $"after LeaveWaitingSelect: canAct={pc.CanAct} battle={pc.InBattle} active={pc.WaitingSelect.Active}");

        // 5. Field change / teleport (ResetMotion) leaves state 0xe cleanly
        Expect(pc.EnterWaitingSelect(), "re-enter for ResetMotion failed");
        pc.ResetMotion();
        Expect(pc.State == Player.MoveState.Idle && (pc.StateFlags & WaitingSelectState.StateFlag) == 0 && !pc.WaitingSelect.Active,
            $"after ResetMotion: state={pc.State} flags=0x{pc.StateFlags:x} active={pc.WaitingSelect.Active}");

        // 6. Death leaves state 0xe cleanly, clears flag 0x10, and dead PC cannot enter state 0xe
        Expect(pc.EnterWaitingSelect(), "re-enter for death failed");
        pc.DeadFlag = true;
        pc.EnterDead(false, 1);
        Expect(pc.State == Player.MoveState.Dead && (pc.StateFlags & WaitingSelectState.StateFlag) == 0 && !pc.WaitingSelect.Active,
            $"after EnterDead: state={pc.State} flags=0x{pc.StateFlags:x} active={pc.WaitingSelect.Active}");
        Expect(!pc.EnterWaitingSelect(), "dead PC entered state 0xe");
        pc.LeaveWaitingSelect();   // must not overwrite Dead with Idle
        Expect(pc.State == Player.MoveState.Dead, $"LeaveWaitingSelect overwrote Dead with {pc.State}");
        pc.DeadFlag = false;
        pc.LeaveDeath();
        Expect(pc.State == Player.MoveState.Idle, $"after LeaveDeath: state={pc.State}");

        // 7. MoveByPortal while BeautyShop sub-scene (0x620001f) is active re-enters state 0xe (scenestategame.cpp:5789-5794)
        Ui.MovieLayerHost.Layers.EnterSubScene(Ms2.Ui.SubSceneId.BeautyShop);
        try
        {
            Expect(pc.EnterWaitingSelect(), "re-enter for beauty portal failed");
            pc.ServerMoveByPortal(new Vector3(150f, 150f, 0f), 315f, true);
            Steps(2);
            Expect(pc.State == Player.MoveState.WaitingSelect && pc.WaitingSelect.Active && pc.MoveSubStateId == WaitingSelectState.SubIdle,
                $"beauty MoveByPortal left state 0xe: state={pc.State} active={pc.WaitingSelect.Active} sub=0x{pc.MoveSubStateId:x}");
            Expect(pc.CurrentAnim.Equals("equip_change_idle_a", StringComparison.OrdinalIgnoreCase),
                $"beauty MoveByPortal anim={pc.CurrentAnim}, want equip_change_idle_a");
        }
        finally
        {
            Ui.MovieLayerHost.Layers.LeaveSubScene(Ms2.Ui.SubSceneId.BeautyShop);
        }
        pc.LeaveWaitingSelect();

        // 8. HudScene.Beauty teardown order (unwatchBeauty) and clean disconnect (GameLinkLost)
        RunBeautyTeardownAndDisconnectChecks(packsRef);

        GD.Print("dye workshop pose: enter/all 7 Equip_Change_* subs + EndOfSequence/weapon 0x55/leave/reset/death/beauty-portal/teardown+disconnect all ok");
    }
}
