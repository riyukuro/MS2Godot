using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The whole list of interact rows with an interaction effect or a reactObjectAni, on every data set: entering StateInteraction
/// 0x8a (StateInteraction::vfunc_4 @0x1417d1950, stateinteractdata.cpp:244-275) runs CreateReactionEffect (:488-515, the row's
/// interaction effect at the nearest reactable object while its interaction mask holds, stopped when the state ends), and the
/// start the state sends plays CInteractMeshObject::PlayReactAni (interactobject.cpp:936-937) on the object.
/// </summary>
[DataFixture]
public class InteractReactionSweepTests
{
    [Test]
    [GameData]
    public void EveryInteractionEffectAndReactAniRowPlaysItsOwn()
    {
        using var packs = new PackSet(DataSets.Dir());
        var table = InteractObjectTable.Shared(packs);
        int effects = 0, anis = 0, driven = 0, outOfScope = 0;
        var problems = new List<string>();
        foreach (var row in table.Rows.OrderBy(r => r.Id))
        {
            bool hasEffect = row.EffectInteraction.Length > 0, hasAni = row.ReactObjectAni.Length > 0;
            if (hasEffect) effects++;
            if (hasAni) anis++;
            if (!(hasEffect || hasAni)) continue;
            if (row.Type != InteractObjectMessage.KindMesh || !InteractGateSweepTests.Drivable(row)) { outOfScope++; continue; }
            driven++;

            var host = InteractGateSweepTests.OpenHost(row);
            foreach (var rg in row.MaskInteraction.Ranges) host.Quests[rg.StartQuest] = rg.StartState switch { 1 => QuestMaskTable.QuestStatus.Active, 2 => QuestMaskTable.QuestStatus.Completed, _ => QuestMaskTable.QuestStatus.Rewarded };
            var live = InteractGateSweepTests.Make(row, host, out var o);
            string Name(string what) => $"row {row.Id} {what}";
            var at = o.Position;
            if (!live.Poll(at)) { problems.Add(Name("not picked")); continue; }
            if (!live.Use(at)) { problems.Add(Name("not used")); continue; }
            var up = host.ReactionEffects.Where(e => e.on).ToList();
            bool maskHolds = !row.MaskInteraction.IsSatisfied || QuestMaskTable.Check(row.MaskInteraction, host.QuestStatusOf);
            if (hasEffect && maskHolds && !up.SequenceEqual(new[] { (o.Name, row.EffectInteraction, true) })) problems.Add(Name($"effect '{row.EffectInteraction}' not started at the object"));
            if (!(hasEffect && maskHolds) && up.Count != 0) problems.Add(Name("an effect started"));
            if (hasAni && !host.ReactObjectAnis.SequenceEqual(new[] { (o.Name, row.ReactObjectAni) })) problems.Add(Name($"react ani '{row.ReactObjectAni}' not played"));
            if (!hasAni && host.ReactObjectAnis.Count != 0) problems.Add(Name("a react ani played"));

            live.CancelCast();
            if (up.Count > 0 && host.ReactionEffects.Count(e => !e.on) != 1) problems.Add(Name("effect not stopped by the cast's end"));
        }
        TestContext.Progress.WriteLine($"{DataSets.Var}: {table.Count} interact rows; interaction effect {effects}, reactObjectAni {anis}; " +
            $"{driven} driven, {outOfScope} not driven; {problems.Count} differences");
        Assert.That(driven, Is.GreaterThan(0));
        Assert.That(problems, Is.Empty, string.Join("\n", problems.Take(60)));
    }
}
