using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>tools/PerfGate, started as the scripts start it: the spread commands on series worked out by hand, and the list of raised limits.</summary>
public class PerfGateToolTests
{
    string tmp;

    [SetUp] public void Make() => tmp = Directory.CreateTempSubdirectory("perfgate-spread").FullName;
    [TearDown] public void Clean() => Directory.Delete(tmp, true);

    static double[] Series(params (int Count, double Ms)[] parts)
    {
        var all = parts.SelectMany(p => Enumerable.Repeat(p.Ms, p.Count)).ToArray();
        new Random(7).Shuffle(all);   // a log has the frames in their own order, not sorted
        return all;
    }

    // 1000 frames: the median 2; the worst ten are 9 x 5 and 12, mean 5.7; the worst one is 12
    static readonly double[] Thousand = Series((990, 2), (9, 5), (1, 12));

    static string Ms(double v) => v.ToString("F3", CultureInfo.InvariantCulture);

    // the lines the game prints; the summary's values are left at 0, the tool must not need them
    string Log(string round, string name, double[] ms, int? frames = null, string other = "0.500", string device = "1280x720 vsync Disabled | A GPU")
    {
        string dir = Path.Combine(tmp, round), file = Path.Combine(dir, name + ".log");
        Directory.CreateDirectory(dir);
        File.WriteAllLines(file, new[]
        {
            "Godot Engine",
            $"census-spread {name} frames {frames ?? ms.Length} median 0.000 mean 0.000 worst1 0.000 worst01 0.000 max 0.000 other_cores {other} cores 32 gc0 0 gc1 0 gc2 0 jit 0",
            $"census-spread-times {name} {string.Join(' ', ms.Select(Ms))}",
            $"census-spread-device {name} {device}",
        });
        return file;
    }

    (int Exit, string Said) Tool(params string[] args)
    {
        string dll = Directory.GetFiles(TestContext.CurrentContext.TestDirectory, "PerfGate.dll", SearchOption.TopDirectoryOnly).Single();
        var start = new ProcessStartInfo("dotnet") { RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in args.Prepend(dll)) start.ArgumentList.Add(a);
        using var p = Process.Start(start);
        var error = p.StandardError.ReadToEndAsync();
        string said = p.StandardOutput.ReadToEnd() + error.Result;
        p.WaitForExit();
        return (p.ExitCode, said);
    }

    string At(string name) => Path.Combine(tmp, name);

    (int Exit, string Said) Collect(string run, params string[] rounds) => Tool(rounds.Select(At).Prepend(At(run)).Prepend("spread").ToArray());

    double[] Values(string run, string name, string row) =>
        JsonNode.Parse(File.ReadAllText(At(run)))["cases"][name][row].AsArray().Select(x => (double)x).ToArray();

    [Test]
    public void TheWorstSharesAreTheMeansWorkedOutByHand()
    {
        Log("1", "a", Thousand);
        // 3000 frames, the middle two are 1 and 3: the median 2; the worst 30 are 27 x 10 and 3 x 40, mean 13; the worst 3 are 40
        var b = Series((1500, 1), (1470, 3), (27, 10), (3, 40));
        Log("2", "b", b);
        // 250 frames: the worst 1 % are two, 4 and 9, mean 6.5; the worst 0.1 % is still one frame
        Log("3", "c", Series((248, 1), (1, 4), (1, 9)));
        foreach (var (round, name, want) in new[] { ("1", "a", new[] { 2, 3.7, 10, 10 }), ("2", "b", new[] { 2, 11.0, 38, 38 }), ("3", "c", new[] { 1, 5.5, 8, 8 }) })
        {
            var (exit, said) = Collect(round + ".json", round);
            Assert.That(exit, Is.Zero, said);
            Assert.That(new[] { "median", "worst1", "worst01", "max" }.Select(k => Values(round + ".json", name, k).Single()), Is.EqualTo(want).Within(0.0005), name);
        }
    }

    [Test]
    public void MissingFramesAreNoResult()
    {
        Log("1", "a", Thousand);
        Log("2", "a", Thousand[..900], frames: 1000);
        var (exit, said) = Collect("run.json", "1", "2");
        Assert.That((exit, said), Is.EqualTo((2, said)));
        Assert.That(said, Does.Contain("900 frame times of 1000"));
        Assert.That(File.Exists(At("run.json")), Is.False);
    }

