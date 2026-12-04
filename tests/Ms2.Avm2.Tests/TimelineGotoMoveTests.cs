using System.Text.Json.Nodes;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Swf;
using Timeline = Ms2.Avm2.Flash.Timeline;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// A goto that skips frames gives a placed object the matrix and colour transform the skipped moves set, not only the
/// target frame's own move: Sprite::GotoFrame (@0x1425db6b0, sfr_gfx_05b.cpp:1088) applies the skipped frames as one
/// TimelineSnapshot (from frame 0 when going back), and PlaceObject2Tag::AddToTimelineSnapshot (@0x1425d5b90,
/// sfr_gfx_05.cpp:161) merges each move into it with Tags.Union, so a move that leaves a field out keeps the earlier one.
/// </summary>
public class TimelineGotoMoveTests
{
    static JsonObject Col(double a) => new() { ["mul"] = new JsonArray(1, 1, 1, a), ["add"] = new JsonArray(0, 0, 0, 0) };
    static JsonObject At(double y) => new() { ["x"] = 7, ["y"] = y };

    // one shape at depth 1, placed at frame 0 at alpha 0 and y 44; frames 1-9 fade it in (matrix and colour), frames 10-14
    // move it (matrix only), frame 15 sets only a colour (no matrix), frames 16-19 fade it out (colour only)
    static JsonObject Placement()
    {
        var mv = new JsonArray();
        for (int f = 1; f <= 9; f++) mv.Add(new JsonObject { ["frame"] = f, ["matrix"] = At(44 - f * 4), ["color"] = Col(f / 9.0), ["hasMatrix"] = true });
        for (int f = 10; f <= 14; f++) mv.Add(new JsonObject { ["frame"] = f, ["matrix"] = At(f), ["color"] = null, ["hasMatrix"] = true });
        mv.Add(new JsonObject { ["frame"] = 15, ["matrix"] = null, ["color"] = Col(0.5), ["hasMatrix"] = false });
        for (int f = 16; f <= 19; f++) mv.Add(new JsonObject { ["frame"] = f, ["matrix"] = null, ["color"] = Col((19 - f) / 4.0), ["hasMatrix"] = false });
        return new JsonObject { ["id"] = 2, ["depth"] = 1, ["first"] = 0, ["matrix"] = At(44), ["hasMatrix"] = true, ["color"] = Col(0), ["moves"] = mv };
    }

