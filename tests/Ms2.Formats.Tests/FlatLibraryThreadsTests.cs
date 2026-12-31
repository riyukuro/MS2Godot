using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>A field's flat models are asked by the frame while a worker builds a map from the same library.</summary>
[DataFixture]
public class FlatLibraryThreadsTests
{
    [Test, GameData]
    public void Several_threads_get_the_models_one_thread_gets()
    {
        using var packs = new PackSet(DataSets.Dir());
        var names = packs.List(XBlock.Archive).Where(e => e.StartsWith("flat/") && e.EndsWith(".flat")).Select(Path.GetFileNameWithoutExtension)
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(3000).SelectMany(n => new[] { n, n + "_none" }).ToArray();
        Assert.That(names, Has.Length.GreaterThan(1000));

        var shared = new FlatLibrary(packs);
        const int Threads = 8;
        var got = new FlatModel[Threads][];
        using var start = new Barrier(Threads);
        var asking = Enumerable.Range(0, Threads).Select(t => Task.Factory.StartNew(() =>
        {
            var mine = got[t] = new FlatModel[names.Length];
            start.SignalAndWait();
            for (int i = 0; i < names.Length; i++) mine[i] = shared.Get(names[i]);
        }, TaskCreationOptions.LongRunning)).ToArray();
        Assert.DoesNotThrow(() => Task.WaitAll(asking));

        var alone = new FlatLibrary(packs);
        for (int i = 0; i < names.Length; i++)
        {
            var want = alone.Get(names[i]);
            for (int t = 0; t < Threads; t++)
            {
                Assert.That(got[t][i], Is.SameAs(got[0][i]), names[i]);
                if (want == null) Assert.That(got[t][i], Is.Null, names[i]);
            }
            if (want == null) continue;
            Assert.That(got[0][i].Mixins.SetEquals(want.Mixins), names[i]);
            Assert.That(got[0][i].Props.Count == want.Props.Count && !got[0][i].Props.Except(want.Props).Any(), names[i]);
        }
    }
}
