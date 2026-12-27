using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Net.Replay;
using NUnit.Framework;
using Ms2.Tests;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every npc body's hit sequences (Damg_A and Damg_B, the sequences a hit block plays, and Damg_C, the down hit's get-up) under
/// StateHitNPC (statehit.cpp:251-345) as <see cref="NpcHitState"/> and <see cref="SequenceEndClock"/> run it in NpcLayer:
/// a hit (stay 0.1, push 0.5) ends at the later of the sequence's "end" key (EndOfSequence, NiActorManager.cpp:1079-1093) and
/// the push plus the stay; a down hit plays Damg_C at the end time and ends at Damg_C's own end key. A sequence without the key
/// never throws EndOfSequence, so the client's state, and ours, holds until a block enters another state: those are counted.
/// </summary>
[DataFixture]
public class NpcHitSequenceSweepTests
{
    const string Npc = "Resource/Model/Npc";
    const float Stay = 0.1f, Push = 0.5f, Dt = 1f / 60f;
    static readonly string[] Hits = { "Damg_A", "Damg_B" };

    [Test, GameData]
    public void EveryNpcHitSequenceEndsTheHitStateAtTheClientsTime()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var spec = new NifSpec(NifXml());
        var kfCache = new Dictionary<string, KfAnimation>(StringComparer.Ordinal);
        int kfms = 0, hits = 0, ends = 0, holds = 0, downs = 0, downHolds = 0, noGetUp = 0;
        var bad = new List<string>();
        foreach (var e in packs.List(Npc).Where(e => e.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)))
        {
            KfmFile kfm;
            try { kfm = KfmFile.Load(packs.Read(Npc, e)); } catch (InvalidDataException) { continue; }
            string folder = e[..e.LastIndexOf('/')];
            KfAnimation Kf(string name)
            {
                var q = kfm.ByName(name);
                if (q == null) return null;
                string entry = $"{folder}/{Path.GetFileName(q.KfPath.Replace('\\', '/')).ToLowerInvariant()}";
                if (!packs.Exists(Npc, entry)) return null;
                if (!kfCache.TryGetValue(entry, out var kf)) kfCache[entry] = kf = KfAnimation.Load(NifFile.Load(spec, packs.Read(Npc, entry)));
                return kf;
            }
            var getUp = Kf(NpcHitState.GetUpSequence);
            bool any = false;
            foreach (var name in Hits)
            {
                var kf = Kf(name);
                if (kf == null) continue;
                any = true; hits++;
                double key = SequenceEndClock.EndKey(kf.TextKeys);
                // a plain hit
                float? end = Run(kf, getUp, down: false, out _);
                if (key < 0 || key > kf.Duration + 1e-4) { holds++; if (end != null) bad.Add($"{e} {name}: no end key, but the state ended at {end}"); }
                else
                {
                    ends++;
                    float want = MathF.Max((float)key, Push + Stay);
                    // the end time is set by the key's frame and taken on the next (vfunc_3 after EndOfSequence): up to two frames late
                    if (end is not { } t || t < want - 1e-4f || t > want + Dt * 2.5f) bad.Add($"{e} {name}: ended at {end?.ToString() ?? "never"}, want {want:0.###}");
                    // a down hit: Damg_C at the end time, then its own end
                    downs++;
                    float? downEnd = Run(kf, getUp, down: true, out bool gotUp);
                    double upKey = getUp == null ? -1 : SequenceEndClock.EndKey(getUp.TextKeys);
                    if (getUp == null) { noGetUp++; if (downEnd != null || gotUp) bad.Add($"{e} {name}: no Damg_C, but the down hit ended"); }
                    else if (upKey < 0 || upKey > getUp.Duration + 1e-4) { downHolds++; if (downEnd != null) bad.Add($"{e} Damg_C: no end key, but the down hit ended"); }
                    else if (!gotUp || downEnd is not { } d || d < want + (float)upKey - 1e-4f || d > want + (float)upKey + Dt * 4.5f)
                        bad.Add($"{e} {name}: the down hit ended at {downEnd?.ToString() ?? "never"}, want {want + upKey:0.###}");
                }
            }
            if (any) kfms++;
        }
        TestContext.WriteLine($"{DataSets.Var}: npc kfms with a hit sequence {kfms}; hit sequences {hits}: end key {ends}, none {holds} (held until the next block); " +
            $"down hits {downs}: Damg_C missing {noGetUp}, Damg_C without an end key {downHolds}; failing {bad.Count}");
        foreach (var b in bad.Take(50)) TestContext.WriteLine("  BAD " + b);
        Assert.That(hits, Is.GreaterThan(500), "npc hit sequences read");
        Assert.That(ends, Is.GreaterThan(hits / 2), "most hit sequences have their end key");
        Assert.That(bad, Is.Empty);
    }

    /// <summary>The hit state as NpcLayer.HitStep runs it on a body whose hit sequence is <paramref name="hit"/> (played at the entry)
    /// and whose Damg_C is <paramref name="getUp"/>: the time the state ends (null: not within 30 s).</summary>
    static float? Run(KfAnimation hit, KfAnimation getUp, bool down, out bool gotUp)
    {
        gotUp = false;
        var state = new NpcHitState();
        state.Enter(new NpcHitData(Stay, Push, 0f, down), 0f, 0f);
        var clock = Clock(hit, 0f);
        bool playingUp = false;
        for (float now = Dt; now < 30f; now += Dt)
        {
            var step = state.Update(now);
            if (step == NpcHitState.Step.Idle) return now;
            if (step == NpcHitState.Step.GetUp && getUp != null && !playingUp) { playingUp = gotUp = true; clock = Clock(getUp, now); }
            if (clock.Thrown(now - Dt, now) && state.OnSequenceEnd(playingUp)) return now;
        }
        return null;
    }

    static SequenceEndClock Clock(KfAnimation kf, float now) =>
        SequenceEndClock.Start(now, SequenceEndClock.EndKey(kf.TextKeys), kf.Duration, kf.Cycle == 0);

    /// <summary>MS2_NIFXML, else the tree's external/nifxml.</summary>
    static string NifXml()
    {
        var nx = Environment.GetEnvironmentVariable("MS2_NIFXML");
        if (string.IsNullOrEmpty(nx))
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "MS2Godot.sln"))) { nx = Path.Combine(d.FullName, "external", "nifxml", "nif.xml"); break; }
        if (string.IsNullOrEmpty(nx) || !File.Exists(nx)) Assert.Ignore("MS2_NIFXML is not set and external/nifxml is not checked out");
        return nx;
    }
}