    [Test]
    public void RoundsOfDifferentLengthsAreNoResult()
    {
        Log("1", "a", Thousand);
        Log("2", "a", Series((495, 2), (5, 5)));
        var (exit, said) = Collect("run.json", "1", "2");
        Assert.That(exit, Is.EqualTo(2), said);
        Assert.That(said, Does.Contain("500 frames, the others 1000"));
    }

    [Test]
    public void ARunCutShortIsNoResult()
    {
        Log("1", "a", Thousand);
        // the game ended before the measured frames did, in the middle of the times, and before the device's line
        string log = Log("2", "a", Thousand);
        string whole = File.ReadAllText(log);
        foreach (var end in new[] { "census-spread a", "census-spread-times a 2.000 2.0", "census-spread-device a" })
        {
            int at = whole.IndexOf(end.Split(' ')[0] + " a", StringComparison.Ordinal);
            File.WriteAllText(log, end.Contains("times") ? whole[..(at + 400)] : whole[..at]);
            var (exit, said) = Collect("run.json", "1", "2");
            Assert.That(exit, Is.EqualTo(2), end + ": " + said);
        }
        // a round that never came to a case
        Log("1", "b", Thousand);
        File.WriteAllText(log, whole);
        var (missing, why) = Collect("run.json", "1", "2");
        Assert.That(missing, Is.EqualTo(2));
        Assert.That(why, Does.Contain("b: 1 of 2 rounds"));
    }

    // three runs of the same build, the worst ten frames' mean 3.7, 3.8 and 3.9 over the median: the limit is (3.9 + 3.7 + 1) / 2 = 4.3
    string Limits()
    {
        for (int i = 0; i < 3; i++)
        {
            foreach (var name in new[] { "a", "b" }) Log("r" + i, name, Series((990, 2), (9, 5), (1, 12 + i)));
            Assert.That(Collect($"r{i}.json", "r" + i).Exit, Is.Zero);
        }
        var (exit, said) = Tool("spread-baseline", At("limits.json"), At("r0.json"), At("r1.json"), At("r2.json"));
        Assert.That(exit, Is.Zero, said);
        return At("limits.json");
    }

    [Test]
    public void ALossOfAMillisecondIsOverTheLimit()
    {
        var rows = JsonNode.Parse(File.ReadAllText(Limits()))["machines"].AsObject().Single().Value["cases"]["a"];
        Assert.That((double)rows["worst1"]["limit"], Is.EqualTo(4.3).Within(0.0005));
        Assert.That(rows["worst01"]["limit"], Is.Null, "12, 13 and 14 scatter too much for a limit");
        foreach (var (ms, want) in new[] { (5.0, 0), (6.0, 1) })
        {
            foreach (var name in new[] { "a", "b" }) Log("x" + want, name, Series((990, 2), (9, ms), (1, 12)));
            Assert.That(Collect("x.json", "x" + want).Exit, Is.Zero);
            var (exit, said) = Tool("spread-compare", At("limits.json"), At("x.json"));
            Assert.That(exit, Is.EqualTo(want), said);
        }
    }

    [Test]
    public void AShorterRunIsNotHeldToTheLimits()
    {
        Limits();
        foreach (var name in new[] { "a", "b" }) Log("short", name, Series((495, 2), (5, 5)));
        Assert.That(Collect("short.json", "short").Exit, Is.Zero);
        var (exit, said) = Tool("spread-compare", At("limits.json"), At("short.json"));
        Assert.That(exit, Is.EqualTo(2), said);
        Assert.That(said, Does.Contain("500 frames a case, the limits are for 1000"));
    }

    [Test]
    public void SomeOfTheCasesAreHeldToTheirOwnLimits()
    {
        Limits();
        Log("one", "a", Thousand);
        Log("one", "new", Thousand);
        Assert.That(Collect("one.json", "one").Exit, Is.Zero);
        var (exit, said) = Tool("spread-compare", At("limits.json"), At("one.json"));
        Assert.That(exit, Is.Zero, said);
        Assert.That(said, Does.Contain("b was not measured").And.Contain("new has no rows in the baseline"));
        // but rows made anew from some of the cases would drop the others' limits
        (exit, said) = Tool("spread-baseline", At("limits.json"), At("one.json"), At("one.json"), At("one.json"));
        Assert.That(exit, Is.EqualTo(2), said);
        Assert.That(said, Does.Contain("a run without b"));
    }

