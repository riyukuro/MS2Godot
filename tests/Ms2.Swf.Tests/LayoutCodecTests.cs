using System.Text.Json.Nodes;
using Ms2.Formats.Cache;
using Ms2.Formats.Pack;
using Ms2.Swf;
using NUnit.Framework;

namespace Ms2.Swf.Tests;

/// <summary>
/// The stored layout (<see cref="LayoutCodec"/>) of every movie of the player's Gfx.m2d is the built one: read back it
/// equals <see cref="LayoutJson.Build"/> (every symbol decoded and compared, the class lists too), read without its
/// library it equals the build a movie used as a library gets, and writing the read layout gives the same bytes.
/// Skipped when MS2_DATA is not set.
/// </summary>
[DataFixture]
public class LayoutCodecTests
{
    [Test]
    [GameData]
    public void EveryMovieRoundTrips()
    {
        var d = DataSets.Dir();
        using var packs = new PackSet(d);
        var parsed = new Dictionary<string, SwfMovie>(StringComparer.OrdinalIgnoreCase);
        SwfMovie Movie(string k)
        {
            if (parsed.TryGetValue(k, out var m)) return m;
            var e = packs.FindByFileName("Resource/Gfx", k + ".gfx");
            return parsed[k] = e == null ? null : SwfMovie.Parse(packs.Read("Resource/Gfx", e));
        }
        var keys = packs.List("Resource/Gfx").Where(n => n.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase))
            .Select(Path.GetFileNameWithoutExtension).ToList();
        Assert.That(keys, Is.Not.Empty);
        var bad = new List<string>();
        int symbols = 0, librarySymbols = 0;
        long stored = 0, held = 0;
        foreach (var k in keys)
        {
            var m = Movie(k);
            var built = LayoutJson.Build(m, k, Movie);
            var bin = LayoutCodec.Write(built);
            var back = LayoutCodec.Read(bin);
            if (LayoutCodec.Diff(built, back) is { } d1) bad.Add($"{k}: {d1}");
            if (LayoutCodec.Diff(LayoutJson.Build(m, k, null), LayoutCodec.Read(bin, false)) is { } d2) bad.Add($"{k} (as a library): {d2}");
            if (!LayoutCodec.Write(back).AsSpan().SequenceEqual(bin)) bad.Add($"{k}: written again, the bytes differ");
            // from packed blocks, as the game holds it: the bytes the layout was read from are written over, so only the blocks can give a symbol
            var blocks = BlockBytes.Of(bin);
            var once = new byte[bin.Length + 100];
            blocks.Read(0, once.AsSpan(0, bin.Length));
            var packed = LayoutCodec.Read(once, bin.Length, blocks.Read, blocks.Held);
            Array.Fill(once, (byte)0xEE);
            stored += bin.Length; held += blocks.Held;
            if (LayoutCodec.Diff(built, packed) is { } d7) bad.Add($"{k} (from blocks): {d7}");
            if (ImagesDiff(built, packed) is { } d8) bad.Add($"{k}: images: {d8}");
            foreach (var (lib, node) in built["library"] as JsonObject ?? [])
                if (ImagesDiff((JsonObject)node, packed["library"]?[lib] as JsonObject) is { } d9) bad.Add($"{k} library {lib}: images: {d9}");
            if (LayoutSymbols.Of(built["symbols"]) is { } some && LayoutSymbols.Of(packed["symbols"]) is { } some2)
                foreach (var (id, sym) in some.Take(50))
                    if (PlainDiff(sym, some2.Read(int.Parse(id))) is { } d6) bad.Add($"{k} symbol {id} as plain values from blocks: {d6}");
            // the movie's own timeline, which a film is drawn from
            foreach (var (what, root) in new[] { ("bytes", back["root"]), ("blocks", packed["root"]), ("the built layout", built["root"]) })
                if (StageDiff(built["root"], LayoutPart.Stage(root)) is { } d10) bad.Add($"{k}: its own timeline from {what}: {d10}");
            // the same symbols as plain values, from the bytes and from the built layout
            if (LayoutSymbols.Of(built["symbols"]) is { } json && LayoutSymbols.Of(back["symbols"]) is { } plain)
            {
                foreach (var (id, sym) in json)
                    if (PlainDiff(sym, plain.Read(int.Parse(id))) is { } d4) bad.Add($"{k} symbol {id} as plain values: {d4}");
                if (json.Count > 0 && PlainDiff(json.First().Value, json.Read(int.Parse(json.First().Key))) is { } d5) bad.Add($"{k} (built) as plain values: {d5}");
                symbols += json.Count;
                foreach (var name in json.Named.Select(n => n.Class).Where(c => c != null).Distinct())
                {
                    json.OfClass(name, out var want);
                    if (plain.IdOf(name) != want) bad.Add($"{k}: class {name} is symbol {plain.IdOf(name)}, not {want}");
                }
            }
            // and those of the libraries it imports, which the windows' pictures come from as well
            foreach (var (lib, node) in built["library"] as JsonObject ?? [])
            {
                var got = LayoutSymbols.Of(back["library"]?[lib]?["symbols"]);
                foreach (var (id, sym) in LayoutSymbols.Of(node["symbols"]))
                {
                    if ((got == null ? "no library" : PlainDiff(sym, got.Read(int.Parse(id)))) is { } d6) bad.Add($"{k} library {lib} symbol {id} as plain values: {d6}");
                    librarySymbols++;
                }
            }
            // a clone is a layout of its own: decoding or changing it leaves the template as it was
            var c = (JsonObject)LayoutCodec.Clone(back);
            if (LayoutCodec.Diff(back, c) is { } d3) bad.Add($"{k} (clone): {d3}");
            if (LayoutSymbols.Of(c["symbols"]) is { Count: > 0 } cs && LayoutSymbols.Of(back["symbols"]) is { } bs)
            {
                var first = cs.First().Key;
                cs.Get(first)["probe"] = 1;
                if (bs.Get(first)["probe"] != null) bad.Add($"{k}: a clone's symbol change reached the template");
            }
        }
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(20)));
        TestContext.Out.WriteLine($"{keys.Count} layouts: {stored / 1e6:0.0} MB, held in {held / 1e6:0.0} MB");
        Assert.That(held, Is.LessThan(stored * 0.3), "held in blocks");
        Assert.That(symbols, Is.GreaterThan(10_000), "symbols compared as plain values");
        Assert.That(librarySymbols, Is.GreaterThan(1_000), "library symbols compared as plain values");
    }

    /// <summary>A worker lays a picture out by the size its movie tells of a whole image, before the image is read: that size is the
    /// image's own.</summary>
    [Test]
    [GameData]
    public void AWholeImageIsAsLargeAsItsMovieTells()
    {
        using var packs = new PackSet(DataSets.Dir());
        var bad = new List<string>();
        int seen = 0;
        foreach (var name in packs.List("Resource/Gfx").Where(n => n.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase)))
        {
            var k = Path.GetFileNameWithoutExtension(name);
            var layout = LayoutJson.Build(SwfMovie.Parse(packs.Read("Resource/Gfx", packs.FindByFileName("Resource/Gfx", name))), k, null);
            foreach (var i in LayoutImages.Of(layout).Images)
            {
                if (string.IsNullOrEmpty(i.File) || packs.FindByFileName("Resource/Gfx", i.File) is not { } entry) continue;
                var dds = packs.Read("Resource/Gfx", entry);
                if (dds.Length < 20 || BitConverter.ToUInt32(dds, 0) != 0x20534444) { bad.Add($"{k}: {i.File} is no DDS"); continue; }
                var (w, h) = (BitConverter.ToInt32(dds, 16), BitConverter.ToInt32(dds, 12));
                if ((w, h) != (i.Width, i.Height)) bad.Add($"{k}: {i.File} is {w} x {h}, told {i.Width} x {i.Height}");
                seen++;
            }
        }
        Assert.That(bad, Is.Empty, $"{bad.Count} of {seen}:\n" + string.Join("\n", bad.Take(20)));
        Assert.That(seen, Is.GreaterThan(500));
    }

    /// <summary>The first difference between a built layout's image lists and the rows read from the stored one's bytes, null for none.</summary>
    static string ImagesDiff(JsonObject built, JsonObject stored)
    {
        var rows = LayoutImages.Of(stored);
        int images = 0, pieces = 0;
        foreach (var n in (JsonArray)built["images"])
        {
            images++;
            if (!rows.TryImage((int)n["id"], out var i) || i != new LayoutImages.Image((int)n["id"], (string)n["file"], (int?)n["width"] ?? 0, (int?)n["height"] ?? 0)) return $"image {n["id"]} read as {i}";
        }
        foreach (var n in (JsonArray)built["subImages"])
        {
            pieces++;
            if (!rows.TryPiece((int)n["id"], out var p) || (p.Id, p.Image) != ((int)n["id"], (int)n["image"])
                || ((double)p.X, (double)p.Y, (double)p.W, (double)p.H) != ((double)n["x"], (double)n["y"], (double)n["w"], (double)n["h"])) return $"piece {n["id"]} read as {p}";
        }
        if (rows.Images.Length != images || rows.Pieces.Length != pieces) return $"{rows.Images.Length} + {rows.Pieces.Length} rows for {images} + {pieces}";
        var other = LayoutImages.Of(built);
        return other.Images.SequenceEqual(rows.Images) && other.Pieces.SequenceEqual(rows.Pieces) ? null : "the built layout's rows differ";
    }

    /// <summary>Symbols read as plain values can be let go: read again they are the same, and who has one keeps it.</summary>
    [Test]
    [GameData]
    public void ASymbolLetGoIsReadAgain()
    {
        using var packs = new PackSet(DataSets.Dir());
        var l = LayoutJson.Build(SwfMovie.Parse(packs.Read("Resource/Gfx", packs.FindByFileName("Resource/Gfx", "uiinventorydialog.gfx"))), "uiinventorydialog", null);
        var bin = LayoutCodec.Write(l);
        var how = new System.Text.Json.JsonSerializerOptions { IncludeFields = true };
        foreach (var symbols in new[] { LayoutSymbols.Of(LayoutCodec.Read(bin)["symbols"]), LayoutSymbols.Of(l["symbols"]) })
        {
            var ids = l["symbols"].AsObject().Select(p => int.Parse(p.Key)).ToArray();
            var before = ids.Select(symbols.Read).ToArray();
            Assert.That(symbols.ReadCount, Is.EqualTo(ids.Length));
            symbols.LetGoRead();
            Assert.That(symbols.ReadCount, Is.Zero);
            for (int i = 0; i < ids.Length; i++)
            {
                var again = symbols.Read(ids[i]);
                Assert.That(again, Is.Not.SameAs(before[i]));
                Assert.That(System.Text.Json.JsonSerializer.Serialize(again, how), Is.EqualTo(System.Text.Json.JsonSerializer.Serialize(before[i], how)));
            }
        }
    }

    /// <summary>What every movie's layout holds once it is read and its images were asked for: its parts stay bytes.</summary>
    [Test, NonParallelizable]
    [GameData]
    public void AReadLayoutHoldsNoTreesOfItsParts()
    {
        using var packs = new PackSet(DataSets.Dir());
        var bins = new List<byte[]>();
        foreach (var e in packs.List("Resource/Gfx").Where(n => n.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase)))
            try { bins.Add(LayoutCodec.Write(LayoutJson.Build(SwfMovie.Parse(packs.Read("Resource/Gfx", e)), Path.GetFileNameWithoutExtension(e), null))); }
            catch (FormatException) { }
        static long Now() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); return GC.GetTotalMemory(true); }
        var held = new List<object>();
        long start = Now();
        foreach (var bin in bins)
        {
            var l = LayoutCodec.Read(bin, bin.Length, (at, to) => bin.AsSpan(at, to.Length).CopyTo(to), 0);
            LayoutImages.Of(l);
            held.Add(l);
        }
        long read = Now() - start;
        int layouts = held.Count;
        var trees = new List<JsonNode>();
        foreach (JsonObject l in held.ToArray())
            foreach (string part in new[] { "root", "images", "subImages", "namedInstances", "coverage" }) trees.Add(LayoutPart.Of(l[part]));
        long all = Now() - start - read;
        GC.KeepAlive(held); GC.KeepAlive(trees);
        TestContext.Out.WriteLine($"{layouts} layouts hold {read / 1e6:0.0} MB; the trees of their parts would be {all / 1e6:0.0} MB more");
        Assert.That(all, Is.GreaterThan(read), "the parts are the larger share");
    }

    /// <summary>The first difference between a symbol's JSON tree and its plain values, null for none.</summary>
    static string StageDiff(JsonNode root, LayoutSymbol s) =>
        PlainDiff(new JsonObject { ["kind"] = "sprite", ["timeline"] = root.DeepClone() }, s);

    static string PlainDiff(JsonObject j, LayoutSymbol s)
    {
        if (s == null) return "missing";
        string Say(string what, object want, object got) => Equals(want, got) ? null : $"{what}: {want ?? "null"} read as {got ?? "null"}";
        string Same(string what, JsonNode want, JsonNode got) => JsonNode.DeepEquals(want, got) ? null : what + " differs";
        var tl = j["timeline"] as JsonObject;
        var kind = (string)j["kind"] switch
        {
            "shape" => LayoutSymbol.Kinds.Shape, "sprite" => LayoutSymbol.Kinds.Sprite, "text" => LayoutSymbol.Kinds.Text, _ => LayoutSymbol.Kinds.Other,
        };
        var d = Say("kind", kind, s.Kind) ?? Say("class", (string)j["class"], s.Class) ?? Say("bounds", BoxOf(j["bounds"]), s.Bounds)
            ?? Say("scale9", BoxOf(j["scale9"]), s.Scale9) ?? Say("frames", (int?)tl?["frames"] ?? 1, s.Frames) ?? Same("text", j["text"], s.Text);
        if (d != null) return d;

        var labels = List(tl?["labels"]);
        if (labels.Length != s.Labels.Length) return "label count";
        for (int i = 0; i < labels.Length; i++)
            if (Say($"label {i}", ((string)labels[i]["name"], (int)labels[i]["frame"]), s.Labels[i]) is { } l) return l;

        var children = List(tl?["children"]).Select((c, i) => (Json: c, Order: i)).OrderBy(c => (int?)c.Json["depth"] ?? 0).ToArray();
        if (children.Length != s.Children.Length) return "child count";
        for (int i = 0; i < children.Length; i++)
        {
            var (c, order) = children[i];
            var k = s.Children[i];
            var at = $"child {i} ";
            d = Say(at + "order", order, k.Order) ?? Say(at + "name", (string)c["name"], k.Name) ?? Say(at + "class", (string)c["class"], k.Class)
                ?? Say(at + "id", (int?)c["id"] ?? -1, k.Id) ?? Say(at + "depth", (int?)c["depth"] ?? 0, k.Depth) ?? Say(at + "first", (int?)c["first"] ?? 0, k.First)
                ?? Say(at + "last", (int?)c["last"] ?? int.MaxValue, k.Last) ?? Say(at + "clip", (int?)c["clipDepth"] ?? -1, k.Clip)
                ?? Say(at + "visible", (bool?)c["visible"] != false, k.Visible) ?? Say(at + "blend", (int?)c["blend"] ?? 0, k.Blend) ?? Say(at + "ratio", (int?)c["ratio"] ?? 0, k.Ratio)
                ?? Say(at + "matrix", MatrixOf(c["matrix"]), k.Place) ?? Say(at + "color", TintOf(c["color"]) ?? LayoutSymbol.Tint.None, k.Color)
                ?? Same(at + "filters", c["filters"], k.Filters)
                ?? Say(at + "grey", Greys(c["filters"]) == true, k.Grey);
            if (d != null) return d;
            var moves = List(c["moves"]);
            if (moves.Length != k.Moves.Length) return at + "move count";
            for (int m = 0; m < moves.Length; m++)
            {
                var v = moves[m];
                var want = new LayoutSymbol.Move((int)v["frame"], (bool?)v["hasMatrix"] == true ? MatrixOf(v["matrix"]) : null, TintOf(v["color"]), (bool?)v["visible"], Greys(v["filters"]), (int?)v["blend"], (int?)v["ratio"]);
                if (Say($"{at}move {m}", want, k.Moves[m]) is { } md) return md;
            }
        }

        var paths = List(j["paths"]);
        if (paths.Length != s.Paths.Length) return "path count";
        for (int i = 0; i < paths.Length; i++)
        {
            if (Say($"path {i} fill", (string)paths[i]["fill"], s.Paths[i].Fill) is { } pd) return pd;
            if (!List(paths[i]["pts"]).Select(v => Num(v, 0)).SequenceEqual(s.Paths[i].Points)) return $"path {i} points";
            if (!(paths[i]["to"] is { } to ? List(to).Select(v => Num(v, 0)).SequenceEqual(s.Paths[i].To ?? []) : s.Paths[i].To == null)) return $"path {i} end points";
        }
        var fills = List(j["bitmaps"]);
        if (fills.Length != s.Fills.Length) return "bitmap count";
        for (int i = 0; i < fills.Length; i++)
            if (Say($"bitmap {i}", new LayoutSymbol.Fill((int)fills[i]["id"], MatrixOf(fills[i]["matrix"])), s.Fills[i]) is { } fd) return fd;
        return null;

        static JsonNode[] List(JsonNode n) => (n as JsonArray)?.ToArray() ?? [];
        // through its text, whatever number type a built layout's value has
        static float Num(JsonNode n, float none) => n == null ? none : (float)double.Parse(n.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture);
        // a colour matrix among the filters whose rows for red, green and blue are the same
        static bool? Greys(JsonNode n) => n == null ? null : List(n).Any(f => (string)f["type"] == "colorMatrix"
            && List(f["matrix"]).Select(v => Num(v, 0)).ToArray() is { Length: 20 } m && m[..5].SequenceEqual(m[5..10]) && m[..5].SequenceEqual(m[10..15]));
        static LayoutSymbol.Box? BoxOf(JsonNode n) => n == null ? null : new(Num(n["x"], 0), Num(n["y"], 0), Num(n["w"], 0), Num(n["h"], 0));
        static LayoutSymbol.Matrix MatrixOf(JsonNode n) => n == null ? LayoutSymbol.Matrix.Identity
            : new(Num(n["a"], 1), Num(n["b"], 0), Num(n["c"], 0), Num(n["d"], 1), Num(n["x"], 0), Num(n["y"], 0));
        static LayoutSymbol.Tint? TintOf(JsonNode n)
        {
            if (n == null) return null;
            float At(string what, int i, float none) => n[what] is JsonArray a ? Num(a[i], none) : none;
            return new(At("mul", 0, 1), At("mul", 1, 1), At("mul", 2, 1), At("mul", 3, 1), At("add", 0, 0), At("add", 1, 0), At("add", 2, 0), At("add", 3, 0));
        }
    }

    [Test]
    public void DamagedBodyIsRejected()
    {
        var layout = new JsonObject
        {
            ["movie"] = "probe",
            ["symbols"] = new JsonObject { ["1"] = new JsonObject { ["kind"] = "sprite", ["class"] = "A" } },
        };
        var bin = LayoutCodec.Write(layout);
        Assert.That(LayoutCodec.Diff(layout, LayoutCodec.Read(bin)), Is.Null);
        Assert.Throws<InvalidDataException>(() => LayoutCodec.Read(bin[..^1]));
        var wrongMagic = (byte[])bin.Clone();
        wrongMagic[0] ^= 1;
        Assert.Throws<InvalidDataException>(() => LayoutCodec.Read(wrongMagic));
    }

    [Test]
    public void PlainSymbolIsSharedAndAWrongOneIsRejected()
    {
        JsonObject Layout(JsonNode timeline) => new()
        {
            ["symbols"] = new JsonObject { ["7"] = new JsonObject { ["kind"] = "sprite", ["class"] = "A", ["timeline"] = timeline } },
        };
        LayoutSymbols Stored(JsonNode timeline) => LayoutSymbols.Of(LayoutCodec.Read(LayoutCodec.Write(Layout(timeline)))["symbols"]);
        var good = Stored(new JsonObject { ["frames"] = 3 });
        Assert.That(good.Read(7).Frames, Is.EqualTo(3));
        Assert.That(good.Read(7), Is.SameAs(good.Read(7)));
        Assert.That(good.Read(8), Is.Null);
        Assert.That((good.IdOf("A"), good.IdOf("B")), Is.EqualTo((7, -1)));
        // a value of another type than the layout has there
        Assert.Throws<InvalidDataException>(() => Stored(new JsonArray()).Read(7));
        Assert.Throws<InvalidDataException>(() => Stored(new JsonObject { ["frames"] = "3" }).Read(7));
        Assert.Throws<InvalidDataException>(() => Stored(new JsonObject { ["children"] = 1 }).Read(7));
    }

    /// <summary>A stored layout with a wrong byte anywhere: the symbols read as plain values, or say that the layout is damaged
    /// (the window then opens as the movie). Never another exception, an endless read or memory for a made-up count.</summary>
    [Test]
    public void AnyDamagedByteReadsOrIsRejected()
    {
        JsonNode Matrix() => new JsonObject { ["a"] = 1.5, ["b"] = 0.25, ["c"] = -0.25, ["d"] = 1.5, ["x"] = 12.05, ["y"] = -3 };
        JsonNode Color() => new JsonObject { ["mul"] = new JsonArray(1, 0.5, 0.25, 1), ["add"] = new JsonArray(0, 10, 20, 0) };
        JsonNode Filters() => new JsonArray(new JsonObject { ["type"] = "colorMatrix", ["matrix"] = new JsonArray(Enumerable.Range(0, 20).Select(i => (JsonNode)(i * 0.5)).ToArray()) });
        var layout = new JsonObject
        {
            ["movie"] = "probe",
            ["symbols"] = new JsonObject
            {
                ["1"] = new JsonObject
                {
                    ["kind"] = "shape", ["bounds"] = new JsonObject { ["x"] = 1, ["y"] = 2, ["w"] = 300.5, ["h"] = 40 },
                    ["paths"] = new JsonArray(new JsonObject { ["fill"] = "#102030", ["pts"] = new JsonArray(0, 0, 10.5, 0, 10.5, 7) }),
                    ["bitmaps"] = new JsonArray(new JsonObject { ["id"] = 5, ["matrix"] = Matrix() }),
                },
                ["2"] = new JsonObject { ["kind"] = "text", ["text"] = new JsonObject { ["font"] = "f", ["size"] = 12, ["html"] = true } },
                ["3"] = new JsonObject
                {
                    ["kind"] = "sprite", ["class"] = "A", ["scale9"] = new JsonObject { ["x"] = 1, ["y"] = 1, ["w"] = 8, ["h"] = 8 },
                    ["timeline"] = new JsonObject
                    {
                        ["frames"] = 3, ["labels"] = new JsonArray(new JsonObject { ["name"] = "over", ["frame"] = 1 }),
                        ["children"] = new JsonArray(new JsonObject
                        {
                            ["name"] = "m_a", ["class"] = "B", ["id"] = 1, ["depth"] = 2, ["first"] = 0, ["last"] = 2, ["clipDepth"] = 4, ["visible"] = false,
                            ["blend"] = 8, ["matrix"] = Matrix(), ["color"] = Color(), ["filters"] = Filters(),
                            ["moves"] = new JsonArray(new JsonObject { ["frame"] = 1, ["hasMatrix"] = true, ["matrix"] = Matrix(), ["color"] = Color(), ["visible"] = true, ["blend"] = 1, ["filters"] = Filters() }),
                        }),
                    },
                },
            },
        };
        var bin = LayoutCodec.Write(layout);
        int read = 0, rejected = 0;
        var bad = new List<string>();
        for (int at = 0; at < bin.Length; at++)
            for (int v = 0; v < 256; v++)
            {
                if (v == bin[at]) continue;
                var damaged = (byte[])bin.Clone();
                damaged[at] = (byte)v;
                try
                {
                    var symbols = LayoutSymbols.Of(LayoutCodec.Read(damaged)["symbols"]);
                    for (int id = 1; symbols != null && id <= 3; id++) symbols.Read(id);
                    symbols = LayoutSymbols.Of(LayoutCodec.Read(damaged, damaged.Length, (from, to) => damaged.AsSpan(from, to.Length).CopyTo(to), 0)["symbols"]);
                    for (int id = 1; symbols != null && id <= 3; id++) symbols.Read(id);
                    read++;
                }
                catch (InvalidDataException) { rejected++; }
                catch (Exception e) { if (bad.Count < 20) bad.Add($"byte {at} = {v}: {e.GetType().Name} {e.Message}"); }
            }
        TestContext.Out.WriteLine($"{bin.Length} bytes: {read} read, {rejected} rejected");
        Assert.That(bad, Is.Empty, string.Join("\n", bad));
        Assert.That(rejected, Is.GreaterThan(read / 100), "damage is noticed");
    }
}
