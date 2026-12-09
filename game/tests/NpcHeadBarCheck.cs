using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2.Ui.Hud;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/npc_head_bar.tscn) of which bars an npc shows, per row combination (friendly 0, class 1, 3, 4,
/// 6, 7, the hpBar flag, property tag 2), after a hit that takes it below its max:
/// - on the live field (a uihpbar layer): the head bar entity only for a row with hpBar (CNpc::vfunc_80,
///   unit_14108e1e0_npcactorandvibrate.cpp:693-705), shown from the spawn only for hpBar and tag 2 (CNpc::vfunc_12 :601-606),
///   no stand-in quad for any row, and the top target bar's slot from the class (UIUpperHpBar::GetEntity @0x141b4d170, uiupperhpbar.cpp:375-378);
/// - in the replay (no uihpbar layer): the stand-in quad only for a row with hpBar.
/// The field boss Spatoy the Mega-Madron (npc 22000323: class 6, hpBar 0) is one of the rows: the top boss bar alone.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class NpcHeadBarCheck : Node3D
{
    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var table = new NpcTable(packs);
        var effects = EffectTable.For(packs);
        var fails = new List<string>();
        void Check(bool ok, string what) { if (!ok) fails.Add(what); }

        // one hostile row per combination
        var rows = new List<NpcRow>();
        void Pick(string what, System.Func<NpcRow, bool> match)
        {
            var row = table.Rows.Where(r => r.Friendly == 0).OrderBy(r => r.Id).FirstOrDefault(match);
            Check(row != null, $"no row for {what}");
            if (row != null) rows.Add(row);
        }
        foreach (int cls in new[] { 1, 3, 4, 6, 7 })
            foreach (bool hpBar in new[] { true, false })
                Pick($"class {cls} hpBar {hpBar}", r => r.Class == cls && r.HpBar == hpBar && !r.AlwaysDisplayHpBar && !r.HasDamagedHpBarTag);
        Pick("tag 2 with hpBar", r => r.AlwaysDisplayHpBar && r.HpBar);
        Pick("tag 2 without hpBar", r => r.AlwaysDisplayHpBar && !r.HpBar);
        var spatoy = table.Find(22000323);
        Check(spatoy is { Class: 6, HpBar: false }, $"npc 22000323 is not the class 6 row without hpBar: {spatoy?.Class} {spatoy?.HpBar}");
        if (spatoy != null) rows.Add(spatoy);

        FieldAddNpc Added(int obj, NpcRow row)
        {
            var n = new FieldAddNpc { ObjectId = obj, NpcId = row.Id };
            for (int k = 0; k < 3; k++) n.Stats[k].Health = 1000;
            return n;
        }

        // the live field: the uihpbar layer and the top target bar, with the combat layer as RemoteLayer sets them
        var liveField = new Node3D { Name = "Live" };
        AddChild(liveField);
        var bars = new LiveHpBars(packs);
        AddChild(bars);
        var target = new UpperHpBarController();
        var live = new NpcLayer(packs, builder, table, liveField)
        {
            Bars = bars, TargetBar = () => target, Combat = new CombatLayer(packs, builder, effects, liveField),
        };
        // the replay: the combat layer and no uihpbar layer, as ReplayField sets them
        var replayField = new Node3D { Name = "Replay" };
        AddChild(replayField);
        var replay = new NpcLayer(packs, builder, table, replayField) { Combat = new CombatLayer(packs, builder, effects, replayField) };

        int obj = 0;
        foreach (var row in rows)
        {
            ++obj;
            string what = $"npc {row.Id} (class {row.Class}, hpBar {row.HpBar}, tag2 {row.AlwaysDisplayHpBar})";
            live.Add(new NpcAddedEvent(0, Added(obj, row)));
            Check((live.HeadBarActive(obj) ?? false) == (row.HpBar && row.AlwaysDisplayHpBar), $"live {what}: head bar shown at spawn {live.HeadBarActive(obj)}");
            live.SetHp(obj, 600, 1000);
            Check(live.HasHeadBar(obj) == row.HpBar, $"live {what}: head bar entity {live.HasHeadBar(obj)}");
            Check(live.HasStandInBar(obj) == false, $"live {what}: a stand-in bar over the head");
            var a = target.Tracked(obj);
            Check(a is { IsNpc: true, Hp: 600, MaxHp: 1000 }, $"live {what}: the target bar does not follow the hit");
            int slot = row.Class switch { 4 or 6 => 1, 3 or 7 => 2, _ => 3 };
            Check(a != null && NpcHpBarRules.UpperSlot(a.NpcClass, a.Tag5) == slot, $"live {what}: top bar slot {(a == null ? -1 : NpcHpBarRules.UpperSlot(a.NpcClass, a.Tag5))}, client {slot}");

            replay.Add(new NpcAddedEvent(0, Added(obj, row)));
            replay.SetHp(obj, 600, 1000);
            Check(replay.HasHeadBar(obj) == false, $"replay {what}: a uihpbar entity without the layer");
            Check(replay.HasStandInBar(obj) == row.HpBar, $"replay {what}: stand-in bar {replay.HasStandInBar(obj)}");
        }
        GD.Print($"npc head bar: {rows.Count} rows, {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
