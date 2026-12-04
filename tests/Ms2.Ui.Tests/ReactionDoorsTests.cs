using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The enter pass of the reaction props (WorldService update FUN_141bd56b0 @0x141bd56b0, worldservice_1.cpp:10684-10776).
/// </summary>
[NonParallelizable]
[DataFixture]
public class ReactionDoorsTests
{
    static FieldEntity Door(Action<Dictionary<string, string>> own = null, bool reaction = true)
    {
        var raw = new XEntity { ModelName = "x_door_", Id = "d1" };
        var flat = new FlatModel { Name = "x_door_" };
        if (reaction) flat.Mixins.Add(ReactionDoors.Mixin);
        foreach (var (k, v) in new[]
        {
            ("InitialSequence", "Closed"), ("reactionEnter", "True"), ("reactionArrow", "False"), ("Enabled", "True"),
            ("reactionSequenceName", "Opened"), ("ShapeDimensions", "300, 200, 150"), ("lastUpdatedTime", "0"), ("updateInterval", "1"),
            ("Position", "1000, 2000, 3000"), ("Rotation", "0, 0, 0"),
        }) flat.Props[k] = v;
        own?.Invoke(raw.Props);
        return new FieldEntity { Raw = raw, Flat = flat };
    }

    static ReactionDoors Pass(FieldEntity e, List<string> log)
    {
        var p = new ReactionDoors();
        Assert.That(p.AttachField(new[] { e }), Is.EqualTo(1));
        p.Play = (d, s) => log.Add(s);
        return p;
    }

    static readonly Vec3 Inside = new(1000, 2000, 3000), Outside = new(5000, 2000, 3000);

    [Test]
    public void APlayerInTheBoxOpensTheDoorOnceAndLeavingClosesIt()
    {
        var log = new List<string>();
        var p = Pass(Door(), log);
        p.Step(10, new[] { Outside });
        Assert.That(log, Is.Empty, "nobody inside, the door is enabled: nothing plays");
        p.Step(11, new[] { Outside, Inside });
        Assert.That(log, Is.EqualTo(new[] { "Opened" }));
        Assert.That(p.Doors[0].Enabled, Is.False);
        p.Step(13, new[] { Inside });
        Assert.That(log, Has.Count.EqualTo(1), "still inside: not played again");
        p.Step(15, Array.Empty<Vec3>());
        Assert.That(log, Is.EqualTo(new[] { "Opened", "Closed" }), "the box is empty: the door returns to InitialSequence");
        Assert.That(p.Doors[0].Enabled, Is.True);
        p.Step(16, new[] { Inside });
        Assert.That(log, Is.EqualTo(new[] { "Opened", "Closed", "Opened" }));
    }

    [Test]
    public void TheStampHoldsThePropForOneIntervalAfterItOpened()
    {
        var log = new List<string>();
        var p = Pass(Door(o => o["updateInterval"] = "5"), log);
        p.Step(10, new[] { Inside });
        Assert.That(log, Is.EqualTo(new[] { "Opened" }));
        p.Step(12, Array.Empty<Vec3>());
        Assert.That(log, Has.Count.EqualTo(1), "11 - 10 < 5: not due, it stays open");
        p.Step(15, Array.Empty<Vec3>());
        Assert.That(log, Is.EqualTo(new[] { "Opened", "Closed" }), "due again at the stamp + interval");
    }

    [Test]
    public void TheFirstPassIsDueWhenTheClockPassedTheIntervalFromZero()
    {
        var log = new List<string>();
        var p = Pass(Door(), log);
        p.Step(0.5, new[] { Inside });
        Assert.That(log, Is.Empty, "now - 0 < 1");
        p.Step(1.0, new[] { Inside });
        Assert.That(log, Is.EqualTo(new[] { "Opened" }));
    }

