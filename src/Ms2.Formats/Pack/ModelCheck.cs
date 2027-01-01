using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.World;

namespace Ms2.Formats.Pack;

/// <summary>
/// Whether a model, sequence or kfm file of a server's pack is one the game can draw. The game's own readers read it as they will in play,
/// every curve is asked for its values, and what sets the length of a loop or the size of an array is held against the largest of
/// the game's own files (ModelCheckTests). A file that fails is an <see cref="InvalidDataException"/> and its pack is refused before the
/// player joins, so nothing later in play has to expect one.
/// </summary>
static class ModelCheck
{
    /// <summary>What the check met in a file: the measures its limits are set by.</summary>
    internal struct Met
    {
        public int Blocks, Structs, Depth, Particles, Sequences, TextKeys;
        public long Held, HeldBytes, Regions, Vertices;
        public double Seconds, Sampled, Keys, Far;
    }

    // the largest of the game's own files: 7,550 particles, 3,334 s (a sequence file: 50 s), each stream once, 4 sequences, 3 text keys, a point
    // 112,381 from its origin
    internal const int MaxParticles = 20_000, MaxRegionTimes = 8, MaxSequences = 64, MaxTextKeys = KfCompanionKeys.MaxKeys;
    internal const double MaxSeconds = 3600, MaxFar = 1_000_000;

    /// <summary>The frames of all the curves that the game samples 30 times a second when it makes a clip.</summary>
    internal const long MaxSampled = 1_000_000;

    internal static void Check(NifSpec spec, string name, byte[] bytes) => Check(spec, name, bytes, out _);

    internal static void Check(NifSpec spec, string name, byte[] bytes, out Met met)
    {
        met = default;
        try
        {
            switch (Path.GetExtension(name).ToLowerInvariant())
            {
                case ".nif": Model(spec, bytes, ref met); break;
                case ".kf": Sequences(spec, bytes, ref met); break;
                case ".kfm": Kfm(bytes); break;
            }
        }
        // a stranger's file: whatever a reader stumbles over, the pack is refused and the client goes on
        catch (Exception e) when (e is not InvalidDataException) { throw new InvalidDataException("a damaged model file: " + e.Message, e); }
    }

    static void Model(NifSpec spec, byte[] bytes, ref Met met)
    {
        var nif = NifFile.LoadChecked(spec, bytes, out var graph, out var cost);
        (met.Blocks, met.Structs, met.Depth, met.Held, met.HeldBytes) = (nif.Blocks.Count, graph.Structs, cost.Depth, cost.Blocks, cost.Bytes);
        if (cost.Bytes > HeldBytes(bytes)) throw new InvalidDataException($"its blocks name {cost.Bytes} bytes of a file of {bytes.Length}");
        Regions(nif, ref met);
        foreach (var b in nif.Blocks)
            if (b.TryGetValue("Max Num Particles", out _)) Particles(b.Int("Max Num Particles"), ref met);

        foreach (bool started in (ReadOnlySpan<bool>)[false, true])
        {
            nif.KeysLeft = KeyBytes(bytes);
            var md = ModelData.Load(nif, started: started);
            Meshes(md, ref met);
            Clip(KfAnimation.FromControllers(nif, loopWhenAnyLoops: true, started: started), ref met);
            Clip(KfAnimation.FromControllers(nif, started: started), ref met);
            Scene(EffectScene.Load(nif, started), ref met);
            EffectScene.LoadParticlesOnly(nif, started);
            Keys(nif, ref met);
            if (started) continue;
            Clip(KfAnimation.PropControllers(nif)?.Looping, ref met);
            if (nif.Blocks.Any(b => b.Type == "NiPhysXD6JointDesc")) PhysXChain.Read(nif, md);
        }
        foreach (var c in PhysXCollision.Load(nif))
        {
            Within(c.Triangles, c.Vertices.Length / 3, "collision triangle");
            Reach(c.Vertices, Xform.Identity, ref met);
        }
        if (NifCollision.HasData(nif)) NifCollision.Read(nif);
        ModelData.HasShaderTexture(nif);
        ActionCameraPath.FromNif(nif, new ActionCameraData("", "", false, 0f));
    }