    static (Player P, AsMovieClip Root, AsDisplayObject Face) Clip()
    {
        var layout = new JsonObject
        {
            ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 },
            ["symbols"] = new JsonObject { ["2"] = new JsonObject { ["kind"] = "shape" } },
            ["root"] = new JsonObject { ["frames"] = 20, ["children"] = new JsonArray(Placement()) },
        };
        var rt = new Runtime();
        var p = new Player(rt, layout);
        Runtime.Current = rt;
        Assert.That(p.Start(), Is.True);
        var root = (AsMovieClip)p.Root;
        root.stop();
        Assert.That(root.Children, Has.Count.EqualTo(1));
        return (p, root, root.Children[0]);
    }

    [Test]
    public void AJumpForwardKeepsTheColourTheSkippedMovesSet()
    {
        var (_, root, face) = Clip();
        Assert.That((face.Color.Am, face.Matrix.Ty), Is.EqualTo((0.0, 44.0)));
        root.gotoAndStop(15);                       // frame 14: its move sets only the matrix
        Assert.That(root.Frame, Is.EqualTo(14));
        Assert.That((face.Color.Am, face.Matrix.Ty), Is.EqualTo((1.0, 14.0)));
    }

    [Test]
    public void AJumpFromTheMiddleOfTheFadeEndsLikePlayingThrough()
    {
        var (p, root, face) = Clip();
        root.play();
        for (int i = 0; i < 4; i++) p.Tick();
        Assert.That(root.Frame, Is.EqualTo(4));
        root.gotoAndStop(13);                       // frame 12
        Assert.That((face.Color.Am, face.Matrix.Ty), Is.EqualTo((1.0, 12.0)));
    }

    [Test]
    public void AMoveWithoutAMatrixKeepsTheMatrixAnEarlierSkippedMoveSet()
    {
        var (_, root, face) = Clip();
        root.gotoAndStop(16);                       // frame 15: colour only
        Assert.That((face.Color.Am, face.Matrix.Ty), Is.EqualTo((0.5, 14.0)));
    }

    [Test]
    public void AJumpBackRebuildsFromThePlacement()
    {
        var (_, root, face) = Clip();
        root.gotoAndStop(20);                       // faded out
        Assert.That((face.Color.Am, face.Matrix.Ty), Is.EqualTo((0.0, 14.0)));
        root.gotoAndStop(15);                       // back to frame 14
        Assert.That((face.Color.Am, face.Matrix.Ty), Is.EqualTo((1.0, 14.0)));
        root.gotoAndStop(1);                        // back to the placement
        Assert.That((face.Color.Am, face.Matrix.Ty), Is.EqualTo((0.0, 44.0)));
    }

    [Test]
    public void AScriptSetColourIsNotTakenBackByAJump()
    {
        var (_, root, face) = Clip();
        face.ScriptColored();
        root.gotoAndStop(15);
        Assert.That((face.Color.Am, face.Matrix.Ty), Is.EqualTo((0.0, 14.0)));
    }

    [Test]
    public void AJumpAllocatesNothing()
    {
        var (p, root, face) = Clip();
        long bytes = Alloc.Least(() =>
        {
            // forward jumps only: a backward jump rebuilds the clip, and that rebuild allocated before Track.Resolve too
            p.GotoFrame(root, 0);
            long before = GC.GetAllocatedBytesForCurrentThread();
            p.GotoFrame(root, 3);
            p.GotoFrame(root, 12);                  // over the matrix-only moves
            p.GotoFrame(root, 17);                  // over the colour-only moves
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
        TestContext.WriteLine($"three forward jumps: {bytes} B");
        Assert.That((face.Color.Am, face.Matrix.Ty), Is.EqualTo((0.5, 14.0)));
        Assert.That(bytes, Is.Zero);
    }

    [Test]
    public void AMovesListOutOfFrameOrderResolvesInListOrder()
    {
        var pl = new JsonObject
        {
            ["id"] = 2, ["depth"] = 1, ["first"] = 0, ["color"] = Col(0),
            ["moves"] = new JsonArray(
                new JsonObject { ["frame"] = 3, ["matrix"] = At(3), ["color"] = Col(0.25), ["hasMatrix"] = true },
                new JsonObject { ["frame"] = 1, ["matrix"] = At(1), ["color"] = null, ["hasMatrix"] = true },
                new JsonObject { ["frame"] = 5, ["matrix"] = null, ["color"] = null, ["hasMatrix"] = false }),
        };
        var tr = new Timeline.Track(pl);
        Assert.That(tr.Resolve(0, out _, out _), Is.False);
        Assert.That(tr.Resolve(2, out var m, out var c), Is.True);
        Assert.That((m?.Ty, c.Am), Is.EqualTo(((double?)1, 0.0)));
        Assert.That(tr.Resolve(5, out m, out c), Is.True);
        Assert.That((m?.Ty, c.Am), Is.EqualTo(((double?)1, 0.25)));      // frame 1's move comes later in the list
    }
}

/// <summary>
/// Every placement with moves in every timeline of every UI movie: the state <see cref="Timeline.Track.Resolve"/> gives at each
/// frame is the one the moves give played one after another from the placement (each field from the latest move that sets it).
/// Counts the label targets where the target frame's own move alone would differ (the goto shape this fixes).
/// </summary>
[DataFixture]
public class TimelineGotoMoveCensusTests
{
    [Test, GameData]
    public void EveryTrackResolvesLikeItsMovesPlayedInOrder()
    {
        var packs = new PackSet(DataSets.Dir());
        int movies = 0, tracks = 0, frames = 0, labelTargets = 0, ownMoveDiffers = 0;
        var moviesHit = new HashSet<string>();
        var bad = new List<string>();
        foreach (var e in packs.List("Resource/Gfx").Where(e => e.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e, StringComparer.Ordinal))
        {
            SwfMovie m;
            try { m = SwfMovie.Parse(packs.Read("Resource/Gfx", e)); }
            catch (FormatException) { continue; }   // a pack-reader limitation (fonts_kr.gfx)
            movies++;
            var name = Path.GetFileNameWithoutExtension(e);
            var layout = LayoutJson.Build(m, name);
            var timelines = new List<(string Where, JsonObject Tl)> { ("root", layout["root"] as JsonObject) };
            if (layout["symbols"] is JsonObject syms)
                foreach (var (id, s) in syms)
                    if (s?["timeline"] is JsonObject tl) timelines.Add((id, tl));
            foreach (var (where, tl) in timelines)
            {
                if (tl?["children"] is not JsonArray ch) continue;
                int count = J.Iv(tl["frames"]);
                var labels = (tl["labels"] as JsonArray)?.Select(l => J.Iv(l!["frame"])).ToHashSet() ?? new HashSet<int>();
                foreach (JsonObject pl in ch.Cast<JsonObject>())
                {
                    if (pl["moves"] is not JsonArray mv) continue;
                    tracks++;
                    var tr = new Timeline.Track(pl);
                    int last = Math.Min(tr.Last, count - 1);
                    for (int f = tr.First; f <= last; f++)
                    {
                        frames++;
                        // played in order: the placement, then each move up to f in list order
                        Mat? wm = PlaceMatrix(pl);
                        Cx wc = SymbolScope.Color(pl["color"]);
                        bool any = false;
                        JsonObject own = null;
                        foreach (JsonObject x in mv.Cast<JsonObject>())
                        {
                            if (J.Iv(x["frame"]) > f) continue;
                            any = true; own = x;
                            if ((bool?)x["hasMatrix"] != false) wm = SymbolScope.Matrix(x["matrix"]);
                            if (x["color"] is JsonObject xc) wc = SymbolScope.Color(xc);
                        }
                        bool got = tr.Resolve(f, out var gm, out var gc);
                        if (got != any || (got && (!Same(gm, wm) || gc != wc)))
                        {
                            if (bad.Count < 40) bad.Add($"{name} {where} depth {pl["depth"]} frame {f}: resolved {got} {gm} {gc}, played {any} {wm} {wc}");
                            continue;
                        }
                        if (!any || !labels.Contains(f) || f == tr.First) continue;
                        labelTargets++;
                        // a jump to f from the placement's state, taking only f's own move
                        bool ownSetsM = (bool?)own!["hasMatrix"] != false, ownSetsC = own["color"] is JsonObject;
                        if ((!ownSetsC && wc != SymbolScope.Color(pl["color"])) || (!ownSetsM && !Same(wm, PlaceMatrix(pl))))
                        { ownMoveDiffers++; moviesHit.Add(name); }
                    }
                }
            }
        }
        var sum = $"{DataSets.Var}: {movies} movies, {tracks} tracks with moves, {frames} frames resolved; {labelTargets} label targets, "
            + $"{ownMoveDiffers} of them where the target frame's own move leaves a field an earlier move set ({moviesHit.Count} movies)";
        TestContext.Out.WriteLine(sum);
        Assert.That(movies, Is.GreaterThan(400));
        Assert.That(bad, Is.Empty, sum);
    }

    static bool Same(Mat? a, Mat? b) => a.HasValue == b.HasValue && (!a.HasValue || a.Value.Equals(b.Value));

    static Mat? PlaceMatrix(JsonObject pl) => pl["matrix"] is JsonObject pm ? SymbolScope.Matrix(pm) : (bool?)pl["hasMatrix"] == true ? Mat.Identity : null;
}

/// <summary>
/// Every labelled timeline of every UI movie, on the real goto path: a jump to a label (forward from frame 0, and back from
/// the last frame) leaves the clip's children with the matrix, colour transform, visibility, filters, blend mode and (a morph
/// shape) ratio that playing the frames one by one gives. That is the client's rule: Sprite::GotoFrame (@0x1425db6b0, sfr_gfx_05b.cpp:1088) applies the skipped
/// frames as one snapshot merged field by field (rebuilt from frame 0 when going back), the same state the frames give
/// played in order. Every labelled sprite symbol of a movie is placed on a one-frame root, so library movies such as
/// component_v1 are covered too.
/// </summary>
[DataFixture]
public class TimelineGotoJumpCensusTests
{
    [Test, GameData]
    public void AJumpToEveryLabelEndsWhereSteppingThereEnds()
    {
        var packs = new PackSet(DataSets.Dir());
        int movies = 0, labels = 0, differ = 0;
        var bad = new List<string>();
        var moviesHit = new HashSet<string>();
        foreach (var e in packs.List("Resource/Gfx").Where(e => e.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e, StringComparer.Ordinal))
        {
            SwfMovie m;
            try { m = SwfMovie.Parse(packs.Read("Resource/Gfx", e)); }
            catch (FormatException) { continue; }
            var name = Path.GetFileNameWithoutExtension(e);
            var layout = LayoutJson.Build(m, name);
            if (layout["symbols"] is not JsonObject syms) continue;
            var placed = new JsonArray();
            foreach (var (id, s) in syms)
                if (s?["timeline"] is JsonObject tl && tl["labels"] is JsonArray { Count: > 0 })
                    placed.Add(new JsonObject { ["id"] = int.Parse(id), ["depth"] = placed.Count + 1, ["first"] = 0, ["hasMatrix"] = true });
            if (placed.Count == 0) continue;
            layout["root"] = new JsonObject { ["frames"] = 1, ["children"] = placed };
            movies++;
            var rt = new Runtime();
            var p = new Player(rt, layout);
            Runtime.Current = rt;
            Assert.That(p.Start(), Is.True, name);
            var clips = new List<AsMovieClip>();
            void Walk(AsDisplayObject d)
            {
                if (d is AsMovieClip mc && mc.TL is { Labels.Count: > 0 }) clips.Add(mc);
                if (d is AsContainer c) foreach (var k in c.Children) Walk(k);
            }
            Walk(p.Root);
            foreach (var mc in clips)
            {
                int last = mc.totalFrames - 1;
                foreach (var (f, label) in mc.TL.Labels)
                {
                    if (f <= 0 || f > last) continue;
                    labels++;
                    p.GotoFrame(mc, 0);
                    for (int i = 1; i <= f; i++) p.GotoFrame(mc, i);
                    var step = State(mc);
                    p.GotoFrame(mc, 0);
                    p.GotoFrame(mc, f);
                    var forward = State(mc);
                    p.GotoFrame(mc, last);
                    p.GotoFrame(mc, f);
                    var back = State(mc);
                    if (forward == step && back == step) continue;
                    differ++;
                    moviesHit.Add(name);
                    if (bad.Count < 20) bad.Add($"{name} {mc.name} '{label}' frame {f}: stepped [{step}] forward [{(forward == step ? "same" : forward)}] back [{(back == step ? "same" : back)}]");
                }
            }
            Assert.That(rt.Errors, Is.Empty, name);
        }
        var sum = $"{DataSets.Var}: {movies} movies, {labels} label jumps, {differ} differ from stepping ({moviesHit.Count} movies)";
        TestContext.Out.WriteLine(sum);
        Assert.That(movies, Is.GreaterThan(250));
        Assert.That(labels, Is.GreaterThan(10000));
        Assert.That(bad, Is.Empty, sum);
    }

    static string State(AsMovieClip mc) => string.Join("; ", mc.Children.OrderBy(c => c.Depth).Select(c =>
        $"{c.Depth} {c.name} {c.Matrix.A:R} {c.Matrix.B:R} {c.Matrix.C:R} {c.Matrix.D:R} {c.Matrix.Tx:R} {c.Matrix.Ty:R} {c.Color} {c.visible} "
        + $"{c.PlaceFilters?.ToJsonString()} {c.Blend} {(c as AsMorphShape)?.Ratio:R}"));
}
