using System.Globalization;
using System.Text.Json.Nodes;

/// <summary>
/// The spread of the frame times (tools/perfgate/spread.sh): how far the mean of the worst 1 % and of the worst 0.1 % of a
/// case's frames is over the median, in ms. A run is several rounds over the cases; its value is the median of the rounds', so
/// one disturbed round moves nothing. Times belong to one machine: the baseline holds limits per device and core count.
/// </summary>
static class Spread
{
    /// <summary>The loss a limit has to catch, in ms.</summary>
    const double Loss = 1.0;
    /// <summary>The most a value may scatter between runs of the same build and still get a limit: the limit lies halfway between
    /// the highest value seen and the lowest one with the loss added, so with this much it is 0.3 ms away from both.</summary>
    const double MaxScatter = 0.4;
    /// <summary>Other programs' use of the machine, in cores, over which a run says nothing.</summary>
    const double MaxOther = 2.0;
    static readonly string[] Checked = { "worst1", "worst01" };

    static double Num(string s) => double.Parse(s, CultureInfo.InvariantCulture);
    static double Round(double v) => Math.Round(v, 3);
    static double Median(IEnumerable<double> v) { var a = v.Order().ToArray(); return a.Length == 0 ? throw new GateError("no values") : (a[(a.Length - 1) / 2] + a[a.Length / 2]) / 2; }
    /// <summary>The mean of the worst 1/<paramref name="share"/> of the sorted times, one frame at least.</summary>
    static double Worst(double[] sorted, int share) => sorted[^Math.Max(1, sorted.Length / share)..].Average();
    static double[] Values(JsonNode n) => n?.AsArray().Select(x => (double)x).ToArray() ?? throw new GateError("a row has no values");

    // a log line of the census without the engine's time stamp, split at the spaces
    static string[] Line(string log, string key, string name) => File.ReadLines(log)
        .Select(static l => l.StartsWith('[') && l.IndexOf("] ", StringComparison.Ordinal) is > 0 and var i ? l[(i + 2)..] : l)
        .FirstOrDefault(l => l.StartsWith($"{key} {name} ", StringComparison.Ordinal))?.Split(' ')
        ?? throw new GateError($"{log}: no {key} line");

