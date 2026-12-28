using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot.Net;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/effect_replay.tscn, game data) of every nif the effect files play: a finished effect played again
/// (EffectPool) draws what one just built draws, particles included. Each nif is played once and disturbed (faded, dimmed, scaled
/// by 7 and mirrored, put in another opacity group, hidden, not processed, cut off on the way), then again to its own end, and
/// after each of the two the next play is compared with a new effect at several steps: place, visibility and every material and
/// instance value of its meshes and of its particles' clones, its shadow and glow twins, its lights, and the particles' quads.
/// The shaders of a mirrored placement that many meshes take must be among the ones made ready ahead (PlayShaders).
/// Both get the same random stream, which a kept effect otherwise takes on from its last play.
/// MS2_REPLAY_ONLY=text takes only the nifs whose path has it; MS2_REPLAY_PART=i/n every n-th from the i-th (0 to n-1), so that
/// n processes share the list (one alone takes about five minutes).
/// MS2_REPLAY_PICTURES=1, in a window: the ones named are drawn instead, played again beside new, and every picture must be the
/// same; MS2_REPLAY_SHOTS=folder keeps the fullest picture of each, again on the left and new on the right. Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when all hold, else 1.
/// </summary>
public partial class EffectReplayCheck : Node3D
{
    const int Seed = 4711;
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly float[] Steps = { 0f, 1 / 60f, 1 / 60f, 1 / 30f, 0.05f, 0.05f, 0.1f, 0.1f, 0.2f, 0.2f, 0.3f };
    static FieldInfo F(Type t, string name) => t.GetField(name, Any) ?? throw new MissingFieldException(t.Name, name);
    static readonly Type Fx = typeof(EffectInstance);
    static readonly FieldInfo Rng = F(Fx, "rng"), Turbulence = F(Fx, "turbulence"), Systems = F(Fx, "systems"), Meshes = F(Fx, "meshes");
    static readonly Dictionary<Shader, (StringName Name, string Text)[]> uniforms = new();

    readonly List<(string Row, GeometryInstance3D Node)> drawnAs = new();   // what the last Drawn read, unsorted
    int fails, nifs, compared, meshRows, cloneRows, quadRows, unread;
    readonly Dictionary<string, int> causes = new();

    public override void _Ready() => _ = Checked();

    async System.Threading.Tasks.Task Checked()
    {
        try { if (System.Environment.GetEnvironmentVariable("MS2_REPLAY_PICTURES") == "1") await Pictures(); else Run(); }
        catch (Exception e) { fails++; GD.PrintErr($"effect replay: FAIL {e}"); }
        GD.Print(fails == 0 ? "effect replay: PASS" : $"effect replay: FAIL ({fails})");
        GetTree().Quit(fails == 0 ? 0 : 1);
    }

    static string N(float f) => (Mathf.Abs(f) < 0.0005f ? 0f : f).ToString("0.###", CultureInfo.InvariantCulture);
    static void Add(StringBuilder s, in Vector3 v) => s.Append(N(v.X)).Append(',').Append(N(v.Y)).Append(',').Append(N(v.Z)).Append(' ');
    static void Add(StringBuilder s, in Transform3D w) { Add(s, w.Basis.X); Add(s, w.Basis.Y); Add(s, w.Basis.Z); Add(s, w.Origin); }

    static void Values(StringBuilder row, ShaderMaterial s)
    {
        if (!uniforms.TryGetValue(s.Shader, out var names))
        {
            var list = new List<(StringName, string)>();
            foreach (var p in s.Shader.GetShaderUniformList()) { string n = (string)p.AsGodotDictionary()["name"]; list.Add((n, n)); }
            uniforms[s.Shader] = names = list.ToArray();
        }
        row.Append(" shader=").Append(s.Shader.GetInstanceId()).Append(" order=").Append(s.RenderPriority);
        foreach (var (name, text) in names)
        {
            using var v = s.GetShaderParameter(name);
            if (v.VariantType == Variant.Type.Nil && text == "fx_opacity_group") { row.Append(" fx_opacity_group=0"); continue; }   // the shader's own default
            switch (v.VariantType)
            {
                case Variant.Type.Nil: break;
                case Variant.Type.Float: row.Append(' ').Append(text).Append('=').Append(N((float)v)); break;
                case Variant.Type.Object: row.Append(' ').Append(text).Append('=').Append(v.AsGodotObject() is { } o ? o.GetInstanceId() : 0); break;
                default: row.Append(' ').Append(text).Append('=').Append(v.ToString()); break;
            }
        }
    }

