using System;
using System.Collections.Generic;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The outdoor plot building panel (UIHouseDemolishDialog, 0x4ea1, <see cref="HouseDemolishDialogController"/>): the game
/// scene's open list loads it hidden on every field entry (uiservice.cpp:736), and the cube map service's tick shows or hides it
/// every 200 ms (OnTick's t250, cubemapinformationservice_3.cpp:4846-4849; FUN_1410ca170, :4996-5023).
/// NotifyChangeGameOptionInput reaches it through <see cref="NotifyGameOptionInput"/>.
/// STILL-OPEN: FUN_1410ca170's tail (:5024-5060): entering or leaving the outer (m_limits1190) or inner (m_limits1138) plot
/// box shows or hides the own plot boundary marks (f288, FUN_1410ccc00(group, show, ms), the Eff_Own_Ground_Mark_01 props
/// of <see cref="CubePlots.RemoveOwner"/>'s doc); not ported.
/// </summary>
public partial class HudScene
{
    HouseDemolishDialogController houseDemolish;
    MovieDialog houseDemolishMovie;
    double houseDemolishScanMs;
    int? houseDemolishField;
    int houseDemolishInner = -1;
    readonly Dictionary<int, (int X, int Y, int Z)> houseDemolishNear = new();
    CubeCellMap houseDemolishCells;
    Action<CubeChange> houseDemolishOnCubes;

    /// <summary>uiservice.cpp:736: the open list's 0x4ea1, loaded hidden; one per field.</summary>
    void OpenHouseDemolishOnEntry()
    {
        var live = Net.LiveSession.Instance;
        if (live == null || !hudModel.HasLocalPlayer) return;
        var cells = player?.Cubes?.Cells;
        // the entry paths share the open list; a new field build (the same field id again) brings new cells
        if (houseDemolishMovie != null && houseDemolishField == live.FieldId && houseDemolishCells == cells) return;
        CloseHouseDemolish();
        houseDemolishField = live.FieldId;
        var tables = hudModel.Tables;
        var c = houseDemolish = new HouseDemolishDialogController
        {
            Indoor = () => live.CurrentFieldIsIndoor,
            BuildingCount = () => HouseDemolishCount(live, tables),
            ActionKeyName = id => hudModel.Keys is { } k ? k.GetKeyName(k.FindKeyByActionAndPriority(id, 0)) ?? "" : "",
        };
        Action<CubeChange> onCubes = ch =>
        {
            int id = ch.Item?.ItemId ?? 0;
            var data = id == 0 ? null : tables.Items.Get(id);
            houseDemolish?.OnBuildingCount(id, data != null && HouseDemolishDialogController.IsBuilding(data.Type, data.Subtype));
        };
        if (cells != null) cells.Changed += onCubes;
        houseDemolishCells = cells;
        houseDemolishOnCubes = onCubes;
        var m = houseDemolishMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        c.Unloaded += () =>
        {
            if (houseDemolishMovie != m) return;
            CloseHouseDemolish();
        };
        uiRoot.AddChild(m);
    }

    /// <summary>NotifySystem.Post(NotifyChangeGameOptionInput(option)) to its one listener, UIHouseDemolishDialog
    /// (OnNotifyChangeGameOptionInput @0x141350770, unit_14134fc90.cpp:270-282: option 9 marks the key line dirty while shown).
    /// Posted by the active input page (FUN_1412532f0, gameoptioninputdefault.cpp:843-848) and for 9..13 by the key setting
    /// select (FUN_1412533f0, :851-855).</summary>
    void NotifyGameOptionInput(int option) => houseDemolish?.OnGameOptionInput(option);

    void CloseHouseDemolish()
    {
        if (houseDemolishCells != null && houseDemolishOnCubes != null) houseDemolishCells.Changed -= houseDemolishOnCubes;
        houseDemolishCells = null;
        houseDemolishOnCubes = null;
        if (houseDemolishMovie == null) return;
        var m = houseDemolishMovie;
        houseDemolishMovie = null;
        houseDemolish = null;
        m.Host.Unload();
        m.QueueFree();
    }

    /// <summary>FUN_1410d27c0(own account, 0): the own plot's buildings (type 6 subtype 4) and its buildingCount; null without
    /// the field or a local pc.</summary>
    (int, int)? HouseDemolishCount(Net.LiveSession live, GameTables tables)
    {
        if (!hudModel.HasLocalPlayer || live.FieldId is not int field || player?.Cubes?.Cells is not { } cells) return null;
        var maps = live.UgcMaps();
        cells.PlaceCount(live.OwnAccountId, live.CubeMap?.MapId ?? field, live.CurrentFieldIsIndoor, g => maps?.GroupOf(field, g),
            g => g.HeightLimit, g => g.BuildingCount,
            id => tables.Items.Get(id) is { } d && HouseDemolishDialogController.IsBuilding(d.Type, d.Subtype), out int n, out int limit);
        return (n, limit);
    }

    /// <summary>
    /// OnTick's t250 (200 ms) FUN_1410ca170: without a local pc or in cube mode 1 nothing; else the groups in the inner box
    /// (UgcBoundaryStartDistance) around the pc, any of them an own plot with cubes (FUN_1410ca900), show the panel outside a
    /// house (FUN_1410c3180 0) and hide it otherwise; then the panel's own vfunc_15.
    /// </summary>
    void TickHouseDemolish(double deltaMs)
    {
        var c = houseDemolish;
        if (c == null || houseDemolishMovie == null) return;
        c.Tick(deltaMs);
        houseDemolishScanMs += deltaMs;
        if (houseDemolishScanMs < 200) return;
        houseDemolishScanMs = 0;
        var live = Net.LiveSession.Instance;
        if (live == null || !hudModel.HasLocalPlayer || live.CubeCraft.Owner is not { IsLocal: true } own) return;
        if (live.CubeCraft.CubeMode == 1) return;
        if (houseDemolishInner < 0)
            houseDemolishInner = World.FieldContents.Constants(assets.Packs).Int("UgcBoundaryStartDistance", 0);
        bool any = false;
        if (player?.Cubes?.Cells is { } cells && live.FieldId is int field)
        {
            houseDemolishNear.Clear();
            cells.NearGroups(own.Point, own.RotZ, houseDemolishInner, 2, houseDemolishNear);
            int block = live.CubeMap?.MapId ?? field;
            foreach (var (group, _) in houseDemolishNear)
                if (cells.OwnsGroupWithCubes(group, block, live.OwnAccountId)) { any = true; break; }
        }
        if (HouseDemolishDialogController.ShowsFor(live.CubeMap?.Owner ?? 0, any)) c.Show();
        else c.Hide();
    }
}