    static void Sequences(NifSpec spec, byte[] bytes, ref Met met)
    {
        var kf = NifFile.LoadChecked(spec, bytes, out var graph, out var cost);
        (met.Blocks, met.Structs, met.Depth, met.Held, met.HeldBytes) = (kf.Blocks.Count, graph.Structs, cost.Depth, cost.Blocks, cost.Bytes);
        NifFile.RootSequenceName(bytes);
        // by its own name each, and by none, as the game asks for one the file does not have; first by the reader that counts what it makes
        var names = kf.Blocks.Where(b => b.Type == "NiSequenceData").Select(b => kf.StrField(b, "Name")).Distinct().ToList();
        met.Sequences = names.Count;
        if (names.Count > MaxSequences) throw new InvalidDataException($"{names.Count} sequences in one file");
        foreach (var name in names.Prepend(null))
        {
            kf.KeysLeft = KeyBytes(bytes);
            Clip(KfAnimation.Load(kf, name), ref met);
            Keys(kf, ref met);
            Clip(KfAnimation.Read(spec, bytes, name), ref met);
        }
    }

    // meshes that name one stream again and again would each take a copy of it; the game's own files name at most 5.3 times their size
    static long HeldBytes(byte[] bytes) => (4L << 20) + 8L * bytes.Length;

    // each of the readers of the keys' curves goes over them once
    static long KeyBytes(byte[] bytes) => (4L << 20) + 64L * bytes.Length;

    static void Keys(NifFile f, ref Met met) => met.Keys = Math.Max(met.Keys, (KeyBytes(f.Raw) - f.KeysLeft - (1 << 20)) / (double)f.Raw.Length);

    static void Kfm(byte[] bytes)
    {
        var kfm = KfmFile.Load(bytes);
        foreach (var s in kfm.Sequences)
            if (s.KfPath is { Length: > ServerPackRules.MaxPath } f) throw new InvalidDataException($"a sequence file name of {f.Length} characters");
    }

    /// <summary>A mesh's submeshes each take a stretch of its streams; many of them over one stretch would make arrays the file's size does not
    /// explain.</summary>
    static void Regions(NifFile nif, ref Met met)
    {
        foreach (var mesh in nif.Blocks)
        {
            if (!mesh.Has("Datastreams")) continue;
            foreach (var r in mesh.Structs("Datastreams"))
            {
                long at = r.IntOr("Stream", -1);
                if (at < 0 || !r.Has("Submesh To Region Map") || !nif.Blocks[(int)at].Has("Regions")) continue;
                var regions = nif.Blocks[(int)at].Structs("Regions");
                long all = 0, most = 0;
                foreach (var g in regions) most = Math.Max(most, g.Int("Start Index") + g.Int("Num Indices"));
                foreach (long k in r.Ints("Submesh To Region Map")) if (k >= 0 && k < regions.Length) all += regions[(int)k].Int("Num Indices");
                if (most > 0) met.Regions = Math.Max(met.Regions, (all + most - 1) / most);
                if (all > MaxRegionTimes * most) throw new InvalidDataException($"submeshes of {all} elements over a stream of {most}");
            }
        }
    }

    static void Meshes(ModelData md, ref Met met)
    {
        foreach (var m in md.Meshes.Concat(md.Lines))
        {
            int n = m.VertexCount;
            met.Vertices += n;
            Within(m.Indices, n, "vertex");
            Reach(m.Positions, m.Skinned ? Xform.Identity : m.BoundToRoot, ref met);
            if (m.Skinned) Within(m.Joints, md.Bones.Count, "bone");
            foreach (var (a, per, what) in (ReadOnlySpan<(float[], int, string)>)[(m.Normals, 3, "normals"), (m.Tangents, 3, "tangents"), (m.Binormals, 3, "binormals"),
                (m.Uvs, 2, "uvs"), (m.Uvs1, 2, "uvs"), (m.Uvs2, 2, "uvs"), (m.Uvs3, 2, "uvs"), (m.Colors, 4, "colours"), (m.Weights, 4, "weights")])
                if (a != null && a.Length != per * (long)n) throw new InvalidDataException($"{a.Length / per} {what} for {n} vertices");
            m.DropCopies();
        }
    }

