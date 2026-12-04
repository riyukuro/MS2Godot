using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The whole list of interact rows that carry a quest mask (use mask, or a state mask under the effect) or a state effect, on
/// every data set: what the client does with them (CInteractObject::vfunc_4 @0x1413fd740, interactobject.cpp:391-419, whose
/// FUN_1413fdfc0 checks the row's use mask; UpdateStateEffect @0x1413fe500, :627-634, whose GetStateQuestMask gives the
/// normal mask for state 0 and the reactable mask for state 1, and ShowStateEffect plays vfunc_13's effect: the row's normal or
/// reactable effect). The row's interaction mask and interaction effect are read only by StateInteraction::CreateReactionEffect
/// (@0x1417d22f0, stateinteractdata.cpp:488-515; InteractReactionSweepTests), and the success effect plays from vfunc_12 on a
/// finished use.
/// </summary>
[DataFixture]
public class InteractQuestMaskSweepTests
{
    static FieldEntity Entity(int rowId)
    {
        var raw = new XEntity { Id = "obj", ModelName = "MS2InteractObject", Name = "obj" };
        raw.Props["interactID"] = rowId.ToString();
        raw.Props["Position"] = "0, 0, 0";
        raw.Props["Rotation"] = "0, 0, 0";
        var flat = new FlatModel { Name = "MS2InteractMesh" };
        flat.Mixins.Add("MS2InteractObject");
        return new FieldEntity { Raw = raw, Flat = flat };
    }

    /// <summary>The standing a mask range's start quest needs to be inside its stretch, by the range's mode.</summary>
    static QuestMaskTable.QuestStatus Standing(int mode) => mode switch
    {
        1 => QuestMaskTable.QuestStatus.Active,
        2 => QuestMaskTable.QuestStatus.Completed,
        _ => QuestMaskTable.QuestStatus.Rewarded,
    };

    static bool Drivable(QuestMaskTable.Mask m) => m.Enable != 0 && m.Ranges.All(r => r.StartState is >= 1 and <= 3);

    static IEnumerable<QuestMaskTable.Mask> StateMasks(InteractObjectRow r) => new[] { r.MaskUse, r.MaskReactable };

