using System.Text.Json.Nodes;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Swf;
using Timeline = Ms2.Avm2.Flash.Timeline;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// A timeline move sets the object's filters, blend mode and ratio too, not only its matrix and colour transform: the player
/// applies them on each move (DisplayList::MoveDisplayObject @0x1425fa410, sfr_gfx_06c.cpp:291: SetBlendMode when the tag
/// has one, SetFilters and SetRatio always), and a goto merges each from the latest tag that set it (SourceTags::Union,
/// gfx_timelinesnapshot.h:146; SourceTags::Unpack @0x1425d8e30, sfr_gfx_05.cpp:1105). Ratio only moves a morph shape
/// (ShapeObject::SetRatio @0x142528da0, sfr_as3_19.cpp:3663).
/// </summary>
public class TimelineMoveFieldsTests
{
    static JsonArray Glow(string color) => new(new JsonObject { ["type"] = "glow", ["color"] = color, ["blurX"] = 4, ["blurY"] = 4 });

    // depth 1: a shape placed with no filters and the normal blend; frame 2 gives it a glow and the add blend, frame 4 moves
    // it (matrix only), frame 6 clears the filters and sets the normal blend, frame 8 sets the multiply blend alone.
    // depth 2: a morph shape placed at ratio 0; frames 1-9 each set ratio f/10 and nothing else.
    static JsonArray Placements()
    {
        var face = new JsonArray(
            new JsonObject { ["frame"] = 2, ["matrix"] = null, ["color"] = null, ["hasMatrix"] = false, ["filters"] = Glow("#ff0000"), ["blend"] = 8 },
            new JsonObject { ["frame"] = 4, ["matrix"] = new JsonObject { ["x"] = 4, ["y"] = 0 }, ["color"] = null, ["hasMatrix"] = true },
            new JsonObject { ["frame"] = 6, ["matrix"] = null, ["color"] = null, ["hasMatrix"] = false, ["filters"] = new JsonArray(), ["blend"] = 1 },
            new JsonObject { ["frame"] = 8, ["matrix"] = null, ["color"] = null, ["hasMatrix"] = false, ["blend"] = 3 });
        var morph = new JsonArray();
        for (int f = 1; f <= 9; f++) morph.Add(new JsonObject { ["frame"] = f, ["matrix"] = null, ["color"] = null, ["hasMatrix"] = false, ["ratio"] = f * 6554 });
        return new JsonArray(
            new JsonObject { ["id"] = 2, ["depth"] = 1, ["first"] = 0, ["hasMatrix"] = false, ["moves"] = face },
            new JsonObject { ["id"] = 3, ["depth"] = 2, ["first"] = 0, ["hasMatrix"] = false, ["ratio"] = 0, ["moves"] = morph });
    }

