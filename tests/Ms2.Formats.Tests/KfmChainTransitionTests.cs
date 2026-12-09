using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// A KFM transition of type Chain lists the sequences played between its source and its destination, each with a
/// duration (NiKFMTool::ReadBinary: a count, then per item the sequence id and the duration; MAX_DURATION, -1, runs the
/// item to its "end" text key, NiKFMTool.cpp:28). NiActorManager::Update plays them before the destination
/// (NiActorManager.cpp:626-664). <see cref="KfmFile.Load(byte[])"/> skipped the items, so a trigger actor's chained change
/// (the Henesys defence bridge's raise, Interaction_bridge_A01: off to on through _start) played the destination at once.
/// </summary>
[DataFixture]
public class KfmChainTransitionTests
{
    static readonly string[] Archives = { "Resource/Model/Map", "Resource/Model/Npc" };
    const string Bridge = "common/interaction/interaction_bridge_a01/interaction_bridge_a01.kfm";

    /// <summary>Every chain transition of the map and npc kfms lists as many items as its count, each a sequence of the
    /// same kfm with MAX_DURATION or a positive duration; the bridge chains off to on through _start and back through
    /// _end.</summary>
    [Test, GameData]
    public void ChainItemsAreSequencesOfTheKfm()
    {
        using var packs = new PackSet(DataSets.Dir());
        int chains = 0, items = 0, untilEnd = 0;
        var bad = new List<string>();
        foreach (var archive in Archives)
            foreach (var e in packs.List(archive).Where(x => x.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                KfmFile k;
                try { k = KfmFile.Load(packs.Read(archive, e)); } catch (InvalidDataException) { continue; }
                var ids = k.Sequences.Select(s => s.Id).ToHashSet();
                foreach (var s in k.Sequences)
                    foreach (var d in k.Sequences)
                    {
                        var t = k.GetTransition(s.Id, d.Id);
                        if (t.Type != KfmFile.TransitionType.Chain) continue;
                        chains++;
                        if (t.Chain.Count != t.ChainLength || t.Chain.Count == 0)
                            bad.Add($"{archive}/{e} {s.Id}->{d.Id}: {t.Chain.Count} items, count {t.ChainLength}");
                        foreach (var (id, dur) in t.Chain)
                        {
                            items++;
                            if (dur == KfmFile.UntilEnd) untilEnd++;
                            if (!ids.Contains(id) || (dur != KfmFile.UntilEnd && !(dur > 0)))
                                bad.Add($"{archive}/{e} {s.Id}->{d.Id}: item {id} duration {dur}");
                        }
                    }
            }
        TestContext.WriteLine($"{DataSets.Var}: {chains} chain transitions, {items} items, {untilEnd} to their end");
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(30)));
        Assert.That(chains, Is.GreaterThan(0), "no chain transition: the data changed");

        if (!packs.Exists("Resource/Model/Map", Bridge)) return;
        var b = KfmFile.Load(packs.Read("Resource/Model/Map", Bridge));
        int Id(string name) => b.Sequences.Single(s => s.Name == name).Id;
        var up = b.GetTransition(Id("Interaction_bridge_A01_off"), Id("Interaction_bridge_A01_on"));
        var down = b.GetTransition(Id("Interaction_bridge_A01_on"), Id("Interaction_bridge_A01_off"));
        Assert.That(up.Chain, Is.EqualTo(new[] { (Id("Interaction_bridge_A01_start"), KfmFile.UntilEnd) }), "off -> on");
        Assert.That(down.Chain, Is.EqualTo(new[] { (Id("Interaction_bridge_A01_end"), KfmFile.UntilEnd) }), "on -> off");
    }
}
