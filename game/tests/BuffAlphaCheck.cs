using System.Collections;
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
/// Headless check (res://tests/buff_alpha.tscn, game data) of the buff body alpha on another player through the real remote layer
/// (AdditionalCliList::Update's FUN_140972770, additionalcli_2.cpp:453, :1019-1040):
/// - an effect whose motion alphaBlending is 0 gives the owner hide reason 3 (its body and simple shadow hidden, its bar culled),
///   and its removal shows it again;
/// - a fraction (the dim effects) leaves it shown and sets the list's alpha;
/// - a hiding effect with a fraction alpha leaves the body drawn (no hostile or PvP local player here) but the list is hidden,
///   which is what the name tag reads (LiveNameTags.SetBuffHidden);
/// - a buff alpha change on an npc still in its spawn fade stops the fade (CEffectService::RemoveTracked, :1036);
/// - another player's list feeds the target and duel bars when it has PvP points (FUN_140973680, :1196-1204).
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class BuffAlphaCheck : Node3D
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    readonly System.Collections.Generic.List<string> fails = new();
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    static ushort Lv(uint id) => Levels.GetValueOrDefault(id, (ushort)1);
    static readonly System.Collections.Generic.Dictionary<uint, ushort> Levels = new();
    static BuffPacket Add(int key, uint id) => new(BuffPacket.Add, 5, key, 6, 0, new BuffState(0, uint.MaxValue, id, Lv(id), 1, 1), 0);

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
        uint stealth = Find(l => l.AlphaBlending == 0f, 60051001, 49100029, 60081001, 49288001, 50011031);
        uint dim = Find(l => l.AlphaBlending > 0f && l.AlphaBlending < 1f, 10300081, 49100024, 50001202, 81000121, 100000010);
        uint dimHidden = Find(l => l.AlphaBlending > 0f && l.AlphaBlending < 1f && l.Hide != 0, 49100024, 50001202, 81000121, 10300081, 100000010);
        Check(stealth != 0, "no effect with alphaBlending 0 in the data");
        Check(dim != 0, "no effect with a fractional alphaBlending in the data");

        FieldAddUser User(int id)
        {
            var u = new FieldAddUser { ObjectId = id, User = new UserBlock { Name = "r" + id, CharacterId = 100 + id, Gender = 1 } };
            u.Stats[0].Health = 100; u.Stats[2].Health = 100;   // alive: a pc without health is dead at its spawn
            return u;
        }
        layer.Tracker.Events.Enqueue(new UserAddedEvent(0, User(5), false));
        layer._Process(0);
        var users = (IDictionary)typeof(RemoteLayer).GetField("users", Private).GetValue(layer);
        var r = users[5];
        var pc = (RemotePc)r.GetType().GetField("Pc").GetValue(r);
        var visual = (Node3D)r.GetType().GetField("Visual").GetValue(r);
        var list = layer.BuffsOf(5);
        Check(pc != null && visual != null && list != null, "the player or its list is missing");
        if (pc == null || list == null) { Done(); return; }

        Check(visual.Visible && !pc.HasHideReason(3), "shown before any buff");
        list.Apply(Add(1, stealth));
        layer._Process(0);
        Check(pc.HasHideReason(3) && !visual.Visible && pc.BarCulled, $"alpha 0 (id {stealth}) did not hide the player: reason 3 {pc.HasHideReason(3)}, visible {visual.Visible}");
        Check(list.Alpha == 0f, $"the list's alpha {list.Alpha}");
        list.Remove(1, 6);
        layer._Process(0);
        Check(!pc.HasHideReason(3) && visual.Visible && !pc.BarCulled && list.Alpha == 1f, "the removal did not show the player again");

        list.Apply(Add(2, dim));
        layer._Process(0);
        Check(!pc.HasHideReason(3) && visual.Visible, "a fractional alpha hid the player");
        Check(list.Alpha > 0f && list.Alpha < 1f, $"the list's alpha {list.Alpha} for id {dim}");
        list.Remove(2, 6);
        layer._Process(0);
        Check(list.Alpha == 1f, $"the dim's removal left alpha {list.Alpha}");

        if (dimHidden != 0)
        {
            list.Apply(Add(3, dimHidden));
            layer._Process(0);
            Check(list.IsHidden && !pc.HasHideReason(3) && visual.Visible, "a hiding fractional effect hid a player no hostile local player looks at");
            list.Remove(3, 6);
            layer._Process(0);
        }

        // CEffectService::RemoveTracked (additionalcli_2.cpp:1036): a buff alpha change on an npc still fading in drops its fade
        var npcs = (NpcLayer)typeof(RemoteLayer).GetField("npcs", Private).GetValue(layer);
        var fadeRow = new Ms2.Formats.World.NpcTable(packs).Rows.FirstOrDefault(r => Ms2.Net.Replay.NpcSpawnFade.Fades(r.SpawnAlphaAnimation)
            && r.Kfm != null && r.CollisionShape == "box");
        Check(fadeRow != null, "no npc with a spawn alpha animation");
        if (fadeRow != null)
        {
            layer.Tracker.Events.Enqueue(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = 77, NpcId = fadeRow.Id }));
            layer._Process(0);
            var npcLists = (IDictionary)typeof(RemoteLayer).GetField("npcBuffs", Private).GetValue(layer);
            var npcList = (AdditionalBuffList)npcLists[77];
            Check(npcs.FadeAlpha(77) != null && npcList != null, $"npc {fadeRow.Id}: no spawn fade running or no list");
            if (npcList != null)
            {
                npcList.Apply(Add(5, dim));
                layer._Process(0);
                Check(npcs.FadeAlpha(77) == null, $"npc {fadeRow.Id}: its spawn fade still runs after the buff alpha was set");
                npcList.Remove(5, 6);
            }
        }

        // FUN_140973680 (additionalcli_2.cpp:1196-1204): another player's effects reach the target and duel bars once it has PvP points
        Check(list.UpperBar != null && list.DuelBar != null && list.OwnerPcOnTargetBar?.Invoke() == false,
            "another player's list: no target bar, or on it without PvP points on a plain field");
        layer.SetPvpInfo(5, new PvpInfo(10, 1, 1));
        Check(list.OwnerPcOnTargetBar?.Invoke() == true, "a player with PvP points: its effects are not for the target bar");
        layer.SetPvpInfo(5, new PvpInfo(0, 0, 0));

        long bare = CheckAlloc.Least(() => { for (int i = 0; i < 1000; i++) layer._Process(0); });
        list.Apply(Add(4, dim));
        layer._Process(0);
        long bytes = CheckAlloc.Least(() => { for (int i = 0; i < 1000; i++) layer._Process(0); });
        Check(bytes <= bare, $"1000 frames of a dimmed player allocated {bytes} B, {bare} B without the effect");
        GD.Print($"buff alpha: stealth {stealth}, dim {dim}, hiding dim {dimHidden}; frame bytes {bytes}, without {bare}");
        Done();
    }

    void Done()
    {
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "buff alpha: ok" : $"buff alpha: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