    // a run of the gate with one row; the windows' values are of a real run
    string GateRun(string name, string row, params double[] values)
    {
        File.WriteAllText(At(name), $$"""{ "inputs": { "a": "b" }, "metrics": { "{{row}}": [{{string.Join(", ", values.Select(v => v.ToString(CultureInfo.InvariantCulture)))}}] } }""");
        return At(name);
    }

    [TestCase("idle.session.main_bytes_per_frame", 218.1, 88)]     // a closure and its delegate, once a frame
    [TestCase("remotes.session.main_bytes_per_frame", 5160.4, 20 * 24)]   // a boxed number for each of the 20 players
    public void OneMoreAllocationAFrameIsOverTheLimit(string row, double bytes, double more)
    {
        var (exit, said) = Tool("baseline", At("base.json"), GateRun("r1.json", row, bytes), GateRun("r2.json", row, bytes + 4));
        Assert.That(exit, Is.Zero, said);
        (exit, said) = Tool("compare", At("base.json"), GateRun("scatter.json", row, bytes + 30));
        Assert.That(exit, Is.Zero, said);
        (exit, said) = Tool("compare", At("base.json"), GateRun("loss.json", row, bytes + more));
        Assert.That(exit, Is.EqualTo(1), said);
        Assert.That(said, Does.Contain("FAIL " + row));
    }

    [TestCase("field.session.nodes", 3865, 5)]                // a node more for each of a few monsters; 3 % were 116
    [TestCase("open.quest.repeat.nodes", 8, 5)]               // the search field's five
    [TestCase("open.shop.session.atlas_main_unnamed", 0, 1)]  // an atlas nobody named to read ahead
    [TestCase("move.session.texture_main_decodes", 0, 1)]     // a texture read on the main thread while running
    [TestCase("hover.session.texture_main_decodes", 0, 1)]
    [TestCase("hover_first.session.pictures_unasked", 0, 1)] // a picture no Ask names
    public void ACountThatNeverMovesHasALowLimit(string row, double count, double more)
    {
        var (exit, said) = Tool("baseline", At("base.json"), GateRun("r1.json", row, count), GateRun("r2.json", row, count));
        Assert.That(exit, Is.Zero, said);
        Assert.That(Tool("compare", At("base.json"), GateRun("same.json", row, count)).Exit, Is.Zero);
        (exit, said) = Tool("compare", At("base.json"), GateRun("loss.json", row, count + more));
        Assert.That(exit, Is.EqualTo(1), said);
        Assert.That(said, Does.Contain("FAIL " + row));
    }

    [Test]
    public void AnAtlasReadInEveryOpenIsALossAndOneByChanceIsNot()
    {
        const string row = "open.shop.repeat.atlas_main_reads";
        var (exit, said) = Tool("baseline", At("base.json"), GateRun("r1.json", row, 0, 0, 0), GateRun("r2.json", row, 0, 0, 0));
        Assert.That(exit, Is.Zero, said);
        // a busy machine: no reader had come to it in one open
        (exit, said) = Tool("compare", At("base.json"), GateRun("chance.json", row, 0, 1, 0));
        Assert.That(exit, Is.Zero, said);
        (exit, said) = Tool("compare", At("base.json"), GateRun("loss.json", row, 1, 1, 1));
        Assert.That(exit, Is.EqualTo(1), said);
        Assert.That(said, Does.Contain($"FAIL {row}: at least 1 in all 3, never more than 0 in the baseline"));
        // one open alone does not say which of the two it is
        (exit, said) = Tool("compare", At("base.json"), GateRun("one.json", row, 1));
        Assert.That(exit, Is.Zero, said);
    }