    [Test]
    public void TheBoxIsCentredOnTheEntityAndTurnedByItsZRotation()
    {
        var d = ReactionDoors.Read(Door(o => o["Rotation"] = "0, 0, 90"));
        // 300 x 200 x 150 turned 90 degrees: 300 along world y, 200 along world x
        Assert.That(d.Contains(new Vec3(1000, 2000 + 149, 3000)), Is.True);
        Assert.That(d.Contains(new Vec3(1000, 2000 + 151, 3000)), Is.False);
        Assert.That(d.Contains(new Vec3(1000 + 99, 2000, 3000)), Is.True);
        Assert.That(d.Contains(new Vec3(1000 + 101, 2000, 3000)), Is.False);
        Assert.That(d.Contains(new Vec3(1000, 2000, 3000 + 75)), Is.True, "inclusive at the face");
        Assert.That(d.Contains(new Vec3(1000, 2000, 3000 + 76)), Is.False);
        Assert.That(d.Contains(new Vec3(1000, 2000, 3000 - 76)), Is.False, "the box is centred, not lifted");
        var plain = ReactionDoors.Read(Door());
        Assert.That(plain.Contains(new Vec3(1000 + 149, 2000, 3000)), Is.True);
        Assert.That(plain.Contains(new Vec3(1000 + 151, 2000, 3000)), Is.False);
    }

    [Test]
    public void TheEntitiesTheClientSkipsAreNotRun()
    {
        Assert.That(ReactionDoors.Read(Door(reaction: false)), Is.Null, "not in the MS2Reaction list");
        Assert.That(ReactionDoors.Read(Door(o => o["ShapeDimensions"] = "0, 0, 0")), Is.Null, "no box");
        Assert.That(ReactionDoors.Read(Door(o => o["reactionSequenceName"] = "")), Is.Null, "no sequence to play");
        Assert.That(ReactionDoors.Read(Door(o => o["reactionEnter"] = "False")), Is.Null, "neither reactionEnter nor reactionArrow");
        var arrowOnly = ReactionDoors.Read(Door(o => { o["reactionEnter"] = "False"; o["reactionArrow"] = "True"; }));
        Assert.That(arrowOnly, Is.Not.Null, "reactionArrow alone is accepted");
        var log = new List<string>();
        var p = new ReactionDoors { Play = (d, s) => log.Add(s) };
        p.AttachField(new[] { Door(o => { o["reactionEnter"] = "False"; o["reactionArrow"] = "True"; }) });
        p.Step(10, new[] { Inside });
        Assert.That(log, Is.Empty, "only reactionEnter tests the players");
    }

    [Test]
    public void ADoorWithNoInitialSequenceOpensAndPlaysNothingOnClosing()
    {
        var e = Door();
        e.Flat.Props.Remove("InitialSequence");
        var log = new List<string>();
        var p = Pass(e, log);
        p.Step(10, new[] { Inside });
        p.Step(12, Array.Empty<Vec3>());
        Assert.That(log, Is.EqualTo(new[] { "Opened" }));
        Assert.That(p.Doors[0].Enabled, Is.True);
    }

    /// <summary>The sequence names a few props carry that their model does not have (data errors; the client's PlayAnimation
    /// returns false for an unknown name and changes nothing, animationmanager.cpp:389-405).</summary>
    static readonly string[] KnownMissing =
    {
        "sf_fi_funct_darkdoor_A01_on", "sf_fi_funct_darkdoor_A01_off", "ks_fi_funct_fencedoor_A01_on", "ks_fi_funct_fencedoor_A01_off", "Cloesd",
    };