    /// <summary>The values a clone that shares its material has on its instance (the engine's dummy renderer keeps none, so the
    /// state they are written from).</summary>
    static void State(StringBuilder row, object ms)
    {
        var t = ms.GetType();
        foreach (var name in new[] { "LastTint", "LastAmb", "LastDif", "LastSpec", "LastAlpha" }) row.Append(' ').Append(name).Append('=').Append(F(t, name).GetValue(ms));
        foreach (var r in (Vector3[])F(t, "LastRows").GetValue(ms)) { row.Append(' '); Add(row, r); }
    }

    /// <summary>What an effect draws now, a row for each thing shown, sorted: an effect played again may have its particles'
    /// clones in another order, and hidden ones more.</summary>
    List<string> Drawn(EffectInstance fx, bool count)
    {
        var rows = new List<string>();
        drawnAs.Clear();
        var shared = new Dictionary<ulong, object>();
        foreach (var ps in (IEnumerable)Systems.GetValue(fx))
            if (F(ps.GetType(), "Clones").GetValue(ps) is IEnumerable clones)
                foreach (var cl in clones)
                    if (cl != null)
                        foreach (var ms in (IEnumerable)F(cl.GetType(), "Meshes").GetValue(cl))
                            shared[((Node)F(ms.GetType(), "Node").GetValue(ms)).GetInstanceId()] = ms;
        void Walk(Node n)
        {
            if (n is Node3D { Visible: false }) return;
            var row = new StringBuilder();
            switch (n)
            {
                case MeshInstance3D m:
                    row.Append("mesh ").Append(m.Mesh?.GetInstanceId() ?? 0).Append(" layers=").Append(m.Layers).Append(" cast=").Append((int)m.CastShadow).Append(' ');
                    Add(row, m.GlobalTransform);
                    if (m.MaterialOverride is ShaderMaterial s) Values(row, s);
                    if (shared.TryGetValue(m.GetInstanceId(), out var ms)) { if (F(ms.GetType(), "Each").GetValue(ms) != null) State(row, ms); if (count) cloneRows++; }
                    else if (count) meshRows++;
                    break;
                case MultiMeshInstance3D q:
                    int live = q.Multimesh.VisibleInstanceCount;
                    if (live == 0) break;
                    row.Append("quads ").Append(live).Append(' ');
                    Add(row, q.GlobalTransform);
                    if (q.Multimesh.Mesh.SurfaceGetMaterial(0) is ShaderMaterial sq) Values(row, sq);
                    var buf = q.Multimesh.Buffer;
                    int floats = Math.Min(buf.Length, live * 20);
                    if (floats == 0) unread++;
                    row.Append(" quads:");
                    for (int i = 0; i < floats; i++) row.Append(' ').Append(N(buf[i]));
                    if (count) quadRows += live;
                    break;
                case Light3D l:
                    row.Append("light ").Append(l.LightColor).Append(' ').Append(N(l.LightEnergy)).Append(l.ShadowEnabled ? " shadow " : " ");
                    Add(row, l.GlobalTransform);
                    break;
            }
            if (row.Length > 0) { rows.Add(row.ToString()); if (n is GeometryInstance3D g) drawnAs.Add((rows[^1], g)); }
            for (int i = 0; i < n.GetChildCount(); i++) Walk(n.GetChild(i));
        }
        Walk(fx);
        rows.Sort(StringComparer.Ordinal);
        return rows;
    }

    static string Entry(EffectPart p) => string.IsNullOrEmpty(p.FilePath) ? null : p.FilePath.Replace('\\', '/').ToLowerInvariant();

    static void Reseed(EffectInstance fx)
    {
        Rng.SetValue(fx, new Random(Seed));
        Turbulence.SetValue(fx, ParticleForces.RandomState(Seed));
    }

    static string Differs(string a, string b)
    {
        string[] x = a.Split(' '), y = b.Split(' ');
        var d = new List<string>();
        for (int i = 0; i < Math.Max(x.Length, y.Length) && d.Count < 6; i++)
            if (x.ElementAtOrDefault(i) != y.ElementAtOrDefault(i)) d.Add($"[{i}] {x.ElementAtOrDefault(i)} new {y.ElementAtOrDefault(i)}");
        return $"{x[0]}, {string.Join("; ", d)}";
    }

