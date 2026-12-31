using System.Collections.Concurrent;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;

namespace Ms2Godot.Movement;

/// <summary>
/// What the tombstones are made from, parsed once per pack set and shared by every tomb: the own player's, another's and an item preview's
/// (<see cref="PlayerTombstone"/>). A field's load reads the own player's tombs on a worker (<see cref="PlayerTombstone.ReadAhead"/>), so a
/// death parses nothing. A tomb nobody read ahead is parsed by its first build and kept for the next.
/// Holds the own tombs and the <see cref="Limit"/> others used last. Nothing here refers to a texture or a mesh.
/// </summary>
internal sealed class TombModels
{
    /// <summary>How many models are kept beside the own ones (<see cref="Own"/>).</summary>
    public const int Limit = 8;

    /// <summary>The flat models and the models parsed, for checks.</summary>
    public static int Parsed;

    static readonly PackCache<TombModels> shared = new();
    static readonly List<WeakReference<TombModels>> stores = new();
    public static TombModels For(PackSet packs) => shared.GetValue(packs, static p =>
    {
        var store = new TombModels(p);
        lock (stores) stores.Add(new(store));
        return store;
    });

    /// <summary>The quit: every kept model goes while the engine is up. The store outlives the scene, and no finalizer runs for what it still
    /// holds: the engine's end met the keys of each sequence (<see cref="NativeClips.Clip"/>) as a leaked object. Main thread, after every tomb.</summary>
    internal static void End()
    {
        lock (stores)
            foreach (var kept in stores)
                if (kept.TryGetTarget(out var store))
                    lock (store.models)
                    {
                        foreach (var model in store.models) model.Free();
                        store.models.Clear();
                        store.own = [];
                    }
    }

    readonly PackSet packs;
    readonly ConcurrentDictionary<string, FlatModel> flats = new(StringComparer.Ordinal);
    /// <summary>The kept models, the one used last at the end; locked, never while one is parsed.</summary>
    readonly List<TombModel> models = new();
    TombModel[] own = [];
    int ownTurn;

    TombModels(PackSet packs) => this.packs = packs;

    /// <summary>A tomb's flat model; null when the data has none.</summary>
    public FlatModel Flat(string name)
    {
        if (flats.TryGetValue(name, out var flat)) return flat;
        System.Threading.Interlocked.Increment(ref Parsed);
        return flats.GetOrAdd(name, new FlatLibrary(packs).Get(name));
    }

    /// <summary>The model of a kfm; its <see cref="TombModel.Data"/> is null when its nif is not next to it. Two threads that miss the same
    /// one both parse it and share the first one's.</summary>
    public TombModel Get(ModelBuilder builder, string archive, string entry)
    {
        if (Kept(archive, entry, null) is { } kept) return kept;
        System.Threading.Interlocked.Increment(ref Parsed);
        return Kept(archive, entry, new TombModel(packs, builder, archive, entry));
    }

    TombModel Kept(string archive, string entry, TombModel made)
    {
        lock (models)
        {
            int at = models.FindIndex(m => m.Archive == archive && m.Entry == entry);
            var model = at >= 0 ? models[at] : made;
            if (model == null) return null;
            if (at >= 0) models.RemoveAt(at);
            models.Add(model);
            Trim();
            return model;
        }
    }

    /// <summary>The models the own player's death shows, kept however many others are used; the ones before them count as others again.
    /// <paramref name="turn"/> is the ask's place in the order of the asks: one that ends after a later one's changes nothing.</summary>
    public void Own(TombModel[] now, int turn)
    {
        lock (models)
        {
            if (turn < ownTurn) return;
            (own, ownTurn) = (now, turn);
            Trim();
        }
    }

    /// <summary>Memory is short: the models kept for others' tombs go, the own ones stay. A tomb that stands keeps its own.</summary>
    internal static void LetGoOthers()
    {
        lock (stores)
            foreach (var kept in stores)
                if (kept.TryGetTarget(out var store))
                    lock (store.models) store.Trim(0);
    }

    void Trim(int limit = Limit)
    {
        int others = 0;
        for (int i = models.Count - 1; i >= 0; i--)
            if (Array.IndexOf(own, models[i]) < 0 && ++others > limit) models.RemoveAt(i);
    }

