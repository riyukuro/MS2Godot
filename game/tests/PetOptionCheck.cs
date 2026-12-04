using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/pet_option.tscn) of the pet option hide in NpcLayer (CPet::vfunc_53, unit_140b0f4c0_petactor.cpp:289-299,
/// with FUN_140b10150): the flag is read once a second (m_timer1030), hides the root (vfunc_23) and its shadow, and is the options'
/// alone: a hide reason on the pet keeps its own bit.
/// - the options on hide the pet in the first second's check, and not before it is due again;
/// - the options off show it again at the next check;
/// - a hide reason holds the root hidden when the options go off, and shows it when the reason goes with the options off.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class PetOptionCheck : Node3D
{
    const int Owner = 7, PetObj = 100;

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var table = new Ms2.Formats.World.NpcTable(packs);
        var npcs = new NpcLayer(packs, builder, table, this);
        var fails = new System.Collections.Generic.List<string>();
        void Check(bool ok, string what) { if (!ok) fails.Add(what); }
        int npcId = 0;
        foreach (int id in new[] { 61000001, 21000001, 11000001 })
            if (table.Find(id) != null) { npcId = id; break; }
        Check(npcId != 0, "no npc row");
        bool optionsHide = false;
        npcs.PetOptionHides = (o, reasons) => o == Owner && (optionsHide || reasons);
        var pet = new FieldAddPet(PetObj, npcId, npcId, System.Numerics.Vector3.Zero, System.Numerics.Vector3.Zero, 1f, Owner);
        npcs.Add(new NpcAddedEvent(0, pet.AsNpc()) { Pet = pet });
        void Run(float seconds) { for (float t = 0; t < seconds; t += 0.1f) npcs.Process(0.1f); }
        bool Shown() => npcs.RootOf(PetObj)?.Visible ?? false;

        Run(1.2f);
        Check(Shown(), "a pet with the options off was not shown");
        optionsHide = true;
        npcs.Process(0.1f);
        Check(Shown(), "the pet hid before the next once-a-second check");
        Run(1.2f);
        Check(!Shown(), "the options on did not hide the pet");
        optionsHide = false;
        Run(1.2f);
        Check(Shown(), "the options off did not show the pet again");

        npcs.SetHideReason(PetObj, 5, true);
        Check(!Shown(), "a hide reason did not hide the pet");
        optionsHide = true;
        Run(2.2f);
        optionsHide = false;
        Run(2.2f);
        Check(!Shown(), "the options going off showed a pet that still has a hide reason");
        npcs.SetHideReason(PetObj, 5, false);
        Run(2.2f);
        Check(Shown(), "the pet stayed hidden with the reason and the options off");

        GD.Print($"pet option: npc {npcId}, {(fails.Count == 0 ? "ok" : "FAIL " + string.Join("; ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
