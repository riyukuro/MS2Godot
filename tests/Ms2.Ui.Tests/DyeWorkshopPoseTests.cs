using System;
using System.Collections.Generic;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Dye Workshop pose (StateWaitingSelect 0xe, statewaitingselect.cpp:52-238; UIItemColoringDialog::PlayDyePose
/// @0x1419ae790, uiitemcoloringdialog.cpp:636-664; FUN_1419af750 @0x1419af750, :820-848; PreviewItem @0x1419b02c0, :978-984).
/// </summary>
[DataFixture]
public class DyeWorkshopPoseTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static void LoadTables()
    {
        if (packs != null) return;
        packs = TestData.Packs(DataSets.Dir());
        tables = GameTables.Shared(packs, "en");
    }

    [Test]
    public void EnterSetsState0xEAndSub0x4DAndExitClearsState()
    {
        var st = new WaitingSelectState();
        Assert.That((st.Active, st.Sub), Is.EqualTo((false, 0)));

        var enter = st.Enter();
        Assert.That((st.Active, st.Sub), Is.EqualTo((true, WaitingSelectState.SubIdle)));
        Assert.That((enter.Changed, enter.Sub, enter.AnimName, enter.BattleStance, enter.RestFace),
            Is.EqualTo((true, 0x4d, "Equip_Change_Idle_A", false, true)));
        Assert.That(WaitingSelectState.AllowsWeapons(st.Sub), Is.False);

        st.Exit();
        Assert.That((st.Active, st.Sub), Is.EqualTo((false, 0)));
        Assert.That(st.SetSub(WaitingSelectState.SubCap).Changed, Is.False);
    }

    [Test]
    public void EquipChangeSubsPickMatchingAnimsAndReturnToIdleOnEnd()
    {
        var st = new WaitingSelectState();
        st.Enter();

        var cases = new (int Sub, string Anim)[]
        {
            (WaitingSelectState.SubCap, "Equip_Change_Cap_A"),
            (WaitingSelectState.SubBody, "Equip_Change_Body_A"),
            (WaitingSelectState.SubHead, "Equip_Change_Head_A"),
            (WaitingSelectState.SubHair, "Equip_Change_Hair_A"),
            (WaitingSelectState.SubGlove, "Equip_Change_Glove_A"),
            (WaitingSelectState.SubMantle, "Equip_Change_Mantle_A"),
            (WaitingSelectState.SubShoes, "Equip_Change_Shoes_A"),
        };

        foreach (var (sub, anim) in cases)
        {
            var r = st.SetSub(sub);
            Assert.That((r.Changed, r.Sub, r.AnimName, r.BattleStance), Is.EqualTo((true, sub, anim, false)), $"sub 0x{sub:x}");
            Assert.That(st.SetSub(sub).Changed, Is.False, $"duplicate sub 0x{sub:x} ignored by m_n10 != n");

            var end = st.OnEndOfSequence();
            Assert.That((end.Changed, end.Sub, end.AnimName, end.RestFace),
                Is.EqualTo((true, WaitingSelectState.SubIdle, "Equip_Change_Idle_A", true)), $"end of 0x{sub:x}");
        }

        // Weapon preview 0x55: battle stance on, weapons held, stays on EndOfSequence
        var wep = st.SetSub(WaitingSelectState.SubWeapon);
        Assert.That((wep.Changed, wep.Sub, wep.AnimName, wep.BattleStance), Is.EqualTo((true, 0x55, (string)null, true)));
        Assert.That(WaitingSelectState.AllowsWeapons(st.Sub), Is.True);
        Assert.That(st.OnEndOfSequence().Changed, Is.False);
    }

    [Test]
    public void DyePoseSubMapsClientSubtypesAndType2()
    {
        static ItemData Make(int type, int sub) => new() { Type = type, Subtype = sub };
        Assert.That(WaitingSelectState.DyePoseSub(Make(1, 0xd)), Is.EqualTo(WaitingSelectState.SubCap));
        Assert.That(WaitingSelectState.DyePoseSub(Make(1, 0x10)), Is.EqualTo(WaitingSelectState.SubGlove));
        Assert.That(WaitingSelectState.DyePoseSub(Make(1, 0x12)), Is.EqualTo(WaitingSelectState.SubMantle));
        Assert.That(WaitingSelectState.DyePoseSub(Make(1, 0x11)), Is.EqualTo(WaitingSelectState.SubShoes));
        Assert.That(WaitingSelectState.DyePoseSub(Make(2, 0)), Is.EqualTo(WaitingSelectState.SubBody));
        Assert.That(WaitingSelectState.DyePoseSub(Make(1, 0xe)), Is.EqualTo(0));
        Assert.That(WaitingSelectState.DyePoseSub(null), Is.EqualTo(0));
    }

    sealed class FakeCustomize : IItemColoringCustomize
    {
        public bool HasEditItem => EditItemId != 0;
        public long EditItemUid { get; set; }
        public int EditItemId { get; set; }
        public bool HasChanges => false;
        public bool IsEditItemColorChanged => false;
        public Dictionary<long, int> ByUid = new();
        public void SelectUid(long uid) { EditItemUid = uid; EditItemId = ByUid.GetValueOrDefault(uid); }
        public void RestoreUid(long uid) { }
        public void ApplyPalette(uint palette, uint color) { }
        public void SetColors(int palette, int color) { }
        public void ResetEdit() { }
        public void RestoreAll() { }
        public Ms2.Net.Packets.BeautyColorItem GetModifiedAndSelect(long uid) => null;
        public bool TryGetEditSlotColor(out uint palette, out uint color) { palette = color = 0; return false; }
    }

    static int FindItem(ItemDataTable items, Func<ItemData, bool> pred, params int[] prefixes)
    {
        foreach (int p in prefixes)
        {
            for (int i = 1; i < 400; i++)
            {
                int id = p * 100000 + i;
                var d = items.Get(id);
                if (d != null && pred(d)) return id;
            }
        }
        return 0;
    }

    [Test]
    [GameData]
    public void ColoringControllerDrivesPoseOnPreviewTickApplyAndClose()
    {
        LoadTables();
        int capId = FindItem(tables.Items, d => d.EquipSubtype == 0xd, 113);
        int gloveId = FindItem(tables.Items, d => d.EquipSubtype == 0x10, 116);
        int mantleId = FindItem(tables.Items, d => d.EquipSubtype == 0x12, 118);
        int shoesId = FindItem(tables.Items, d => d.EquipSubtype == 0x11, 117);
        int weaponId = FindItem(tables.Items, d => WornEquipment.IsWeapon(d, tables.ItemModels), 131, 132, 150);
        Assert.That(new[] { capId, gloveId, mantleId, shoesId, weaponId }, Has.All.GreaterThan(0),
            $"items found: cap={capId}, glove={gloveId}, mantle={mantleId}, shoes={shoesId}, weapon={weaponId}");

        var cust = new FakeCustomize
        {
            ByUid = new() { [1] = capId, [2] = gloveId, [3] = mantleId, [4] = shoesId, [5] = weaponId },
        };
        uint now = 10_000;
        var ensured = new List<int>();
        var setSub = new List<int>();
        int finishFx = 0;
        int closed = 0;

        var c = new ItemColoringDialogController
        {
            Customize = cust,
            ClockMs = () => now,
            NextPoseDelayMs = () => 5000,
            EnsurePoseSub = ensured.Add,
            SetPoseSub = setSub.Add,
            PlayDyeAppliedEffect = () => finishFx++,
        };
        c.Closed += () => closed++;
        var model = new UiModel(tables) { HasLocalPlayer = true };
        var movies = TestData.Movies(packs);
        var (rt, p) = movies.Open(c.Movie, r => r.Budget = 20_000_000);
        p.StageW = 1280; p.StageH = 720; p.Translate = k => k.TrimStart('$');
        var host = new UiHost(p, c, model);
        Assert.That(host.Load(), Is.True, string.Join("; ", rt.Errors));

        // 1. Preview weapon -> EnsurePoseSub(0x55)
        c.PreviewItem(5, 0);
        Assert.That(ensured, Is.EqualTo(new[] { WaitingSelectState.SubWeapon }));
        Assert.That(setSub, Is.Empty);

        // 2. Preview cap -> SetPoseSub(0x4d)
        ensured.Clear();
        c.PreviewItem(1, 1);
        Assert.That(setSub, Is.EqualTo(new[] { WaitingSelectState.SubIdle }));
        Assert.That(ensured, Is.Empty);

        // 3. Periodic Tick before delay (5000 ms) does not fire; past delay fires PlayDyePose -> 0x4c (cap)
        now = 15_000;
        c.Tick();
        Assert.That(ensured, Is.Empty);
        now = 15_001;
        c.Tick();
        Assert.That(ensured, Is.EqualTo(new[] { WaitingSelectState.SubCap }));

        // 4. Switch to gloves, mantle, shoes -> matching Equip_Change_* sub anims on PlayDyePose
        ensured.Clear();
        c.PreviewItem(2, 2);
        Assert.That(c.PlayDyePose(), Is.EqualTo(WaitingSelectState.SubGlove));
        c.PreviewItem(3, 3);
        Assert.That(c.PlayDyePose(), Is.EqualTo(WaitingSelectState.SubMantle));
        c.PreviewItem(4, 4);
        Assert.That(c.PlayDyePose(), Is.EqualTo(WaitingSelectState.SubShoes));
        Assert.That(ensured, Is.EqualTo(new[] { WaitingSelectState.SubGlove, WaitingSelectState.SubMantle, WaitingSelectState.SubShoes }));

        // 5. OnDyeApplied -> EnsurePoseSub(0x53) + customizing_Finish effect
        ensured.Clear();
        Assert.That(c.OnDyeApplied(), Is.True);
        Assert.That(ensured, Is.EqualTo(new[] { WaitingSelectState.SubShoes }));
        Assert.That(finishFx, Is.EqualTo(1));

        // 6. Close fires Closed (leaving the pose state via LeaveBeautyScene)
        c.Close();
        Assert.That(closed, Is.EqualTo(1));
    }

    [Test]
    [GameData]
    public void FlowShutdownBeforeSceneLeaveClearsWaitingSelect()
    {
        LoadTables();
        int capId = FindItem(tables.Items, d => d.EquipSubtype == 0xd, 113);
        Assert.That(capId, Is.GreaterThan(0));

        var ws = new WaitingSelectState();
        var scene = new BeautyShopScene
        {
            OnEnterPositionAndCamera = (_, _) => ws.Enter(),
            OnLeavePositionAndCamera = () => ws.Exit(),
        };
        var model = new UiModel(tables) { HasLocalPlayer = true };
        var movies = TestData.Movies(packs);
        var flow = new ItemColoringFlow
        {
            CreateCustomize = () => new FakeCustomize { EditItemUid = 1, EditItemId = capId },
            CreateController = () =>
            {
                var ctrl = new ItemColoringDialogController
                {
                    EnsurePoseSub = sub => { if (!ws.Active) ws.Enter(); ws.SetSub(sub); },
                    SetPoseSub = sub => ws.SetSub(sub),
                };
                var (_, sp) = movies.Open(ctrl.Movie, r => r.Budget = 20_000_000);
                _ = new UiHost(sp, ctrl, model);
                return ctrl;
            },
            Show = c =>
            {
                scene.OnMessage("openDialog", ItemColoringDialogController.UiId);
                scene.Enter();
                c.Closed += () => scene.Leave();
            },
        };

        flow.Open();
        Assert.That((flow.IsOpen, scene.Active, ws.Active, ws.Sub), Is.EqualTo((true, true, true, WaitingSelectState.SubIdle)));

        // Shutdown flow before leaving the scene: Close()->PlayDyePose() runs while the scene is still active,
        // and Closed / scene.Leave() then cleanly exits WaitingSelect.
        flow.Shutdown();
        scene.Leave();
        Assert.That((flow.IsOpen, scene.Active, ws.Active, ws.Sub), Is.EqualTo((false, false, false, 0)));
    }
}