    /// <summary>The rows <paramref name="a"/> has more often than <paramref name="b"/>.</summary>
    static IEnumerable<string> More(List<string> a, List<string> b) => a.GroupBy(r => r).Where(g => g.Count() > b.Count(r => r == g.Key)).Select(g => $"{g.Count()} x {g.Key}");

    void Fail(string nif, string play, string what)
    {
        fails++;
        string cause = what.Split(':')[0];
        causes[cause] = causes.GetValueOrDefault(cause) + 1;
        if (causes[cause] <= 40) GD.PrintErr($"effect replay: FAIL {nif} ({play}): {what}");
    }

    static (PackSet, ModelBuilder, SortedDictionary<string, EffectPart>, string) Plays()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var table = EffectTable.For(packs);
        string only = System.Environment.GetEnvironmentVariable("MS2_REPLAY_ONLY");
        // each nif with each lighting and shadow it is played with
        var plays = new SortedDictionary<string, EffectPart>(StringComparer.Ordinal);
        foreach (var e in packs.List("Xml"))
        {
            if (!e.StartsWith("effect/", StringComparison.OrdinalIgnoreCase) || !e.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var p in table.Get(e["effect/".Length..]) ?? new List<EffectPart>())
                if (p.Type == "nif" && Entry(p) is { } entry && (string.IsNullOrEmpty(only) || entry.Contains(only, StringComparison.OrdinalIgnoreCase)))
                    plays.TryAdd($"{entry} light={p.UseLighting} shadow={p.UseShadow}", p);
        }
        return (packs, builder, plays, only);
    }

    /// <summary>A play cut off half way, with everything on it that a caller may change.</summary>
    static void Disturb(EffectInstance old)
    {
        foreach (var dt in new[] { 0.05f, 0.1f, 0.1f }) if (!old.Finished) old._Process(dt);
        if (!old.Finished)
        {
            old.Scale = new Vector3(-7, 7, 7); old.SetOpacityGroup(EffectOpacityGroup.Party); old.ExternalAlpha = 0.3f; old.StartFadeOut(0.5f);
            for (int i = 0; i < 2 && !old.Finished; i++) old._Process(0.1);
            if (!old.Finished) { old.OwnShown = false; old.OutOfRange = true; old.Stopped = true; old.Visible = false; old.ProcessMode = ProcessModeEnum.Disabled; old.Stop(); }
        }
    }

    async System.Threading.Tasks.Task Pictures()
    {
        var (packs, builder, plays, only) = Plays();
        string shots = System.Environment.GetEnvironmentVariable("MS2_REPLAY_SHOTS");
        var views = new SubViewport[2];
        for (int k = 0; k < 2; k++)
        {
            views[k] = new SubViewport { Size = new Vector2I(480, 360), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
            AddChild(views[k]);
            using var env = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.35f, 0.3f, 0.45f) };
            // every layer: colour, glow mask, haze
            views[k].AddChild(new Camera3D { Current = true, Position = new Vector3(0, 500, 800), RotationDegrees = new Vector3(-28, 0, 0), Far = 20000, CullMask = 0xFFFFF, Environment = env });
            // one transparent thing in each at all times, as in a field: the renderer rounds the background once more as soon as
            // there is one, and a system played again counts from the start (its box is known), a new one from its first particle
            views[k].AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(4, 4) }, Position = new Vector3(0, 0, -900), MaterialOverride = new StandardMaterial3D { Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(1, 1, 1, 0.5f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded } });
        }
        int pictures = 0, different = 0, blank = 0;
        foreach (var (nif, part) in plays)
        {
            var scene = CombatLayer.SharedScene(packs, builder, Entry(part), NifCache.CacheClass.DependTime, null, "check");
            if (scene == null || scene.Meshes.Count == 0 && scene.Systems.Count == 0) continue;
            part.MyReferCount = part.OtherReferCount = 0;
            nifs++;
            EffectPool pool = new(), none = new(); AddChild(pool); AddChild(none);
            EffectInstance Play(EffectPool from, int view)
            {
                var fx = from.For(part, EffectOwner.KindMyPc, scene, builder, part.Duration, false, EffectOpacityGroup.Full, Seed);
                fx.ProcessMode = ProcessModeEnum.Disabled; views[view].AddChild(fx);
                return fx;
            }
            var old = Play(pool, 0);
            Disturb(old);
            if (pool.Count != 1) { Fail(nif, "picture", $"not kept: {pool.Count}"); old.Free(); pool.Free(); none.Free(); continue; }
            Reseed(old);
            EffectInstance again = Play(pool, 0), made = Play(none, 1);
            if (again != old) Fail(nif, "picture", "not played again");
            bool any = false, off = false; int most = 0;
            for (int s = 0; s < Steps.Length && !again.Finished && !made.Finished; s++)
            {
                again._Process(Steps[s]); made._Process(Steps[s]);
                if (again.Finished || made.Finished) break;
                // things at exactly the same depth have no order of their own in the renderer: each gets one, by what it draws
                Order(again); Order(made);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var a = views[0].GetTexture().GetImage(); using var b = views[1].GetTexture().GetImage();
                byte[] x = a.GetData(), y = b.GetData();
                pictures++;
                int drawn = 0;
                for (int j = 4; j < y.Length; j++) if (y[j] != y[j & 3]) drawn++;
                any |= drawn > 0;
                bool same = x.AsSpan().SequenceEqual(y);
                if (!same) { different++; if (!off) Fail(nif, "picture", $"differs: step {s}: {x.Zip(y).Count(p => p.First != p.Second)} values, at most by {x.Zip(y).Max(p => Math.Abs(p.First - p.Second))}; corner {x[0]},{x[1]},{x[2]} new {y[0]},{y[1]},{y[2]}; objects {Objects(views[0])} new {Objects(views[1])}"); }
                if (string.IsNullOrEmpty(shots) || off || same && drawn <= most) { off |= !same; continue; }
                (most, off) = (drawn, off || !same);
                using var both = Image.CreateEmpty(960, 360, false, a.GetFormat());
                both.BlitRect(a, new Rect2I(0, 0, 480, 360), Vector2I.Zero); both.BlitRect(b, new Rect2I(0, 0, 480, 360), new Vector2I(480, 0));
                both.SavePng(shots.PathJoin(nif.Split(' ')[0].GetFile().GetBaseName() + ".png"));
            }
            if (!any) blank++;
            foreach (var fx in new[] { again, made }) if (IsInstanceValid(fx) && fx.GetParent() is SubViewport) fx.Free();
            pool.Free(); none.Free();
        }
        GD.Print($"effect replay: {nifs} nifs, {pictures} pictures played again and new, {different} different, {blank} nifs that showed nothing");
        if (nifs == 0 || blank == nifs) { fails++; GD.PrintErr($"effect replay: FAIL nothing drawn for *{only}*"); }
    }

    static int Objects(SubViewport v) => RenderingServer.ViewportGetRenderInfo(v.GetViewportRid(), RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.ObjectsInFrame);

    void Order(EffectInstance fx)
    {
        Drawn(fx, false);
        int at = 0;
        foreach (var (_, node) in drawnAs.OrderBy(d => d.Row, StringComparer.Ordinal)) node.SortingOffset = ++at * 0.002f;
    }

    void Run()
    {
        var (packs, builder, plays, only) = Plays();
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        PlayShaders.Finish();
        GD.Print($"effect replay: the shaders any field needs ready in {System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds:0} ms");
        var turned = new SortedDictionary<string, int>(StringComparer.Ordinal);
        Vector3 place = new(100, 20, 5);
        var host = new Node3D { ProcessMode = ProcessModeEnum.Disabled }; AddChild(host);
        int at = 0, share = 0, shares = 1;
        if (System.Environment.GetEnvironmentVariable("MS2_REPLAY_PART")?.Split('/') is { Length: 2 } of) { share = int.Parse(of[0], CultureInfo.InvariantCulture); shares = int.Parse(of[1], CultureInfo.InvariantCulture); }
        foreach (var (nif, part) in plays)
        {
            if (at++ % shares != share) continue;
            string entry = Entry(part);
            var scene = CombatLayer.SharedScene(packs, builder, entry, NifCache.CacheClass.DependTime, null, "check");
            if (scene == null || scene.Meshes.Count == 0 && scene.Systems.Count == 0) continue;
            var (mine, others) = (part.MyReferCount, part.OtherReferCount);
            part.MyReferCount = part.OtherReferCount = 0;
            var pool = new EffectPool(); AddChild(pool);
            nifs++;
            foreach (var form in EffectInstance.MirroredNotReady(scene)) turned[form] = turned.GetValueOrDefault(form) + 1;
            EffectInstance Play(EffectPool from, Vector3 at, float delay)
            {
                var fx = from.For(part, EffectOwner.KindMyPc, scene, builder, part.Duration, false, EffectOpacityGroup.Full, Seed);
                fx.Position = at; fx.Delay = delay;
                host.AddChild(fx);
                return fx;
            }
            var old = Play(pool, new Vector3(-300, 40, 0), 0);
            Disturb(old);
            foreach (var play in new[] { "after a cut", "after its end" })
            {
                if (pool.Count != 1) { Fail(nif, play, $"not kept: {pool.Count}"); break; }
                Reseed(old);
                var again = Play(pool, place, 0);
                if (again != old) { Fail(nif, play, "not played again"); again.Free(); break; }
                var none = new EffectPool(); AddChild(none);
                var made = Play(none, place, 0);
                if (again.ProcessMode != made.ProcessMode || again.OwnShown != made.OwnShown || again.OutOfRange != made.OutOfRange || again.Stopped != made.Stopped)
                    Fail(nif, play, $"run state: {again.ProcessMode} {again.OwnShown} {again.OutOfRange} {again.Stopped}, new {made.ProcessMode} {made.OwnShown} {made.OutOfRange} {made.Stopped}");
                for (int s = 0; s < Steps.Length; s++)
                {
                    again._Process(Steps[s]); made._Process(Steps[s]);
                    if (again.Finished != made.Finished) { Fail(nif, play, $"end: step {s}: {again.Finished}, new {made.Finished}"); break; }
                    if (made.Finished) break;
                    compared++;
                    List<string> x = Drawn(again, false), y = Drawn(made, true);
                    if (x.Count != y.Count) { Fail(nif, play, $"rows: step {s}: {x.Count} things drawn, new {y.Count}; {string.Concat(More(x, y).Take(2).Select(r => "\n  again: " + (r.Length > 400 ? r[..400] : r)))}{string.Concat(More(y, x).Take(2).Select(r => "\n  new: " + (r.Length > 400 ? r[..400] : r)))}"); break; }
                    int bad = Enumerable.Range(0, x.Count).FirstOrDefault(k => x[k] != y[k], -1);
                    if (bad >= 0) { Fail(nif, play, $"draws: step {s}: {Differs(x[bad], y[bad])}"); break; }
                }
                none.Free();
                if (IsInstanceValid(made) && made.GetParent() != null) made.Free();
                for (int i = 0; i < 40 && !again.Finished; i++) again._Process(0.25);
                if (!again.Finished) again.Stop();
            }
            pool.Free();
            (part.MyReferCount, part.OtherReferCount) = (mine, others);
            for (int c = host.GetChildCount() - 1; c >= 0; c--) host.GetChild(c).Free();
            if (nifs % 500 == 0) GD.Print($"effect replay: {nifs} of {plays.Count} nifs, {fails} fail");
        }
        GD.Print($"effect replay: {nifs} nifs, {compared} steps: {meshRows} meshes, {cloneRows} particle meshes, {quadRows} quads the same as of a new effect");
        // the hundred is of the whole data: a part of it only lists them
        foreach (var (form, n) in turned)
            if (shares == 1 && n >= 100 && !form.Contains("technique") && !form.Contains("morph") || form.StartsWith("plain [", StringComparison.Ordinal)) { fails++; GD.PrintErr($"effect replay: FAIL {n} meshes on a mirrored node make a shader in play: {form}"); }
            else GD.Print($"effect replay: {n} meshes on a mirrored node make: {form}");
        foreach (var (cause, n) in causes) GD.Print($"effect replay: {n} fail by {cause}");
        if (string.IsNullOrEmpty(only) && (nifs * shares < 5000 || meshRows < 1000 || cloneRows < 100 || quadRows < 1000 || unread > 0)) { fails++; GD.PrintErr($"effect replay: FAIL too little compared ({unread} quad buffers unread)"); }
    }
}