    /// <summary>The kept models, for checks.</summary>
    public int Count { get { lock (models) return models.Count; } }
}

/// <summary>One kfm model of <see cref="TombModels"/>: its nif's data and the sequences read so far.</summary>
internal sealed class TombModel
{
    public readonly string Archive, Entry;
    /// <summary>The kfm's folder and its nif; the nif is null when it is not next to the kfm.</summary>
    public readonly string Folder, Nif;
    public readonly KfmFile Kfm;
    /// <summary>The nif's data, shared by the tombs built from it; null without a nif.</summary>
    public readonly ModelData Data;

    readonly PackSet packs;
    readonly Ms2.Formats.Nif.NifSpec spec;
    readonly Dictionary<string, List<(double time, string text)>> companion;   // the kfm's xml keys by kf name, null without the xml
    readonly ConcurrentDictionary<string, Sequence> sequences = new(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentQueue<string> warnings = new();     // what the reads warned about, any thread

    /// <summary>A sequence of the model: the kf's keys as a worker reads them and, once a tomb played it, the clip every tomb plays.</summary>
    public sealed class Sequence
    {
        /// <summary>The kfm's name for it and its kf.</summary>
        public string Name, Kf;
        public ModelBuilder.ClipKeys Keys;
        /// <summary>The kf's text keys joined with the companion xml's.</summary>
        public List<(double time, string text)> TextKeys;
        internal Godot.Animation Clip;
    }

    internal TombModel(PackSet packs, ModelBuilder builder, string archive, string entry)
    {
        this.packs = packs;
        spec = builder.Spec;
        (Archive, Entry) = (archive, entry);
        Kfm = KfmFile.Load(packs, archive, entry);
        Folder = entry[..entry.LastIndexOf('/')];
        string nif = $"{Folder}/{Path.GetFileName(Kfm.Nif.Replace('\\', '/')).ToLowerInvariant()}";
        if (!packs.Exists(archive, nif)) return;
        Nif = nif;
        var warned = new List<string>();
        Data = builder.ReadModelOff(archive, nif, warned);
        foreach (var w in warned) warnings.Enqueue(w);
        companion = KfCompanionKeys.Load(packs, archive, KfCompanionKeys.XmlEntry(entry));
        FreeControllers.Ahead(packs, spec, archive, Folder, nif, Kfm, Data);
    }

    /// <summary>The sequence the kfm has under a name, read once; null when it has none, the kf is missing or does not
    /// load (<see cref="Warn"/> tells that). Any thread.</summary>
    public Sequence Read(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (sequences.TryGetValue(name, out var s)) return s;
        if (Kfm.ByName(name) is { } seq)
        {
            string entry = $"{Folder}/{Path.GetFileName(seq.KfPath.Replace('\\', '/')).ToLowerInvariant()}";
            if (packs.Exists(Archive, entry))
            {
                System.Threading.Interlocked.Increment(ref TombModels.Parsed);
                try
                {
                    var kf = KfAnimation.Read(spec, packs.Read(Archive, entry), seq.Name).On(Data, Kfm.Root);
                    s = new Sequence { Name = seq.Name, Kf = entry, Keys = ModelBuilder.ReadClip(kf, Data), TextKeys = KfCompanionKeys.Join(kf.TextKeys, seq.KfPath, companion) };
                }
                catch (Exception ex) { warnings.Enqueue($"tombstone {Entry} {name}: {ex.Message}"); }
            }
        }
        return sequences.GetOrAdd(name, s);
    }

    /// <summary>The clip of a sequence with the text keys its players throw, the same for every tomb. Main thread.</summary>
    public Godot.Animation Clip(Sequence s) => s.Clip ??= ClipCache.Tell(ClipCache.Build(s.Keys, Data), s.Keys.Kf, s.TextKeys);

    /// <summary>Frees the engine's side of the sequences; no tomb is built from the model any more. Main thread.</summary>
    internal void Free()
    {
        foreach (var (_, s) in sequences)
        {
            s?.Clip?.Dispose();
            s?.Keys.Keys?.Dispose();
        }
    }

    /// <summary>Tells what the reads of the nif and of the kfs warned about, each once. Main thread.</summary>
    public void Warn()
    {
        while (warnings.TryDequeue(out var w)) GD.PushWarning(w);
    }
}
