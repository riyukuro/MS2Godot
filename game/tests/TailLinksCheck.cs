using System.Collections.Generic;
using Godot;
using Ms2.Audio;
using Ms2.Formats.Pack;
using Ms2.Ui.Skills;
using Ms2Godot.Net;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/tail_links.tscn, game data) that tail links spawn their NIF visuals via <see cref="PcTails"/>
/// and <see cref="EffectAttach"/> (CTailEffectObject::FUN_140acee90 @0x140acee90, taileffectobject.cpp:165-225;
/// CNifEffect::AttachToModelNode @0x14154bdd0, nifeffectparam.cpp:1079-1113):
/// - every row in Table/tailEffect.xml with an effectPath spawns at least one EffectInstance on its bare TailLink node and
///   increments RegionSkills.Spawned;
/// - a remote PC (CasterOtherPc) and viewer far from world origin (-900, -900, 3001 in client space; >3000 from origin)
///   with EffectSkipTable active spawns its tail EffectInstance without being culled at (0, 0, 0).
/// Quits 0 when all hold, else 1.
/// </summary>
public partial class TailLinksCheck : Node3D
{
    readonly List<string> fails = new();
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    public override void _Ready() => Run();

    static int CountEffectInstances(Node n)
    {
        if (n == null || !IsInstanceValid(n)) return 0;
        int count = n is EffectInstance ? 1 : 0;
        for (int i = 0; i < n.GetChildCount(); i++) count += CountEffectInstances(n.GetChild(i));
        return count;
    }

    void Run()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var builder = new ModelBuilder(spec, packs);
        var skills = new RegionSkills(packs, builder);
        AddChild(skills);

        var table = TailEffectTable.Load(packs);
        Check(table.Count > 0, "Table/tailEffect.xml loaded 0 rows");

        // 1. Whole-list check: every tailEffect.xml row with an effectPath spawns EffectInstances > 0 per link
        int checkedRows = 0;
        foreach (var row in table.All)
        {
            if (string.IsNullOrEmpty(row.EffectPath)) continue;
            checkedRows++;
            int spawnedBefore = skills.Spawned;
            var tails = new PcTails(skills, SoundMusicEffectState.CasterMyPc, table);
            tails.Set.Add((uint)(10000 + row.Id), row.Id, 1);
            tails.Set.Update(new TailOwner(1, new System.Numerics.Vector3(100, 200, 0), 0f, 1f));
            var linkNode = tails.LinkNode(1);
            int fxCount = CountEffectInstances(linkNode);
            Check(linkNode != null && fxCount > 0, $"row {row.Id} ({row.EffectPath}): linkNode EffectInstances={fxCount}");
            Check(skills.Spawned > spawnedBefore, $"row {row.Id} ({row.EffectPath}): skills.Spawned did not increase ({spawnedBefore} -> {skills.Spawned})");
            tails.Set.Clear();
        }
        Check(checkedRows >= 2, $"checked too few tailEffect rows ({checkedRows})");
        GD.Print($"tail links: swept {checkedRows} rows from Table/tailEffect.xml");

        // 2. Remote PC far from world origin: viewer and remote PC both at client (-900, -900, 3001) (Godot (-900, 3001, 900)),
        // distance ~3260 from (0, 0, 0) > viewDistance 1500..3000 in effectOption.xml. Link must be placed before SpawnOn.
        var farClient = new System.Numerics.Vector3(-900f, -900f, 3001f);
        skills.ViewerOf = () => farClient;
        int outBefore = skills.PartsOutOfView;
        int remoteRow = table.Find(1001) != null ? 1001 : 101;
        var remoteTails = new PcTails(skills, SoundMusicEffectState.CasterOtherPc, table);
        remoteTails.Set.Add(10300262, remoteRow, 2);
        remoteTails.Set.Update(new TailOwner(42, farClient, 0f, 1f));
        for (int linkId = 1; linkId <= 2; linkId++)
        {
            var ln = remoteTails.LinkNode(linkId);
            int fxCount = CountEffectInstances(ln);
            Check(ln != null && fxCount > 0, $"remote far link {linkId} (row {remoteRow}): EffectInstances={fxCount}, PartsOutOfView={skills.PartsOutOfView - outBefore}");
        }
        Check(skills.PartsOutOfView == outBefore, $"remote far tail culled: PartsOutOfView +{skills.PartsOutOfView - outBefore}");
        remoteTails.Set.Clear();

        Done();
    }

    void Done()
    {
        foreach (var f in fails) GD.PrintErr("tail links: " + f);
        GD.Print(fails.Count == 0 ? "tail links: PASS" : $"tail links: FAIL ({fails.Count})");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
