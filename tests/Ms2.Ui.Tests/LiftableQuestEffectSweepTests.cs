using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The field lifts (model "MS2Liftable" = 0x32767dd) of every field of MS2_DATA (KMS2_DEV or KMS2) and MS2_GMS2_DATA (GMS2) against
/// CLiftableObject::BindEntity / UpdateConditions (liftableobject.cpp:180-212, 356-368): a lift bound to its entity runs
/// UpdateConditions before NotifyAddLiftable, so with the empty masks the field has before the server's list it is enabled, and its
/// quest effect (SetEffectEnabled, CommonResource EFFECT_LIFTABLE_QUEST_EFFECT) runs exactly for the lifts that CanLift (a kind
/// above 0). The client never reads the entity's Mask* or Effect* properties; the masks arrive in the Liftable packet.
/// </summary>
[NonParallelizable]
[DataFixture]
public class LiftableQuestEffectSweepTests
{
    [Test, GameData]
    public void EveryFieldLiftIsEnabledAtBindAndPlaysTheQuestEffectWhenItCanBeLifted()
    {
        using var packs = new PackSet(DataSets.Dir());
        var flats = new FlatLibrary(packs);
        var effectName = GameTables.Shared(packs, "en").CommonResource("EFFECT_LIFTABLE_QUEST_EFFECT");
        Assert.That(effectName, Is.Not.Empty, "CommonResource EFFECT_LIFTABLE_QUEST_EFFECT");
        int effectFiles = new EffectTable(packs).Get(effectName).Count;
        int fields = 0, withLifts = 0, lifts = 0, canLift = 0, withMaskProps = 0;
        var problems = new List<string>();
        foreach (var entry in packs.List(XBlock.Archive).Where(e => e.StartsWith("xblock/") && e.EndsWith(".xblock")))
        {
            XBlock xb;
            try { xb = XBlock.Parse(packs.Read(XBlock.Archive, entry)); } catch (Exception) { continue; }
            var list = xb.Entities.Select(en => new FieldEntity { Raw = en, Flat = flats.Get(en.ModelName) }).Where(fe => fe.Flat != null).ToList();
            fields++;

            // the independent derivation: one lift per distinct lowercased DataFileID, the last entity wins (a map keyed by name)
            var want = new Dictionary<string, FieldEntity>();
            foreach (var e in list.Where(e => e.HasMixin("MS2Liftable"))) want[e.Raw.Id.ToLowerInvariant()] = e;
            if (want.Count > 0) withLifts++;
            lifts += want.Count;
            withMaskProps += want.Values.Count(e => e.Has("MaskQuestID") || e.Has("EffectQuestID"));

            var l = new LiftableObjects();
            var on = new List<string>();
            l.QuestEffectSet = (n, v) => { if (v) on.Add(n); };
            l.AttachField(list);
            var wantOn = want.Where(w => (int)w.Value.Number("ItemStackCount") > 0).Select(w => w.Key).OrderBy(n => n, StringComparer.Ordinal).ToList();
            canLift += wantOn.Count;
            if (l.Count != want.Count) problems.Add($"{entry}: {l.Count} lifts, the client {want.Count}");
            foreach (var (name, e) in want)
                if (l.Find(name) is not { Enabled: true }) problems.Add($"{entry} {name}: not enabled at bind");
            if (!on.OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(wantOn))
                problems.Add($"{entry}: quest effect on for {on.Count} lifts, the client {wantOn.Count}");
        }
        TestContext.Progress.WriteLine($"{DataSets.Var}: {fields} fields, {withLifts} with lifts, {lifts} lifts, {canLift} can lift (quest effect on); " +
            $"{withMaskProps} entities carry a Mask*/Effect* quest property (the client does not read them); EFFECT_LIFTABLE_QUEST_EFFECT = \"{effectName}\" " +
            $"({effectFiles} effect file entries); {problems.Count} differences");
        Assert.That(lifts, Is.GreaterThan(0));
        Assert.That(effectFiles, Is.GreaterThan(0), "the quest effect xml is in the Xml pack");
        Assert.That(problems, Is.Empty, string.Join("\n", problems.Take(60)));
    }
}
