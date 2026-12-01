using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2.Ui.Skills;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/buff_mount.tscn, game data) of the battle mount suspension of an effect on another player through the
/// real remote layer (AdditionalCli::Update, additionalcli_1.cpp:269-296; PCBase::IsBattleRiding, pcbase.cpp:3182-3187):
/// - on a battle mount the effect without allowBattleRidingState is suspended (m_bSuspended), one that allows it is not; the scale
///   walk tests only m_bEnabled, so the suspended effect's scale holds;
/// - on a mount of another type nothing is suspended;
/// - dismounting lifts the suspension;
/// - the body keeps the buff's scale on the seat and after the dismount.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class BuffMountCheck : Node3D
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    readonly System.Collections.Generic.List<string> fails = new();
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    static readonly System.Collections.Generic.Dictionary<uint, ushort> Levels = new();
    static BuffPacket Add(int key, uint id) => new(BuffPacket.Add, 5, key, 6, 0, new BuffState(0, uint.MaxValue, id, Levels.GetValueOrDefault(id, (ushort)1), 1, 1), 0);

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var field = new FieldStub(packs);
        AddChild(field);
        var layer = new RemoteLayer(field, builder, 1);
        var table = Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage).Additional;
        uint Find(System.Func<AdditionalLevelData, bool> want, params uint[] ids) =>
            ids.FirstOrDefault(i =>
            {
                for (ushort lv = 1; lv <= 6; lv++)
                    if (table.GetLevel(i, lv) is { } l && want(l)) { Levels[i] = lv; return true; }
                return false;
            });
        uint scaled = Find(l => l.Scale > 0f && !l.AllowBattleRidingState, 10300175, 19900032, 120020047, 40361111);
        uint allowed = Find(l => l.AllowBattleRidingState, 49283001);
        Check(scaled != 0, "no effect with a scale that is dropped on a battle mount");
        Check(allowed != 0, "no effect that allows the battle mount");

        Mount battle = null, other = null;
        foreach (var e in packs.List("Xml").Where(e => e.StartsWith("riding/", System.StringComparison.OrdinalIgnoreCase)).Order(System.StringComparer.Ordinal))
        {
            if (!int.TryParse(Path.GetFileNameWithoutExtension(e), out int id)) continue;
            Mount m;
            try { m = Mount.Load(packs, builder, id); } catch (System.Exception) { continue; }
            bool isBattle = m.Data.Type == Ms2.Ui.RideOff.TypeBattle;
            if (isBattle && battle == null) battle = m; else if (!isBattle && other == null) other = m; else m.Visual.Free();
            if (battle != null && other != null) break;
        }
        Check(battle != null && other != null, "the data has no battle mount and a normal mount");
        if (scaled == 0 || allowed == 0 || battle == null || other == null) { Done(); return; }
        int battleId = battle.Data.Id, otherId = other.Data.Id;
        battle.Visual.Free(); other.Visual.Free();

        var u = new FieldAddUser { ObjectId = 5, User = new UserBlock { Name = "r5", CharacterId = 105, Gender = 1 } };
        u.Stats[0].Health = 100; u.Stats[2].Health = 100;
        layer.Tracker.Events.Enqueue(new UserAddedEvent(0, u, false));
        layer._Process(0);
        var users = (IDictionary)typeof(RemoteLayer).GetField("users", Private).GetValue(layer);
        var r = users[5];
        var pc = (RemotePc)r.GetType().GetField("Pc").GetValue(r);
        var visual = (Node3D)r.GetType().GetField("Visual").GetValue(r);
        var list = layer.BuffsOf(5);
        Check(pc != null && list != null, "the player or its list is missing");
        if (pc == null || list == null) { Done(); return; }
        float target = 1f + table.GetLevel(scaled, Levels[scaled]).Scale;

        list.Apply(Add(1, scaled));
        list.Apply(Add(2, allowed));
        layer._Process(0.016f);
        Check(pc.ScaleA8 == target, $"on foot the scale target {pc.ScaleA8}, expected {target}");
        // the body's own scale: RideeInterpolator sets the rider's translation and rotation only (rideeinterpolator.cpp:94-95)
        void Settle() { for (int i = 0; i < 40; i++) layer._Process(0.05f); }
        Settle();
        Check(Mathf.IsEqualApprox(visual.Scale.X, target), $"on foot the body's scale {visual.Scale.X}, expected {target}");

        layer.OnRide(new ResponseRide(0, 5, new RideOnAction(0, otherId, 5005, false, 0, 0, 0, 0), null, 0, 0, 0, 0, false));
        layer._Process(0.016f);
        Check(pc.Ridee != null, "the normal mount was not made");
        Check(pc.ScaleA8 == target, $"on a normal mount the scale target {pc.ScaleA8}, expected {target}");
        Check(list.Find(1)?.Suspended == false, "the effect was suspended on a normal mount");
        Settle();
        Check(Mathf.IsEqualApprox(visual.Scale.X, target), $"on the seat the body's scale {visual.Scale.X}, expected {target}");
        layer.OnRide(new ResponseRide(1, 5, null, new RideOffAction(0, 0), 0, 0, 0, 0, false));
        layer._Process(0.016f);

        layer.OnRide(new ResponseRide(0, 5, new RideOnAction(0, battleId, 5006, false, 0, 0, 0, 0), null, 0, 0, 0, 0, false));
        layer._Process(0.016f);
        Check(pc.Ridee != null, "the battle mount was not made");
        Check(list.Find(1)?.Suspended == true, "the effect without allowBattleRidingState was not suspended on the battle mount");
        Check(list.Find(2)?.Suspended == false, "the effect with allowBattleRidingState was suspended on the battle mount");
        Check(pc.ScaleA8 == target, $"on the battle mount the scale target {pc.ScaleA8}, expected {target} (GetScaleMultiplier tests only the enabled flag, so a suspended effect still scales)");

        layer.OnRide(new ResponseRide(1, 5, null, new RideOffAction(0, 0), 0, 0, 0, 0, false));
        layer._Process(0.016f);
        Check(list.Find(1)?.Suspended == false, "the effect stayed suspended after the dismount");
        Check(pc.ScaleA8 == target, $"after the dismount the scale target {pc.ScaleA8}, expected {target}");
        Settle();
        Check(Mathf.IsEqualApprox(visual.Scale.X, target), $"after the dismount the body's scale {visual.Scale.X}, expected {target}");
        GD.Print($"buff mount: scale id {scaled} -> {target}, kept id {allowed}, battle mount {battleId}, normal mount {otherId}");
        Done();
    }

    void Done()
    {
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "buff mount: ok" : $"buff mount: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