    static (Player P, AsMovieClip Root, AsDisplayObject Face, AsMorphShape Morph) Clip()
    {
        var layout = new JsonObject
        {
            ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 },
            ["symbols"] = new JsonObject { ["2"] = new JsonObject { ["kind"] = "shape" }, ["3"] = new JsonObject { ["kind"] = "morph" } },
            ["root"] = new JsonObject { ["frames"] = 10, ["children"] = Placements() },
        };
        var rt = new Runtime();
        var p = new Player(rt, layout);
        Runtime.Current = rt;
        Assert.That(p.Start(), Is.True);
        var root = (AsMovieClip)p.Root;
        root.stop();
        Assert.That(root.Children, Has.Count.EqualTo(2));
        return (p, root, root.Children[0], (AsMorphShape)root.Children[1]);
    }

    static string Look(AsDisplayObject face, AsMorphShape morph) =>
        $"{(face.PlaceFilters is { Count: > 0 } fl ? (string)fl[0]!["color"] : face.PlaceFilters == null ? "none" : "cleared")} {face.Blend} {morph.Ratio:0.##}";

    // frame f as playing gives it
    static readonly string[] Played = { "none normal 0", "none normal 0.1", "#ff0000 add 0.2", "#ff0000 add 0.3", "#ff0000 add 0.4",
                                        "#ff0000 add 0.5", "cleared normal 0.6", "cleared normal 0.7", "cleared multiply 0.8", "cleared multiply 0.9" };

    [Test]
    public void EachStepTakesTheFiltersBlendAndRatioItsMoveSets()
    {
        var (p, root, face, morph) = Clip();
        for (int f = 0; f < 10; f++)
        {
            p.GotoFrame(root, f);
            Assert.That(Look(face, morph), Is.EqualTo(Played[f]), $"frame {f}");
        }
    }

    [Test]
    public void AJumpForwardKeepsTheFieldsTheSkippedMovesSet()
    {
        var (_, root, face, morph) = Clip();
        root.gotoAndStop(6);                        // frame 5: no move of the shape; frame 2's glow and blend stay
        Assert.That(Look(face, morph), Is.EqualTo(Played[5]));
        root.gotoAndStop(10);                       // frame 9: frame 8 set only the blend, frame 6 cleared the filters
        Assert.That(Look(face, morph), Is.EqualTo(Played[9]));
    }

    [Test]
    public void AJumpBackRebuildsThemFromThePlacement()
    {
        var (_, root, face, morph) = Clip();
        root.gotoAndStop(10);
        root.gotoAndStop(4);                        // frame 3
        Assert.That(Look(face, morph), Is.EqualTo(Played[3]));
        root.gotoAndStop(1);                        // the placement: no filters, normal, ratio 0
        Assert.That(Look(face, morph), Is.EqualTo(Played[0]));
    }

    [Test]
    public void AScriptBlendModeStaysUntilAMoveSetsOne()
    {
        var (p, root, face, _) = Clip();
        p.GotoFrame(root, 2);
        face.blendMode = "screen";
        p.GotoFrame(root, 3);                       // no move of the shape on frame 3
        Assert.That(face.Blend, Is.EqualTo("screen"));
        p.GotoFrame(root, 4);                       // frame 4's move sets only the matrix
        Assert.That(face.Blend, Is.EqualTo("screen"));
        p.GotoFrame(root, 5);
        Assert.That(face.Blend, Is.EqualTo("screen"));
        p.GotoFrame(root, 6);                       // frame 6's move sets the normal blend
        Assert.That(face.Blend, Is.EqualTo("normal"));
        face.blendMode = "screen";
        p.GotoFrame(root, 9);                       // a jump over frame 8's multiply
        Assert.That(face.Blend, Is.EqualTo("multiply"));
    }

    [Test]
    public void AJumpBackSetsTheBlendModeAgain()
    {
        // a jump back re-places the object; a placement without a blend mode sets the normal one
        // (AvmSprite::AddDisplayObject @sfr_as3_16z.cpp:1548 on a reused object)
        var (_, root, face, morph) = Clip();
        root.gotoAndStop(4);
        face.blendMode = "screen";
        root.gotoAndStop(1);
        Assert.That(Look(face, morph), Is.EqualTo(Played[0]));
    }

    [Test]
    public void AnObjectAScriptMovedTakesNoBlendFromTheTimeline()
    {
        var (p, root, face, _) = Clip();
        p.GotoFrame(root, 3);
        face.blendMode = "screen";
        face.ScriptMoved();                         // AcceptAnimMoves cleared: MoveDisplayObject returns at once
        p.GotoFrame(root, 6);
        p.GotoFrame(root, 9);
        Assert.That(face.Blend, Is.EqualTo("screen"));
        p.GotoFrame(root, 1);
        Assert.That(face.Blend, Is.EqualTo("screen"));
    }

    [Test]
    public void TheFilterListIsTheLayoutsOwn()
    {
        var (_, root, face, _) = Clip();
        root.gotoAndStop(4);
        var first = face.PlaceFilters;
        root.gotoAndStop(5);
        root.gotoAndStop(3);
        Assert.That(face.PlaceFilters, Is.SameAs(first));
    }

    [Test]
    public void AJumpOverTheFieldsAllocatesNothing()
    {
        var (p, root, face, morph) = Clip();
        long bytes = Alloc.Least(() =>
        {
            p.GotoFrame(root, 0);
            long before = GC.GetAllocatedBytesForCurrentThread();
            p.GotoFrame(root, 3);                   // over the glow and add blend
            p.GotoFrame(root, 7);                   // over the cleared filters
            p.GotoFrame(root, 9);                   // over the blend-only move
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
        TestContext.WriteLine($"three forward jumps: {bytes} B");
        Assert.That(Look(face, morph), Is.EqualTo(Played[9]));
        Assert.That(bytes, Is.Zero);
    }

    [Test]
    public void AMovesListOutOfFrameOrderResolvesTheFieldsInListOrder()
    {
        var pl = new JsonObject
        {
            ["id"] = 2, ["depth"] = 1, ["first"] = 0, ["blend"] = 3,
            ["moves"] = new JsonArray(
                new JsonObject { ["frame"] = 3, ["hasMatrix"] = false, ["blend"] = 8, ["ratio"] = 65535 },
                new JsonObject { ["frame"] = 1, ["hasMatrix"] = false, ["blend"] = 4 }),
        };
        var tr = new Timeline.Track(pl);
        Assert.That(tr.HasExtras, Is.True);
        tr.ResolveExtras(0, out var fl, out var bl, out var r);
        Assert.That((fl, bl, r), Is.EqualTo(((JsonArray)null, "multiply", 0f)));
        tr.ResolveExtras(3, out _, out bl, out r);
        Assert.That((bl, r), Is.EqualTo(("screen", 1f)));       // frame 1's move comes later in the list
    }

    [Test]
    public void ABlendModeOutsideTheTagsRangeIsNormal()
    {
        var tr = new Timeline.Track(new JsonObject { ["first"] = 0, ["moves"] = new JsonArray(new JsonObject { ["frame"] = 1, ["hasMatrix"] = false, ["blend"] = 15 }) });
        tr.ResolveExtras(1, out _, out var bl, out _);
        Assert.That(bl, Is.EqualTo("normal"));
    }

    [Test]
    public void TheLayoutKeepsAMoveThatSetsOnlyFiltersBlendOrRatio()
    {
        var m = new SwfMovie { Signature = "GFX", Stage = new Rect(0, 0, 800, 600), FrameCount = 4 };
        m.Characters[1] = new Character { Id = 1, Kind = CharKind.Shape };
        m.Characters[2] = new Character { Id = 2, Kind = CharKind.MorphShape };
        m.Root.FrameCount = 4;
        m.Root.Frames.Add(new List<TimelineOp>
        {
            new() { Place = new Placement { Depth = 1, CharacterId = 1 } },
            new() { Place = new Placement { Depth = 2, CharacterId = 2, Ratio = 0 } },
        });
        m.Root.Frames.Add(new List<TimelineOp> { new() { Place = new Placement { Depth = 1, Move = true, Filters = new List<FilterInfo> { new("glow", "#00ff00", 2, 2) } } } });
        m.Root.Frames.Add(new List<TimelineOp> { new() { Place = new Placement { Depth = 1, Move = true, BlendMode = 8 } } });
        m.Root.Frames.Add(new List<TimelineOp> { new() { Place = new Placement { Depth = 2, Move = true, Ratio = 65535 } } });
        var ch = (JsonArray)LayoutJson.Build(m, "t")["root"]!["children"]!;
        var face = (JsonArray)ch[0]!["moves"]!;
        Assert.That(face, Has.Count.EqualTo(2));
        Assert.That((J.Iv(face[0]!["frame"]), (string)face[0]!["filters"]![0]!["color"], face[0]!.AsObject().ContainsKey("blend")), Is.EqualTo((1, "#00ff00", false)));
        Assert.That((J.Iv(face[1]!["frame"]), J.Iv(face[1]!["blend"]), face[1]!.AsObject().ContainsKey("filters"), (bool)face[1]!["hasMatrix"]!), Is.EqualTo((2, 8, false, false)));
        var morph = (JsonArray)ch[1]!["moves"]!;
        Assert.That((J.Iv(morph[0]!["frame"]), J.Iv(morph[0]!["ratio"])), Is.EqualTo((3, 65535)));
        // and the stored layout keeps them
        var back = LayoutCodec.Read(LayoutCodec.Write(LayoutJson.Build(m, "t")));
        Assert.That(J.Iv(LayoutPart.Of(back["root"])!["children"]![0]!["moves"]![1]!["blend"]), Is.EqualTo(8));
    }
}

/// <summary>
/// Every timeline move in every UI movie that sets filters, a blend mode or a ratio: played frame by frame, jumped to from
/// frame 0 and jumped back to from the last frame, the object at that depth ends with the filters, blend mode and (a morph
/// shape) ratio the movie's tags give played in order. Each sprite symbol with such a move is placed on a one-frame root.
/// Also checks the data shape <see cref="Timeline.Track.ResolveExtras"/> relies on for a step to end where a jump ends: no
/// move leaves out the filters after a move set them, and no morph move leaves out the ratio after one set it.
/// </summary>
[DataFixture]
public class TimelineMoveFieldsCensusTests
{
    static readonly string[] BlendNames = { "normal", "normal", "layer", "multiply", "screen", "lighten", "darken", "difference", "add", "subtract", "invert", "alpha", "erase", "overlay", "hardlight" };

    static string Blend(int? b) => b is int i && (uint)i < (uint)BlendNames.Length ? BlendNames[i] : "normal";

    static string Sig(List<FilterInfo> f) => f == null ? "" : string.Join("|", f.Select(x =>
        $"{x.Type} {x.Color} {Math.Round(x.BlurX, 3)} {Math.Round(x.BlurY, 3)} {x.Passes} {x.Inner} {x.Knockout}"));

    static string Sig(JsonArray f) => f == null ? "" : string.Join("|", f.Select(x =>
        $"{(string)x!["type"]} {(string)x["color"]} {J.Dv(x["blurX"])} {J.Dv(x["blurY"])} {J.I(x["passes"]) ?? 1} {(bool?)x["inner"] ?? false} {(bool?)x["knockout"] ?? false}"));

    sealed class Want { public string Filters = "", Blend = "normal"; public float Ratio; public bool Morph, Moved; }

    [Test, GameData]
    public void EveryMoveFieldReachesTheObjectSteppedOrJumped()
    {
        var packs = new PackSet(DataSets.Dir());
        int movies = 0, sprites = 0, checks = 0, filterMoves = 0, blendMoves = 0, ratioMoves = 0, rootMoves = 0, omitFilters = 0, omitRatio = 0;
        var bad = new List<string>();
        var moviesHit = new HashSet<string>();
        foreach (var e in packs.List("Resource/Gfx").Where(e => e.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e, StringComparer.Ordinal))
        {
            SwfMovie m;
            try { m = SwfMovie.Parse(packs.Read("Resource/Gfx", e)); }
            catch (FormatException) { continue; }
            var name = Path.GetFileNameWithoutExtension(e);
            // per sprite with such a move: the state after each frame's tags, for the depths whose moves set a field
            var want = new Dictionary<int, List<Dictionary<int, Want>>>();
            var timelines = new List<(int Id, Ms2.Swf.Timeline Tl)> { (0, m.Root) };
            foreach (var (id, c) in m.Characters) if (c.Timeline != null) timelines.Add((id, c.Timeline));
            foreach (var (id, tl) in timelines)
            {
                var live = new Dictionary<int, Want>();
                var perFrame = new List<Dictionary<int, Want>>();
                bool any = false;
                for (int f = 0; f < tl.Frames.Count; f++)
                {
                    foreach (var op in tl.Frames[f])
                    {
                        if (op.Place == null) { live.Remove(op.RemoveDepth); continue; }
                        var p = op.Place;
                        if (p.CharacterId != null || !live.TryGetValue(p.Depth, out var w))
                        {
                            if (p.CharacterId == null) continue;
                            live[p.Depth] = new Want
                            {
                                Filters = Sig(p.Filters), Blend = Blend(p.BlendMode), Ratio = (p.Ratio ?? 0) / 65535f,
                                Morph = m.Characters.TryGetValue(p.CharacterId.Value, out var ch) && ch.Kind == CharKind.MorphShape,
                            };
                            continue;
                        }
                        if (p.Filters == null && w.Filters.Length > 0) omitFilters++;
                        if (p.Ratio == null && w.Morph && w.Ratio != 0) omitRatio++;
                        if (p.Filters == null && p.BlendMode == null && p.Ratio == null) continue;
                        if (id == 0) { rootMoves++; continue; }      // a root timeline (two cut scenes): not placed here
                        any = true; w.Moved = true;
                        if (p.Filters != null) { filterMoves++; w.Filters = Sig(p.Filters); }
                        if (p.BlendMode != null) { blendMoves++; w.Blend = Blend(p.BlendMode); }
                        if (p.Ratio != null) { ratioMoves++; w.Ratio = p.Ratio.Value / 65535f; }
                    }
                    perFrame.Add(live.Where(kv => kv.Value.Moved).ToDictionary(kv => kv.Key, kv => new Want { Filters = kv.Value.Filters, Blend = kv.Value.Blend, Ratio = kv.Value.Ratio, Morph = kv.Value.Morph }));
                }
                if (any) want[id] = perFrame;
            }
            if (want.Count == 0) continue;
            movies++;
            var layout = LayoutJson.Build(m, name);
            var ids = want.Keys.OrderBy(x => x).ToList();
            var placed = new JsonArray();
            foreach (var id in ids) placed.Add(new JsonObject { ["id"] = id, ["depth"] = placed.Count + 1, ["first"] = 0, ["hasMatrix"] = true });
            layout["root"] = new JsonObject { ["frames"] = 1, ["children"] = placed };
            var rt = new Runtime();
            var pl = new Player(rt, layout);
            Runtime.Current = rt;
            Assert.That(pl.Start(), Is.True, name);
            var root = (AsMovieClip)pl.Root;
            for (int i = 0; i < ids.Count; i++)
            {
                if (root.Children.FirstOrDefault(c => c.Depth == i + 1) is not AsMovieClip mc) { bad.Add($"{name} symbol {ids[i]}: not placed as a movie clip"); continue; }
                sprites++;
                var frames = want[ids[i]];
                int last = Math.Min(mc.totalFrames, frames.Count) - 1;
                string Check(int f)
                {
                    foreach (var (depth, w) in frames[f])
                    {
                        var o = mc.Children.FirstOrDefault(c => c.Depth == depth);
                        if (o == null) return $"depth {depth} missing";
                        checks++;
                        string got = $"[{Sig(o.PlaceFilters)}] {o.Blend}" + (w.Morph ? $" {(o as AsMorphShape)?.Ratio:0.####}" : "");
                        string exp = $"[{w.Filters}] {w.Blend}" + (w.Morph ? $" {w.Ratio:0.####}" : "");
                        if (got != exp) return $"depth {depth}: got {got}, want {exp}";
                    }
                    return null;
                }
                pl.GotoFrame(mc, 0);
                for (int f = 1; f <= last; f++)
                {
                    pl.GotoFrame(mc, f);
                    if (frames[f].Count > 0 && Check(f) is string s) { moviesHit.Add(name); if (bad.Count < 30) bad.Add($"{name} {ids[i]} stepped to {f}: {s}"); }
                }
                for (int f = 1; f <= last; f++)
                {
                    if (frames[f].Count == 0) continue;
                    pl.GotoFrame(mc, 0); pl.GotoFrame(mc, f);
                    if (Check(f) is string s1) { moviesHit.Add(name); if (bad.Count < 30) bad.Add($"{name} {ids[i]} jumped to {f}: {s1}"); }
                    pl.GotoFrame(mc, last); pl.GotoFrame(mc, f);
                    if (Check(f) is string s2) { moviesHit.Add(name); if (bad.Count < 30) bad.Add($"{name} {ids[i]} jumped back to {f}: {s2}"); }
                }
            }
            Assert.That(rt.Errors, Is.Empty, name);
        }
        var sum = $"{DataSets.Var}: {movies} movies, {sprites} sprites, moves setting filters {filterMoves}, blend {blendMoves}, ratio {ratioMoves} "
            + $"(root timelines {rootMoves}, not placed); {checks} object checks, {bad.Count} wrong ({moviesHit.Count} movies); moves leaving out "
            + $"the filters after a move set them {omitFilters}, morph moves leaving out the ratio after one set it {omitRatio}";
        TestContext.Out.WriteLine(sum);
        Assert.That(movies, Is.GreaterThan(30));
        Assert.That(filterMoves, Is.GreaterThan(300), sum);
        Assert.That(blendMoves, Is.GreaterThan(100), sum);
        Assert.That(ratioMoves, Is.GreaterThan(1000), sum);
        Assert.That((omitFilters, omitRatio), Is.EqualTo((0, 0)), sum);
        Assert.That(bad, Is.Empty, sum);
    }
}