    /// <summary>One run from its rounds' folders (each with a log per case).</summary>
    public static JsonObject Collect(IReadOnlyList<string> rounds)
    {
        var cases = new SortedDictionary<string, Dictionary<string, List<double>>>(StringComparer.Ordinal);
        string machine = null;
        int frames = 0;
        foreach (var dir in rounds)
            foreach (var log in Directory.GetFiles(dir, "*.log").Order(StringComparer.Ordinal))
            {
                string name = Path.GetFileNameWithoutExtension(log);
                var w = Line(log, "census-spread", name);
                var row = new Dictionary<string, string>();
                for (int i = 2; i + 1 < w.Length; i += 2) row[w[i]] = w[i + 1];
                string on = $"{string.Join(' ', Line(log, "census-spread-device", name).Skip(2))} | {row["cores"]} cores";
                machine ??= on;
                if (on != machine) throw new GateError($"{log}: measured on '{on}', the others on '{machine}'");
                // every frame's time is in the log: the values come from those, so a line cut short is seen
                var times = Line(log, "census-spread-times", name).Skip(2).Select(Num).Order().ToArray();
                int n = int.Parse(row["frames"], CultureInfo.InvariantCulture);
                if (times.Length != n) throw new GateError($"{log}: {times.Length} frame times of {n}");
                if (frames == 0) frames = n;
                if (n != frames) throw new GateError($"{log}: {n} frames, the others {frames}: a worst share of another length is another value");
                if (!cases.TryGetValue(name, out var c)) cases[name] = c = new();
                void Add(string k, double v) { if (!c.TryGetValue(k, out var l)) c[k] = l = new(); l.Add(Round(v)); }
                double median = Median(times);
                Add("median", median);
                Add("worst1", Worst(times, 100) - median);
                Add("worst01", Worst(times, 1000) - median);
                Add("max", times[^1] - median);
                if (row["other_cores"] != "-") Add("other_cores", Num(row["other_cores"]));
            }
        if (machine == null) throw new GateError("no logs");
        foreach (var (name, c) in cases)
            if (c["median"].Count != rounds.Count) throw new GateError($"{name}: {c["median"].Count} of {rounds.Count} rounds");
        var o = new JsonObject();
        foreach (var (name, c) in cases) o[name] = new JsonObject(c.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode)new JsonArray(kv.Value.Select(v => (JsonNode)v).ToArray()))));
        return new JsonObject { ["machine"] = machine, ["rounds"] = rounds.Count, ["frames"] = frames, ["cases"] = o };
    }

    // the other programs' cores: each case's median of the rounds, and the highest of the cases
    static double Other(JsonObject run)
    {
        var v = run["cases"].AsObject().Where(kv => kv.Value["other_cores"] != null).Select(kv => Median(Values(kv.Value["other_cores"]))).ToArray();
        return v.Length == 0 ? 0 : v.Max();
    }

    /// <summary>The baseline with one machine's rows made anew from several runs of the same build; the rest is kept.</summary>
    public static JsonObject Baseline(JsonObject old, IReadOnlyList<JsonObject> runs)
    {
        if (runs.Count < 3) throw new GateError("a spread baseline needs at least three runs of the same build");
        string machine = (string)runs[0]["machine"];
        if (runs.Any(r => (string)r["machine"] != machine)) throw new GateError("the runs are of different machines");
        if (runs.Any(r => (int)r["frames"] != (int)runs[0]["frames"])) throw new GateError("the runs have different frame counts");
        var names = runs[0]["cases"].AsObject().Select(kv => kv.Key).ToArray();
        // rows made anew replace the machine's old ones, so a case left out would lose its limits
        var before = (old?["machines"]?[machine]?["cases"] as JsonObject ?? new()).Select(kv => kv.Key);
        if (runs.SelectMany(r => r["cases"].AsObject().Select(kv => kv.Key)).Concat(before).Except(names).FirstOrDefault() is string gone) throw new GateError($"a run without {gone}");
        if (runs.Max(Other) is > MaxOther and var busy) throw new GateError($"other programs used {busy:F1} cores in a run: measure on a quiet machine");
        var cases = new JsonObject();
        foreach (var name in names)
        {
            var row = new JsonObject();
            foreach (var k in new[] { "median" }.Concat(Checked).Append("max"))
            {
                var v = runs.Select(r => Median(Values((r["cases"][name] ?? throw new GateError($"a run without {name}"))[k]))).ToArray();
                double lo = v.Min(), hi = v.Max();
                row[k] = new JsonObject { ["min"] = Round(lo), ["max"] = Round(hi) };
                if (Checked.Contains(k) && hi - lo <= MaxScatter) row[k]["limit"] = Round((hi + lo + Loss) / 2);
            }
            cases[name] = row;
        }
        var o = new JsonObject
        {
            ["note"] = "tools/perfgate/spread.sh: ms over the median frame (median itself: ms); a row without a limit scatters too much for one and is printed only; change only with a Perf-baseline: trailer",
        };
        if (old?["reasons"] is JsonNode reasons) o["reasons"] = reasons.DeepClone();
        var machines = new SortedDictionary<string, JsonNode>(StringComparer.Ordinal);
        foreach (var (k, v) in old?["machines"] as JsonObject ?? new()) machines[k] = v.DeepClone();
        machines[machine] = new JsonObject { ["runs"] = runs.Count, ["rounds"] = runs[0]["rounds"].DeepClone(), ["frames"] = runs[0]["frames"].DeepClone(), ["cases"] = cases };
        o["machines"] = new JsonObject(machines);
        return o;
    }

    /// <summary>0: within the limits; 1: a value over its limit; 2: nothing to say (another machine, or a busy one).</summary>
    public static int Compare(JsonObject baseline, JsonObject run)
    {
        string machine = (string)run["machine"];
        if (baseline["machines"]?[machine]?["cases"] is not JsonObject limits) throw new GateError($"the baseline has no rows for '{machine}'");
        if ((int)baseline["machines"][machine]["frames"] is var frames && (int)run["frames"] != frames) throw new GateError($"the run has {run["frames"]} frames a case, the limits are for {frames}");
        double other = Other(run);
        Console.WriteLine($"spread: {machine}, {run["rounds"]} rounds, other programs {other:F1} cores");
        if (other > MaxOther) throw new GateError($"other programs used {other:F1} cores: measure on a quiet machine");
        int over = 0, count = 0;
        var cases = run["cases"].AsObject();
        if (!cases.Any(c => limits.ContainsKey(c.Key))) throw new GateError("no case of the run has a limit");
        foreach (var (name, rows) in limits.Where(l => cases.ContainsKey(l.Key)))
            foreach (var (k, b) in rows.AsObject())
            {
                double v = Median(Values(cases[name][k]));
                double? limit = (double?)b["limit"];
                bool bad = v > limit;
                if (limit != null) count++;
                if (bad) over++;
                Console.WriteLine($"{(bad ? "FAIL" : limit != null ? "ok  " : "    ")} {name + "." + k,-20} {v,7:F2} ms  baseline {(double)b["min"]:F2}-{(double)b["max"]:F2}{(limit != null ? $", limit {limit:F2}" : "")}");
            }
        foreach (var name in limits.Select(l => l.Key).Where(n => !cases.ContainsKey(n))) Console.WriteLine($"spread: {name} was not measured");
        foreach (var name in cases.Select(c => c.Key).Where(n => !limits.ContainsKey(n))) Console.WriteLine($"spread: {name} has no rows in the baseline, not checked");
        Console.WriteLine($"spread: {over} of {count} limits exceeded");
        return over > 0 ? 1 : 0;
    }
}
