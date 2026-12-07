using Ms2.Audio;
using NUnit.Framework;

namespace Ms2.Audio.Tests;

/// <summary>
/// A sound definition's waves are picked by their weights in the FEV (each wave entry's weight): a definition of weights
/// 0 and 10000 never plays its first wave, one of 800, 3067, 3067, 3067 plays its first about one time in twelve. Equal
/// weights pick any wave alike.
/// </summary>
[NonParallelizable]
[DataFixture]
public class EventWaveWeightTests
{
    /// <summary>Events whose first definition has more than one wave with a sample, unequal weights, distinct sample names.</summary>
    static List<(string Path, DefEntry[] Waves, string[] Names)> Weighted(SoundLibrary lib)
    {
        var found = new List<(string, DefEntry[], string[])>();
        foreach (var ev in lib.Fev.AllEvents)
        {
            if (ev.Defs.Length == 0) continue;
            var waves = lib.Fev.Defs[ev.Defs[0]].Entries.Where(e => e.Kind == 0).ToArray();
            if (waves.Length < 2 || waves.All(w => w.Weight == waves[0].Weight)) continue;
            string[] names;
            try { names = waves.Select(w => lib.FromWave(w)?.Name).ToArray(); } catch (FileNotFoundException) { continue; }
            if (names.Any(n => n == null) || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length) continue;
            found.Add((ev.FullPath, waves, names));
        }
        return found;
    }

    static SoundLibrary Library(string variable, out List<(string Path, DefEntry[] Waves, string[] Names)> weighted)
    {
        var soundDir = Path.Combine(DataSets.Dir(), "Sound");
        if (!File.Exists(Path.Combine(soundDir, "MS2Sound.fev"))) Assert.Ignore($"no Sound/MS2Sound.fev under {variable}");
        var lib = new SoundLibrary(soundDir, 0);
        weighted = Weighted(lib);
        return lib;
    }

    [DataCase("MS2_DATA")]
    [GameData]
    public void AnEventPicksItsWavesByTheirWeights(string variable)
    {
        var lib = Library(variable, out var weighted);
        Assert.That(weighted, Is.Not.Empty, "the data has definitions of unequal weights");
        var rng = new Random(1);
        var problems = new List<string>();
        foreach (var (path, waves, names) in weighted)
        {
            const int plays = 4000;
            var counts = new int[waves.Length];
            for (int i = 0; i < plays; i++)
            {
                var name = lib.ResolveEvent(path, rng).Name;
                counts[Array.FindIndex(names, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase))]++;
            }
            double total = waves.Sum(w => (double)w.Weight);
            for (int k = 0; k < waves.Length; k++)
            {
                double want = waves[k].Weight / total, got = counts[k] / (double)plays;
                if (waves[k].Weight == 0 ? counts[k] != 0 : Math.Abs(got - want) > 0.04)
                    problems.Add($"{path} wave {k} ({names[k]}) weight {waves[k].Weight}: played {got:P1}, weight share {want:P1}");
            }
        }
        Assert.That(problems, Is.Empty, $"{weighted.Count} events of unequal weights");
    }

    [DataCase("MS2_DATA")]
    [GameData]
    public void PickWaveIndexesTheKeptClipsByTheSameWeights(string variable)
    {
        var lib = Library(variable, out var weighted);
        var zero = weighted.FirstOrDefault(e => e.Waves.Any(w => w.Weight == 0));
        if (zero.Path == null) Assert.Ignore("no definition with a wave of weight 0");
        var clips = lib.ResolveEventClips(zero.Path);
        int none = Array.FindIndex(zero.Waves, w => w.Weight == 0);
        var rng = new Random(2);
        for (int i = 0; i < 2000; i++) Assert.That(lib.PickWave(zero.Path, rng), Is.Not.EqualTo(none).And.InRange(0, clips.Length - 1));
        Assert.That(lib.PickWave("no/such/event"), Is.EqualTo(-1));
    }
}