    /// <summary>Every row with a use mask or a reactable effect, as a state-1 object: with none of the mask quests at their
    /// standing it cannot be used and shows no state effect; with them it can be used and shows the row's reactable effect (a
    /// gathering object none); the effect files the rows name are counted.</summary>
    [Test]
    [GameData]
    public void EveryMaskedOrEffectInteractRowFollowsItsQuestMasks()
    {
        using var packs = new PackSet(DataSets.Dir());
        var table = InteractObjectTable.Shared(packs);
        var effects = new EffectTable(packs);
        int rows = 0, useMask = 0, reactMask = 0, normalMask = 0, interactionMask = 0, reactEffect = 0, normalEffect = 0, successEffect = 0,
            interactionEffect = 0, outOfScope = 0, blocked = 0, shown = 0, unresolved = 0;
        var problems = new List<string>();
        var missing = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in table.Rows.OrderBy(r => r.Id))
        {
            bool masked = row.MaskUse.IsSatisfied || row.MaskReactable.IsSatisfied;
            if (row.MaskUse.IsSatisfied) useMask++;
            if (row.MaskReactable.IsSatisfied) reactMask++;
            if (row.MaskNormal.IsSatisfied) normalMask++;
            if (row.MaskInteraction.IsSatisfied) interactionMask++;
            if (row.EffectReactable.Length > 0) reactEffect++;
            if (row.EffectNormal.Length > 0) normalEffect++;
            if (row.EffectSuccess.Length > 0) successEffect++;
            if (row.EffectInteraction.Length > 0) interactionEffect++;
            foreach (var path in new[] { row.EffectNormal, row.EffectReactable, row.EffectSuccess, row.EffectInteraction })
                if (path.Length > 0 && effects.Get(path) == null) { unresolved++; missing.Add(path); }
            if (!masked && row.EffectReactable.Length == 0) continue;
            rows++;

            // not driven here: a mask this sweep cannot stand inside (zero enable, a mode outside 1..3), a watch tower (it never
            // uses and has its own effect path), a use another gate refuses, two masks asking one quest for two standings
            bool otherGates = row.Type != InteractObjectMessage.KindWatchTower && row.CanInteractTeamId == 0 && row.HomePrivilegeCheck == 0;
            var withQuests = new Dictionary<int, QuestMaskTable.QuestStatus>();
            bool conflict = false;
            foreach (var m in StateMasks(row).Where(m => m.IsSatisfied))
                foreach (var rg in m.Ranges)
                {
                    var s = Standing(rg.StartState);
                    if (withQuests.TryGetValue(rg.StartQuest, out var had) && had != s) conflict = true;
                    withQuests[rg.StartQuest] = s;
                }
            if (!otherGates || conflict || StateMasks(row).Any(m => m.IsSatisfied && !Drivable(m))) { outOfScope++; continue; }

            string Name(string what) => $"row {row.Id} {what}";
            LiveInteractObjects Make(Dictionary<int, QuestMaskTable.QuestStatus> quests, out LiveInteractObject o)
            {
                var host = new LiveInteractObjectsTests.Host();
                foreach (var (q, s) in quests) host.Quests[q] = s;
                if (row.ItemCode != 0) host.Items[row.ItemCode] = Math.Max(row.ItemConsume, 1u);
                foreach (var (id, level) in row.ConditionEffects) host.Effects.Add((id, level));
                if (row.MasteryType != 0) host.Mastery[row.MasteryType] = row.MasteryValue;
                var live = new LiveInteractObjects(host, new InteractObjectTable(new Dictionary<int, InteractObjectRow> { [row.Id] = row }));
                live.Attach(new[] { Entity(row.Id) });
                o = live.All.Single();
                live.Apply(new InteractObjectMessage { Mode = InteractObjectMessage.ModeState, Name = o.Name, State = 1, Kind = o.Kind });
                return live;
            }

            // the quests not taken: the masks fail
            var none = Make(new(), out var o0);
            bool canBare = none.CanUse(o0);
            bool effectBare = none.StateEffect(o0, out _);
            if (canBare == row.MaskUse.IsSatisfied) problems.Add(Name($"without the quests: use {canBare}, the client {!row.MaskUse.IsSatisfied}"));
            bool wantBareFx = !masked && row.Type != InteractObjectMessage.KindGathering && row.EffectReactable.Length > 0;
            if (effectBare != wantBareFx) problems.Add(Name($"without the quests: a state effect shows {effectBare}, the client {wantBareFx}"));
            blocked++;

            // the quests at their standing: the use passes and the reactable effect shows
            var yes = Make(withQuests, out var o1);
            if (!yes.CanUse(o1)) problems.Add(Name("with the quests: the use is refused"));
            bool effectOn = yes.StateEffect(o1, out string fx);
            string wantFx = row.Type == InteractObjectMessage.KindGathering ? "" : row.EffectReactable;
            if (wantFx.Length > 0 != effectOn || effectOn && fx != wantFx) problems.Add(Name($"with the quests: effect '{fx}' ({effectOn}), the client '{wantFx}'"));
            if (effectOn) shown++;
        }
        TestContext.Progress.WriteLine($"{DataSets.Var}: {table.Count} interact rows; use mask {useMask}, reactable mask {reactMask}, normal mask {normalMask}, " +
            $"interaction mask {interactionMask} (read by the reaction effect); effects normal {normalEffect}, reactable {reactEffect}, success {successEffect}, interaction {interactionEffect} (read by the reaction effect); " +
            $"{rows} masked or reactable-effect rows, {outOfScope} not driven, {blocked} driven, {shown} showed the effect with their quests; " +
            $"{unresolved} effect paths without an effect file ({missing.Count} distinct): {string.Join(", ", missing.Take(12))}; {problems.Count} differences");
        Assert.That(rows, Is.GreaterThan(0));
        Assert.That(problems, Is.Empty, string.Join("\n", problems.Take(60)));
    }
}