    /// <summary>The farthest a point is from the model's origin on one axis: the grids of a map are laid over all of its models.</summary>
    static void Reach(float[] points, in Xform at, ref Met met)
    {
        double far = 0;
        foreach (float v in points ?? []) far = Math.Max(far, Math.Abs(v));     // Max keeps a NaN
        far = Math.Max(Math.Max(Math.Abs(at.T.X), Math.Abs(at.T.Y)), Math.Abs(at.T.Z)) + Math.Abs(at.S) * far;
        if (!(far <= MaxFar)) throw new InvalidDataException($"a point {far:G3} from its origin");
        met.Far = Math.Max(met.Far, far);
    }

    static void Within(int[] indices, int count, string what)
    {
        if (indices == null) return;
        foreach (int i in indices)
            if ((uint)i >= (uint)count) throw new InvalidDataException($"{what} {i} of {count}");
    }

    static void Particles(long n, ref Met met)
    {
        met.Particles = (int)Math.Clamp(n, met.Particles, int.MaxValue);
        if (n is < 0 or > MaxParticles) throw new InvalidDataException($"a system of {n} particles");
    }

    static void Seconds(double s, ref Met met)
    {
        if (!(Math.Abs(s) <= MaxSeconds)) throw new InvalidDataException($"a clip of {s} s");
        met.Seconds = Math.Max(met.Seconds, s);
    }

    static void Scene(EffectScene sc, ref Met met)
    {
        Seconds(sc.Duration, ref met);
        foreach (var s in sc.Systems) Particles(s.MaxParticles, ref met);
        foreach (var n in sc.Nodes)
            if (n.Anim is { } ch) Curves(ch, sc.Duration);
    }

    internal static void Clip(KfAnimation kf, ref Met met)
    {
        if (kf == null) return;
        Seconds(kf.Duration, ref met);
        met.TextKeys = Math.Max(met.TextKeys, kf.TextKeys.Count);
        if (kf.TextKeys.Count > MaxTextKeys) throw new InvalidDataException($"a sequence of {kf.TextKeys.Count} text keys");
        double sampled = (kf.Duration * 30 + 2) * (kf.MaterialAlpha.Count + kf.TextureFlip.Count + kf.TextureTransforms.Count + kf.ParticleEmitterFloats.Count);
        met.Sampled = Math.Max(met.Sampled, sampled);
        if (sampled > MaxSampled) throw new InvalidDataException($"curves of {sampled:0} frames");
        foreach (var ch in kf.Channels.Values) Curves(ch, kf.Duration);
        foreach (var f in kf.MaterialAlpha.Values) Curve(f, kf.Duration);
        foreach (var f in kf.TextureFlip.Values) Curve(f, kf.Duration);
        foreach (var t in kf.TextureTransforms) Curve(t.Curve, kf.Duration);
        foreach (var f in kf.ParticleEmitterFloats) Curve(f.Curve, kf.Duration);
        foreach (var e in kf.ParticleEmits) { Curve(e.Rate, kf.Duration); e.Active?.At(kf.Duration / 2); }
    }

    static void Curves(KfChannel ch, double length)
    {
        Curve(ch.T, length);
        Curve(ch.R, length);
        Curve(ch.S, length);
    }

    // before, at the begin, within, at the end and after: a curve looks up its keys another way for each
    static void Curve<T>(Func<double, T> f, double length)
    {
        if (f == null) return;
        foreach (double t in (ReadOnlySpan<double>)[-1, 0, length * 0.37, length / 2, length, length + 1]) f(t);
    }
}
