using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;

namespace Ms2Godot.Net;

/// <summary>
/// The sequences the worn kfm models play (a cape's Idle_A, a cannon's attacks), one engine clip per model and sequence for every
/// body that wears it: the kf is read and made into a clip by the first wearer alone, whose gear prep reads the idle on a worker
/// (<see cref="Ahead"/>). They go with the model.
/// </summary>
static class WornClips
{
    /// <summary>A sequence's clip under the name its kf gives it; no clip when the archive has no such kf.</summary>
    public readonly record struct Made(string Name, Animation Clip);

    sealed class Model
    {
        public readonly Dictionary<(string Entry, string Name), Made> Clips = new();   // main thread
        public readonly ConcurrentDictionary<(string Entry, string Name), KfAnimation> Read = new();
    }
    static readonly ConditionalWeakTable<ModelData, Model> models = new();

    /// <summary>The kfs the main thread read itself, and the clips made (for checks: a second wearer makes none).</summary>
    public static int MainReads, Built;

    static (string, string) KeyOf(string folder, KfmFile.Sequence s) =>
        (folder + System.IO.Path.GetFileName(s.KfPath.Replace('\\', '/')).ToLowerInvariant(), s.Name);

    static KfAnimation Load(PackSet packs, NifSpec spec, string archive, string entry, string name, ModelData md, string root) =>
        packs.Exists(archive, entry) ? KfAnimation.Read(spec, packs.Read(archive, entry), name).On(md, root) : null;

    /// <summary>A worker's: the kf of the sequence a worn model of <paramref name="kfm"/> starts with (<paramref name="folder"/>: the
    /// kfm's, with its slash). One that fails is left to the dress, which warns.</summary>
    public static void Ahead(PackSet packs, NifSpec spec, string archive, string folder, KfmFile kfm, ModelData md)
    {
        if (kfm.ByName(Ms2.Ui.SequenceResolve.IdleSequence) is not { } idle) return;
        var key = KeyOf(folder, idle);
        try { if (Load(packs, spec, archive, key.Item1, idle.Name, md, kfm.Root) is { } kf) models.GetOrCreateValue(md).Read[key] = kf; }
        catch (Exception) { }
    }

    /// <summary>The clip of <paramref name="s"/> on <paramref name="md"/>, made by its first play. Main thread; throws as the read does.</summary>
    public static Made Get(PackSet packs, NifSpec spec, string archive, string folder, KfmFile kfm, KfmFile.Sequence s, ModelData md)
    {
        var m = models.GetOrCreateValue(md);
        var key = KeyOf(folder, s);
        if (m.Clips.TryGetValue(key, out var made)) return made;
        if (!m.Read.TryRemove(key, out var kf))
        {
            kf = Load(packs, spec, archive, key.Item1, s.Name, md, kfm.Root);
            MainReads++;
        }
        if (kf != null) { made = new Made(kf.Name, ClipCache.Build(kf, md)); Built++; }
        return m.Clips[key] = made;
    }
}