    /// <summary>
    /// Every entity of every field (MS2_DATA, MS2_GMS2_DATA) with reactionEnter set: the pass reads it exactly when its
    /// reactionSequenceName is not empty and its ShapeDimensions are not all zero (the client's skips), its box holds its own position and not a point beyond the box,
    /// and the sequences it plays are the model's (the development field 99999934 aside), but for the few names in <see cref="KnownMissing"/>.
    /// </summary>
    [Test, GameData]
    public void EveryReactionEnterPropOfEveryFieldRunsWithSequencesItsModelHas()
    {
        using var packs = new PackSet(DataSets.Dir());
        var flats = new FlatLibrary(packs);
        var assets = new AssetIndex(packs);
        var kfms = new Dictionary<string, KfmFile>();
        int fields = 0, withReaction = 0, props = 0, read = 0, noModel = 0, skippedProps = 0, knownMissing = 0, notActor = 0;
        var problems = new List<string>();
        var perModel = new SortedDictionary<string, int>();
        var noModelBy = new SortedDictionary<string, int>();
        foreach (var entry in packs.List(XBlock.Archive).Where(e => e.StartsWith("xblock/") && e.EndsWith(".xblock")))
        {
            XBlock xb;
            try { xb = XBlock.Parse(packs.Read(XBlock.Archive, entry)); } catch (Exception) { continue; }
            fields++;
            var list = xb.Entities.Select(en => new FieldEntity { Raw = en, Flat = flats.Get(en.ModelName) }).Where(fe => fe.Flat != null).ToList();
            var want = list.Where(e => e.Bool("reactionEnter")).ToList();
            if (want.Count > 0) withReaction++;
            props += want.Count;
            var pass = new ReactionDoors();
            pass.AttachField(list);
            foreach (var e in want)
            {
                var d = pass.Find(e);
                var size = e.Vector("ShapeDimensions");
                bool skipped = string.IsNullOrEmpty(e.Get("reactionSequenceName")) || (size.X == 0 && size.Y == 0 && size.Z == 0);
                if (skipped)
                {
                    skippedProps++;
                    if (d != null) problems.Add($"{entry} {e.Raw.Id}: no sequence or no box, the pass should skip it");
                    continue;
                }
                if (d == null) { problems.Add($"{entry} {e.Raw.Id}: reactionEnter set, the pass skips it"); continue; }
                read++;
                perModel[e.ModelName] = perModel.GetValueOrDefault(e.ModelName) + 1;
                // the door is drawn once: by its kfm (FieldNpcs.PlaceActors), never also by a NifAsset of the static field build
                if (FieldCollision.NifLlid(e) != null) problems.Add($"{entry} {e.Raw.Id}: a NifAsset beside its kfm, drawn twice");
                if (e.ModelName != "MS2Actor" && !e.HasMixin("Actor")) notActor++;
                if (!d.Contains(d.Position)) problems.Add($"{entry} {e.Raw.Id}: its box does not hold its own position");
                if (d.Contains(new Vec3(d.Position.X + d.Size.X + 1, d.Position.Y + d.Size.Y + 1, d.Position.Z + d.Size.Z + 1)))
                    problems.Add($"{entry} {e.Raw.Id}: its box holds a point beyond it");
                var (archive, kentry) = assets.Resolve(e.Get("KfmAsset"));
                KfmFile kfm = null;
                if (archive != null && !kfms.TryGetValue(archive + "/" + kentry, out kfm))
                {
                    try { kfm = KfmFile.Load(packs.Read(archive, kentry)); } catch (Exception) { kfm = null; }
                    kfms[archive + "/" + kentry] = kfm;
                }
                // 99999934 is the development test field (its props name sequences of no model); no player enters it
                if (kfm == null || entry == "xblock/99999934.xblock")
                {
                    noModel++;
                    var why = $"{e.ModelName} {(kfm == null ? "nokfm:" + e.Get("KfmAsset") : "dev")}";
                    noModelBy[why] = noModelBy.GetValueOrDefault(why) + 1;
                    continue;
                }
                foreach (var name in new[] { d.OpenSequence, d.RestSequence })
                {
                    if (name == null || kfm.ByName(name) != null) continue;
                    if (KnownMissing.Contains(name)) knownMissing++;
                    else problems.Add($"{entry} {e.Raw.Id}: {name} is not a sequence of its model");
                }
            }
        }
        TestContext.Progress.WriteLine($"{DataSets.Var}: {fields} fields, {withReaction} with reactionEnter props, {props} props, {read} read by the pass, " +
            $"{skippedProps} with no reactionSequenceName or no box (skipped), {noModel} without a loadable kfm, {notActor} not an actor, {knownMissing} sequence names the model lacks, " +
            $"{problems.Count} differences; no model: {string.Join(", ", noModelBy.Select(kv => kv.Key + " " + kv.Value))}; models: {string.Join(", ", perModel.Select(kv => kv.Key + " " + kv.Value))}");
        Assert.That(props, Is.GreaterThan(0));
        Assert.That(problems, Is.Empty, string.Join("\n", problems.Take(60)));
    }
}
