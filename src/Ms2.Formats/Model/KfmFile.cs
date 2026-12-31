using System.Text;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;

namespace Ms2.Formats.Model;

/// <summary>
/// Gamebryo KFM 30.2.0.3b (binary): the nif, the root node, and the sequences with their ids. A sequence id (the KFM event code) is what the
/// server sends as an animation id; each sequence plays one kf file under a name (Idle_A, Walk_A, ...). The transition between
/// two sequences is read as NiKFMTool::ReadBinary does: a row of type DEFAULT_SYNC / DEFAULT_NONSYNC uses the file's default of
/// that kind, any other row carries its own duration, blend pairs and chain.
/// </summary>
public sealed class KfmFile
{
    public sealed record Sequence(int Id, string KfPath, string Name);

    /// <summary>NiKFMTool::TransitionType.</summary>
    public enum TransitionType { Blend = 0, Morph = 1, CrossFade = 2, Chain = 3, DefaultSync = 4, DefaultNonSync = 5 }

    /// <summary>A transition: its type and duration in seconds, and whether it has blend pairs or a chain. A chain's
    /// sequences (<see cref="Chain"/>) play in order before the destination (NiActorManager::Update, NiActorManager.cpp:
    /// 626-664).</summary>
    public sealed record Transition(TransitionType Type, float Duration, int BlendPairs = 0, int ChainLength = 0)
    {
        /// <summary>A chain transition's sequences in play order, each with its duration in seconds:
        /// <see cref="UntilEnd"/> (NiKFMTool::MAX_DURATION) plays it to its "end" text key (NiActorManager.cpp:536-547). Empty for
        /// every other type.</summary>
        public IReadOnlyList<(int Id, float Duration)> Chain { get; init; } = Array.Empty<(int, float)>();
    }

    /// <summary>NiKFMTool::MAX_DURATION (NiKFMTool.cpp:28): a chain sequence's duration that plays it to its "end" text key.</summary>
    public const float UntilEnd = -1f;

    public string Nif, Root;
    public List<Sequence> Sequences = new();
    public Transition DefaultSync, DefaultNonSync;

    // the rows that do not use a default (by source and destination id); every other row is DEFAULT_NONSYNC
    readonly Dictionary<(int, int), Transition> transitions = new();

    /// <summary>NiKFMTool::GetTransition(src, dest): the row's own transition, or the default it names.</summary>
    public Transition GetTransition(int src, int dest) => transitions.TryGetValue((src, dest), out var t) ? t : DefaultNonSync;

