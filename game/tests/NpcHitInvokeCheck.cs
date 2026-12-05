using System.Collections.Generic;
using System.Reflection;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/npc_hit_invoke.tscn, game data for the layer only) of the buffs' invoke effects a damage record plays on an
/// npc's list through the remote layer's gate (RemoteLayer.PlayHitInvokeEffects): a cast's hit (CNpc::vfunc_33) and a
/// splash's (CNpc::vfunc_35, the PlayInvokeEffectsByEvent(1) call at 0x141098aa1) play the hit event's invoke effect when the
/// attack does not disable it, a dot tick (vfunc_34) the tick event's. Quits with 0 when all hold, else 1.
/// </summary>
public partial class NpcHitInvokeCheck : Node3D
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    readonly List<string> fails = new();
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    sealed class Recorder : IBuffMotionEffects
    {
        public readonly List<string> Inserted = new();
        public int Keep(string effect, int ownerId, int casterId) => 0;
        public void Insert(string effect, int ownerId, int casterId) => Inserted.Add(effect);
        public void Stop(int id) { }
        public bool OwnerShown(int ownerId) => true;
    }

    static readonly AdditionalLevelData HitLevel = new() { Level = 1, InvokeEffect = "hit.xml", InvokeEvent = 1 };
    static readonly AdditionalLevelData TickLevel = new() { Level = 1, InvokeEffect = "tick.xml", InvokeEvent = 0 };

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var field = new FieldStub(packs);
        AddChild(field);
        var layer = new RemoteLayer(field, new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs), 1);
        var npcBuffs = (Dictionary<int, AdditionalBuffList>)typeof(RemoteLayer).GetField("npcBuffs", Private).GetValue(layer);
        var play = typeof(RemoteLayer).GetMethod("PlayHitInvokeEffects", Private);
        var fx = new Recorder();
        var list = new AdditionalBuffList((id, _) => id == 2 ? TickLevel : HitLevel) { Effects = fx };
        list.Apply(new BuffPacket(BuffPacket.Add, 77, 1, 9, 0, new BuffState(0, uint.MaxValue, 1, 1, 1, 1), 0));
        list.Apply(new BuffPacket(BuffPacket.Add, 77, 2, 9, 0, new BuffState(0, uint.MaxValue, 2, 1, 1, 1), 0));
        npcBuffs[77] = list;

        string Played(int mode, SkillAttackDamage attack)
        {
            fx.Inserted.Clear();
            play.Invoke(layer, new object[] { 77, mode, attack });
            return string.Join(",", fx.Inserted);
        }
        var plain = new SkillAttackDamage();
        var off = new SkillAttackDamage();
        typeof(SkillAttackDamage).GetProperty(nameof(SkillAttackDamage.InvokeEffectDisable)).SetValue(off, 1);
        Check(Played(1, plain) == "hit.xml", $"a cast's hit on an npc played '{Played(1, plain)}', not the hit event's invoke effect");
        Check(Played(5, plain) == "hit.xml", $"a splash's hit (mode 5) on an npc played '{Played(5, plain)}' (CNpc::vfunc_35 plays event 1)");
        Check(Played(6, plain) == "hit.xml", $"a splash's hit (mode 6) on an npc played '{Played(6, plain)}' (CNpc::vfunc_35 plays event 1)");
        Check(Played(5, off) == "", $"a splash whose attack has invokeEffectDisable played '{Played(5, off)}'");
        Check(Played(5, null) == "", $"a splash whose attack is not found played '{Played(5, null)}'");
        Check(Played(3, null) == "tick.xml", $"a dot tick on an npc played '{Played(3, null)}', not the tick event's invoke effect");
        Done();
    }

    void Done()
    {
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "npc hit invoke: ok" : $"npc hit invoke: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