    [Test]
    public void AFailedRowSaysWhyItsLimitIsHighAndWhereToLook()
    {
        File.WriteAllText(At("base.json"), """{ "inputs": { "a": "b" }, "reasons": { "w.*": "the new window" }, "metrics": { "w.gc0": { "min": 1, "max": 1, "limit": 3 } } }""");
        var (exit, said) = Tool("compare", At("base.json"), GateRun("loss.json", "w.gc0", 4));
        Assert.That(exit, Is.EqualTo(1), said);
        Assert.That(said, Does.Contain("FAIL w.gc0: 4 > limit 3 (baseline max 1); the limit's reason: the new window").And.Contain("MS2_PERF_GATE_DUMP=1"));
        (exit, said) = Tool("compare", At("base.json"), GateRun("good.json", "w.gc0", 3));
        Assert.That(exit, Is.Zero, said);
        Assert.That(said, Does.Not.Contain("MS2_PERF_GATE_DUMP"));
    }

    [Test]
    public void SmallRisesAndRowsGoneAreListed()
    {
        File.WriteAllText(At("old.json"), """{ "metrics": { "a.gc0": { "min": 1, "max": 1, "limit": 3 }, "b.gc0": { "min": 1, "max": 1, "limit": 3 }, "c.gc0": { "min": 1, "max": 1, "limit": 3 } } }""");
        File.WriteAllText(At("new.json"), """{ "reasons": { "a.*": "why" }, "metrics": { "a.gc0": { "min": 5, "max": 5, "limit": 7 }, "b.gc0": { "min": 2, "max": 2, "limit": 4 } } }""");
        var (exit, said) = Tool("raised", At("old.json"), At("new.json"));
        Assert.That(exit, Is.Zero, said);
        Assert.That(said, Does.Contain("raised a.gc0: limit 3 -> 7: why").And.Contain("within b.gc0: limit 3 -> 4, highest 1 -> 2").And.Contain("gone c.gc0: no longer checked"));
        // a rise over the tolerance without a reason
        (exit, said) = Tool("raised", At("new.json"), At("old.json"));
        Assert.That(exit, Is.Zero, said);
        File.WriteAllText(At("bare.json"), """{ "metrics": { "b.gc0": { "min": 9, "max": 9, "limit": 11 } } }""");
        (exit, said) = Tool("raised", At("old.json"), At("bare.json"));
        Assert.That(exit, Is.EqualTo(1), said);
        Assert.That(said, Does.Contain("FAIL b.gc0"));
    }

    [Test]
    public void ABusyMachineOrAnotherOneIsNoResult()
    {
        Limits();
        foreach (var (what, other, device, why) in new[] { ("busy", "2.500", "1280x720 vsync Disabled | A GPU", "other programs used 2.5 cores"), ("else", "0.100", "1280x720 vsync Disabled | B GPU", "no rows for") })
        {
            foreach (var name in new[] { "a", "b" }) Log(what, name, Thousand, other: other, device: device);
            Assert.That(Collect(what + ".json", what).Exit, Is.Zero);
            var (exit, said) = Tool("spread-compare", At("limits.json"), At(what + ".json"));
            Assert.That(exit, Is.EqualTo(2), said);
            Assert.That(said, Does.Contain(why));
        }
    }

    // a session as the game writes it, with one idle kind of window four times and no open
    string Session(string name, params (string Key, int Value)[] counts)
    {
        var window = new JsonObject { ["frames"] = 300, ["fx_effect_frames"] = 0 };
        foreach (var k in new[] { "main_bytes", "total_bytes", "wrappers", "finalized_godot", "finalized_other", "fx_bytes", "gc0", "gc1", "gc2",
            "objects", "nodes", "jit_methods", "jit_all_methods", "jit_ms", "frame_ms_median", "frame_ms_worst", "fx_us_per_effect" }) window[k] = 0;
        foreach (var (k, v) in counts) window[k] = v;
        var s = new JsonObject { ["case"] = "session", ["inputs"] = new JsonObject { ["a"] = "b" }, ["field"] = new JsonObject(), ["opens"] = new JsonArray() };
        foreach (var k in new[] { "idle", "idle_3_open", "idle_live", "move" }) s[k] = window.DeepClone();
        File.WriteAllText(At(name), s.ToJsonString());
        return At(name);
    }