    public Sequence ById(int id)
    {
        foreach (var s in Sequences) if (s.Id == id) return s;
        return null;
    }
    public Sequence ByName(string name)
    {
        foreach (var s in Sequences)        // a loop, not FirstOrDefault: a cast's play asks each time, and the lambda caught name
            if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)) return s;
        return null;
    }

    /// <summary>
    /// The KFM <paramref name="kfmEntry"/> of <paramref name="archive"/> with its unnamed rows named from the kfs beside it
    /// (<see cref="NameUnnamed"/>): what the actor plays under an id is the kf's sequence, so its name is the one a by-name
    /// lookup (Idle_A, Walk_A) and the actor manager's GetSequenceData(id)->GetName() see (NiActorManager::AddSequenceData,
    /// NiActorManager.cpp:293-329).
    /// </summary>
    public static KfmFile Load(PackSet packs, string archive, string kfmEntry)
    {
        var k = LoadEntry(packs, archive, kfmEntry);
        string folder = kfmEntry[..(kfmEntry.LastIndexOf('/') + 1)];
        k.NameUnnamed(kf =>
        {
            string e = folder + Path.GetFileName(kf.Replace('\\', '/')).ToLowerInvariant();
            return packs.Exists(archive, e) ? packs.Read(archive, e) : null;
        });
        return k;
    }

    /// <summary>
    /// Names each row that has no name with its kf's sequence: a row's name picks the kf's NiSequenceData of that name (every
    /// named row's name is one of its kf's sequences), and a row without one loads the kf's top object 0
    /// (NiActorManager::AddSequenceData, NiActorManager.cpp:293-329; <see cref="NifFile.RootSequenceName"/>). The kf's sequence name is
    /// often not its file name (a mount's 11001880_WholeRide_Poclain01_Idle_A.kf holds Idle_A). <paramref name="readKf"/>
    /// gives a row's kf (its KFM path) or null; a row whose kf is missing stays unnamed. Returns how many were named.
    /// </summary>
    public int NameUnnamed(Func<string, byte[]> readKf)
    {
        int named = 0;
        for (int i = 0; i < Sequences.Count; i++)
        {
            var s = Sequences[i];
            if (s.Name.Length > 0 || readKf(s.KfPath) is not { } kf || NifFile.RootSequenceName(kf) is not { Length: > 0 } name) continue;
            Sequences[i] = s with { Name = name };
            named++;
        }
        return named;
    }

    /// <summary>The KFM entry <paramref name="kfmEntry"/> of <paramref name="archive"/>, read as its inflate streams in (no
    /// array of the whole entry: a body's KFM is a 35 MB entry of mostly default transition rows, its parse ~0.5 MB). An
    /// inflate that fails reads the entry the usual way.</summary>
    public static KfmFile LoadEntry(PackSet packs, string archive, string kfmEntry)
    {
        try
        {
            using var s = packs.OpenRead(archive, kfmEntry);
            return Load(s);
        }
        catch (Exception e) when (e is IOException and not FileNotFoundException) { return Load(packs.Read(archive, kfmEntry)); }
    }

    /// <summary>
    /// The nif entry to read for the model <paramref name="entry"/> of <paramref name="archive"/>: a nif is itself, a KFM is
    /// the nif it names (<see cref="Resolve"/>). A field model path may name a KFM (an interact mesh's reactable asset:
    /// 52020001_qd's robot), which is not a nif.
    /// </summary>
    public static string ModelEntry(PackSet packs, string archive, string entry)
    {
        if (!entry.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)) return entry;
        return Resolve(entry, LoadEntry(packs, archive, entry).Nif);
    }

    /// <summary>
    /// The entry of a file a KFM names (its nif or a sequence's kf), relative to the folder of the KFM
    /// <paramref name="kfmEntry"/>, as the client's NiPath::ConvertToAbsolute resolves it: "." is skipped, ".." is the parent
    /// folder. Two npc KFMs name their nif and kfs in a sibling folder (11003583_m_conder.kfm: ".\..\11003534\...").
    /// </summary>
    public static string Resolve(string kfmEntry, string named)
    {
        int slash = kfmEntry.Replace('\\', '/').LastIndexOf('/');
        return ResolveIn(slash < 0 ? "" : kfmEntry[..slash], named);
    }

    /// <summary><see cref="Resolve"/> from the KFM's folder <paramref name="folder"/> (an entry path, "" for the root).</summary>
    public static string ResolveIn(string folder, string named)
    {
        var parts = new List<string>(folder.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries));
        foreach (var p in named.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (p == ".") continue;
            if (p == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); continue; }
            parts.Add(p);
        }
        return string.Join('/', parts).ToLowerInvariant();
    }

    public static KfmFile Load(byte[] d)
    {
        using var s = new MemoryStream(d, false);
        return Load(s);
    }

    /// <summary>A KFM read from <paramref name="stream"/> (from its position, which ends past the last row).</summary>
    public static KfmFile Load(Stream stream)
    {
        const string magic = ";Gamebryo KFM File Version 30.2.0.3b\n";
        using var r = new Reader(stream);
        if (!r.Matches(magic)) throw new InvalidDataException("not a 30.2.0.3b KFM");
        var k = new KfmFile();
        r.Skip(1);                   // endian byte
        k.Nif = r.S(); k.Root = r.S();
        // the default sync and non-sync transitions: both types, then both durations
        var syncType = (TransitionType)r.U(); var nonSyncType = (TransitionType)r.U();
        float syncDur = r.F(), nonSyncDur = r.F();
        k.DefaultSync = new Transition(syncType, syncDur);
        k.DefaultNonSync = new Transition(nonSyncType, nonSyncDur);
        uint count = r.U();
        for (uint i = 0; i < count; i++)
        {
            int id = (int)r.U(); string kf = r.S(), name = r.S();
            uint nt = r.U();
            for (uint t = 0; t < nt; t++)
            {
                int dest = (int)r.U();
                var type = (TransitionType)r.U();
                if (type == TransitionType.DefaultNonSync) continue;
                if (type == TransitionType.DefaultSync) { k.transitions[(id, dest)] = k.DefaultSync; continue; }
                float dur = r.F();
                int pairs = r.Count();
                for (int c = 0; c < pairs; c++) { r.SkipString(); r.SkipString(); }      // start key, target key
                int chain = r.Count();
                var links = chain == 0 ? Array.Empty<(int, float)>() : new (int, float)[Math.Min(chain, 1024)];
                for (int c = 0; c < chain; c++)
                {
                    if (c == links.Length) Array.Resize(ref links, (int)Math.Min(chain, 2L * c));      // a damaged count takes no more than the file has
                    links[c] = ((int)r.U(), r.F());      // sequence id, duration
                }
                k.transitions[(id, dest)] = new Transition(type, dur, pairs, chain) { Chain = links };
            }
            k.Sequences.Add(new Sequence(id, kf, name));
        }
        return k;
    }

    // little-endian reads through one pooled buffer; a read past the stream's end throws EndOfStreamException
    sealed class Reader : IDisposable
    {
        readonly Stream s;
        byte[] buf = System.Buffers.ArrayPool<byte>.Shared.Rent(1 << 16);
        int at, end;
        public Reader(Stream s) => this.s = s;

        // makes n bytes (n at most the buffer's size) readable at buf[at..]
        void Need(int n)
        {
            if (end - at >= n) return;
            if (n > buf.Length) throw new InvalidDataException($"a KFM field of {n} bytes");
            Buffer.BlockCopy(buf, at, buf, 0, end - at);
            end -= at; at = 0;
            while (end < n)
            {
                int got = s.Read(buf, end, buf.Length - end);
                if (got == 0) throw new EndOfStreamException();
                end += got;
            }
        }
        public uint U() { Need(4); at += 4; return BitConverter.ToUInt32(buf, at - 4); }
        public float F() { Need(4); at += 4; return BitConverter.ToSingle(buf, at - 4); }
        /// <summary>A length or a number of rows; a negative one is a damaged file, and would go back in it.</summary>
        public int Count()
        {
            int n = (int)U();
            return n >= 0 ? n : throw new InvalidDataException($"a KFM count of {n}");
        }
        public string S() { int n = Count(); Need(n); at += n; return Encoding.Latin1.GetString(buf, at - n, n); }
        public void SkipString() => Skip(Count());
        public void Skip(int n)
        {
            while (n > 0) { Need(Math.Min(n, buf.Length)); int m = Math.Min(n, end - at); at += m; n -= m; }
        }
        public bool Matches(string text)
        {
            // a stream shorter than the text is not a KFM (the array read compared what there was)
            try { Need(text.Length); } catch (EndOfStreamException) { return false; }
            bool ok = Encoding.Latin1.GetString(buf, at, text.Length) == text;
            at += text.Length;
            return ok;
        }
        public void Dispose() { if (buf != null) { System.Buffers.ArrayPool<byte>.Shared.Return(buf); buf = null; } }
    }
}