    [Test]
    public void ARunningWindowsReadsOnTheMainThreadHaveTheirRows()
    {
        var (exit, said) = Tool("summarize", At("run.json"), Session("s.json", ("atlas_main_reads", 1), ("atlas_main_unnamed", 0), ("texture_main_decodes", 2), ("cache_parses", 1), ("pictures_unasked", 3)));
        Assert.That(exit, Is.Zero, said);
        var rows = JsonNode.Parse(File.ReadAllText(At("run.json")))["metrics"];
        Assert.That(new[] { "atlas_main_reads", "atlas_main_unnamed", "texture_main_decodes", "cache_parses", "pictures_unasked" }.Select(k => (int?)rows["move.session." + k]?[0]),
            Is.EqualTo(new int?[] { 1, 0, 2, 1, 3 }));
        // a session recorded before the count has none of them, and no error
        Assert.That(Tool("summarize", At("old.json"), Session("o.json")).Exit, Is.Zero);
        Assert.That(JsonNode.Parse(File.ReadAllText(At("old.json")))["metrics"]["move.session.cache_parses"], Is.Null);
    }

    // the level_up session as its scene writes it: an own level up, a later one and another player's first
    string LevelUps(string name, int first, int repeat)
    {
        JsonObject One(string kind, string time, int bytes) => new()
        {
            ["kind"] = kind, ["time"] = time, ["main_bytes"] = bytes, ["frame_bytes"] = bytes / 2, ["jit_methods"] = 3, ["gc0"] = 0,
            ["atlas_main_unnamed"] = 0, ["cache_parses"] = 0, ["frame_worst_ms"] = 4.5,
        };
        var s = new JsonObject
        {
            ["case"] = "level_up", ["inputs"] = new JsonObject { ["a"] = "b" },
            ["level_ups"] = new JsonArray(One("own", "first", first), One("own", "second", 4_500_000), One("own", "repeat", repeat), One("own", "repeat", repeat + 64), One("other", "first", 900)),
        };
        File.WriteAllText(At(name), s.ToJsonString());
        return At(name);
    }

    [Test]
    public void ALevelUpHasItsOwnRowsAndALimit()
    {
        var reads = new[] { ("atlas_main_reads", 1), ("atlas_main_unnamed", 0), ("texture_main_decodes", 0), ("cache_parses", 0), ("pictures_unasked", 0) };
        string Run(string name, int first, int repeat)
        {
            var (code, text) = Tool("summarize", At(name), Session("s.json", reads), LevelUps("l.json", first, repeat));
            Assert.That(code, Is.Zero, text);
            return At(name);
        }
        string good = Run("good.json", 1_700_000, 130_000);
        var rows = JsonNode.Parse(File.ReadAllText(good))["metrics"];
        double[] Row(string name) => rows[name]?.AsArray().Select(static v => (double)v).ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(Row("level_up.own.first.main_bytes"), Is.EqualTo(new double[] { 1_700_000 }));
            Assert.That(Row("level_up.own.second.main_bytes"), Is.EqualTo(new double[] { 4_500_000 }), "the one that opens a window does not hide the others");
            Assert.That(Row("level_up.own.repeat.main_bytes"), Is.EqualTo(new double[] { 130_000, 130_064 }));
            Assert.That(Row("level_up.own.repeat.frame_bytes"), Is.EqualTo(new double[] { 65_000, 65_032 }));
            Assert.That(Row("level_up.other.first.main_bytes"), Is.EqualTo(new double[] { 900 }));
            Assert.That(Row("move.session.atlas_main_reads"), Is.EqualTo(new double[] { 1 }), "the other sessions' rows stay");
        });
        Assert.That(Tool("baseline", At("base.json"), good, good).Exit, Is.Zero);
        Assert.That(Tool("compare", At("base.json"), Run("again.json", 1_700_000, 131_000)).Exit, Is.Zero);
        // the whole quick bar made anew at each level up: 240 KB
        var (exit, said) = Tool("compare", At("base.json"), Run("loss.json", 1_700_000, 370_000));
        Assert.That(exit, Is.EqualTo(1), said);
        Assert.That(said, Does.Contain("level_up.own.repeat.main_bytes"));
        // a run without the session is no pass
        Assert.That(Tool("summarize", At("none.json"), Session("s.json", reads)).Exit, Is.Zero);
        (exit, said) = Tool("compare", At("base.json"), At("none.json"));
        Assert.That(exit, Is.EqualTo(1), said);
    }
}
